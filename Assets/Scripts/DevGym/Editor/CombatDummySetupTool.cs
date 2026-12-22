using System.IO;
using EtherealStar.CameraRig;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using EtherealStar.Npc;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace EtherealStar.DevGym.Editor
{
    /// <summary>
    /// Ensures CombatDummy_XBot.fbx imports cleanly as a Unity Humanoid Avatar with smooth welded
    /// outline tangents, full-body combat clip FBXs under Animations/Clips import cleanly copying
    /// X Bot's Humanoid Avatar with exact floor-grounded root lock, and weapon FBXs import cleanly.
    /// </summary>
    public sealed class CombatDummyAssetPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessModel()
        {
            if (assetPath == CombatDummySetupTool.DummyModelPath)
            {
                ModelImporter importer = (ModelImporter)assetImporter;
                importer.globalScale = 1f;
                importer.useFileScale = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = false;
                importer.importBlendShapes = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importNormals = ModelImporterNormals.Import;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.isReadable = true;
                importer.weldVertices = false;
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                return;
            }

            if (assetPath.StartsWith(CombatDummySetupTool.DummyClipsDir + "/") && assetPath.EndsWith(".fbx"))
            {
                ModelImporter importer = (ModelImporter)assetImporter;
                importer.globalScale = 1f;
                importer.useFileScale = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = true;
                importer.importBlendShapes = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.animationType = ModelImporterAnimationType.Human;

                Avatar xbotAvatar = CombatDummySetupTool.LoadXBotAvatar();
                if (xbotAvatar != null && xbotAvatar.isValid && xbotAvatar.isHuman)
                {
                    importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                    importer.sourceAvatar = xbotAvatar;
                }
                else
                {
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                }
                return;
            }

            if (assetPath == CombatDummySetupTool.RunedCleaverModelPath ||
                assetPath == CombatDummySetupTool.XiphosModelPath ||
                assetPath == CombatDummySetupTool.LongswordModelPath)
            {
                ModelImporter importer = (ModelImporter)assetImporter;
                importer.globalScale = 1f;
                importer.useFileScale = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importAnimation = false;
                importer.importBlendShapes = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importNormals = ModelImporterNormals.Import;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.isReadable = true;
                importer.animationType = ModelImporterAnimationType.None;
            }
        }

        private void OnPreprocessAnimation()
        {
            if (assetPath.StartsWith(CombatDummySetupTool.DummyClipsDir + "/") && assetPath.EndsWith(".fbx"))
            {
                ModelImporter importer = (ModelImporter)assetImporter;
                CombatDummySetupTool.ConfigureClipLockSettings(importer, assetPath);
            }
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (assetPath == CombatDummySetupTool.DummyModelPath && root != null)
            {
                SmoothOutlineNormals.BakeHierarchy(root.transform);
            }
        }

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            for (int i = 0; i < importedAssets.Length; i++)
            {
                string p = importedAssets[i];
                if (p == CombatDummySetupTool.DummyModelPath ||
                    p == CombatDummySetupTool.RunedCleaverModelPath ||
                    p == CombatDummySetupTool.LongswordModelPath ||
                    p == CombatDummySetupTool.XiphosModelPath ||
                    (p.StartsWith(CombatDummySetupTool.DummyClipsDir + "/") && p.EndsWith(".fbx")))
                {
                    CombatDummySetupTool.ScheduleAutoSetup();
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Native Unity Editor setup tool for the Mixamo X Bot Combat Sparring Dummy, Soulslike NPC
    /// combat/movement stack, 2-layer Humanoid AnimatorController (8-way locomotion + 1H/2H/Dual-Wield
    /// combat stances + full-body attack clips), and weapon prefabs with SecondaryGrip pommel sockets.
    /// </summary>
    [InitializeOnLoad]
    public static class CombatDummySetupTool
    {
        public const string DummyRootDir = "Assets/Characters/CombatDummy";
        public const string DummyModelsDir = DummyRootDir + "/Models";
        public const string DummyMaterialsDir = DummyRootDir + "/Materials";
        public const string DummyAnimationsDir = DummyRootDir + "/Animations";
        public const string DummyClipsDir = DummyAnimationsDir + "/Clips";
        public const string DummyPrefabsDir = DummyRootDir + "/Prefabs";

        public const string DummyModelPath = DummyModelsDir + "/CombatDummy_XBot.fbx";
        public const string SurfaceMatPath = DummyMaterialsDir + "/CombatDummy_Surface.mat";
        public const string JointsMatPath = DummyMaterialsDir + "/CombatDummy_Joints.mat";
        public const string ControllerPath = DummyAnimationsDir + "/CombatDummy_Sparring.controller";
        public const string UpperStanceMaskPath = DummyAnimationsDir + "/CombatDummy_UpperStance.mask";
        public const string DummyPrefabPath = DummyPrefabsDir + "/CombatDummy_XBot.prefab";

        public const string NpcSettingsDir = "Assets/Settings/NPC";
        public const string DefaultNpcConfigPath = NpcSettingsDir + "/DefaultSparringDummyConfig.asset";

        public const string CombatSettingsDir = "Assets/Settings/Combat";
        public const string RunedCleaverDefPath = CombatSettingsDir + "/WeaponDef_RunedCleaver.asset";
        public const string DefaultParryConfigPath = CombatSettingsDir + "/DefaultParryConfig.asset";

        public const string WeaponsRootDir = "Assets/Weapons";
        public const string WeaponsModelsDir = WeaponsRootDir + "/Models";
        public const string WeaponsTexturesDir = WeaponsRootDir + "/Textures";
        public const string WeaponsMaterialsDir = WeaponsRootDir + "/Materials";
        public const string WeaponsPrefabsDir = WeaponsRootDir + "/Prefabs";

        public const string RunedCleaverModelPath = WeaponsModelsDir + "/RunedCleaverSword.fbx";
        public const string XiphosModelPath = WeaponsModelsDir + "/XiphosSword.fbx";
        public const string LongswordModelPath = WeaponsModelsDir + "/Longsword.fbx";
        public const string RunedCleaverPrefabPath = WeaponsPrefabsDir + "/Weapon_RunedCleaverSword.prefab";
        public const string XiphosPrefabPath = WeaponsPrefabsDir + "/Weapon_XiphosSword.prefab";
        public const string LongswordPrefabPath = WeaponsPrefabsDir + "/Weapon_Longsword.prefab";
        public const string RunedCleaverPickupPrefabPath = WeaponsPrefabsDir + "/Pickup_RunedCleaverSword.prefab";
        public const string PickupRingMatPath = WeaponsMaterialsDir + "/Pickup_GroundRing.mat";

        // Authored 60fps full-body Humanoid combat clips (generated by Tools/generate-combat-dummy-attacks.py)
        public const string ClipStance1HPath = DummyClipsDir + "/Npc_Stance_1H_Guard.fbx";
        public const string ClipStance2HPath = DummyClipsDir + "/Npc_Stance_2H_Guard.fbx";
        public const string ClipStanceDWPath = DummyClipsDir + "/Npc_Stance_DW_Guard.fbx";
        public const string Clip1HHeavyWideSlashPath = DummyClipsDir + "/Npc_1H_HeavyWideSlash.fbx";
        public const string Clip1HChainedCrossComboPath = DummyClipsDir + "/Npc_1H_ChainedCrossCombo.fbx";
        public const string Clip1HLungingPiercerPath = DummyClipsDir + "/Npc_1H_LungingPiercer.fbx";
        public const string Clip2HOverheadBreakerPath = DummyClipsDir + "/Npc_2H_OverheadBreaker.fbx";
        public const string Clip2HWhirlwindCleavePath = DummyClipsDir + "/Npc_2H_WhirlwindCleave.fbx";
        public const string ClipDWTwinCrossFlurryPath = DummyClipsDir + "/Npc_DW_TwinCrossFlurry.fbx";
        public const string ClipDeflectedRecoilPath = DummyClipsDir + "/Npc_DeflectedRecoil.fbx";

        private const string MaleAnimRoot = "Assets/Kevin Iglesias/Human Animations/Animations/Male";
        private const string StandardMaleIdleFbxPath = MaleAnimRoot + "/Idles/HumanM@Idle01.fbx";
        private const string MovementGymPath = "Assets/Scenes/MovementGym.unity";
        private const string CharacterShaderName = "Stylized/Character Lit";
        private const string WorldToonShaderName = "Stylized/World Toon Lit";
        private const string ContactShadowMatPath = "Assets/Island/Materials/Mat_Island_ContactShadow.mat";

        public const string SceneObjectName = "CombatDummy_XBot_Sparring";
        public const string PickupSceneObjectName = "Pickup_RunedCleaverSword";
        public static readonly Vector3 DevGymDummyPosition = new(11.5f, 0f, 3.5f);
        public static readonly Vector3 DevGymPlayerWarpPosition = new(7.0f, 0f, 1.5f);
        public static readonly Vector3 DevGymPickupPosition = new(8.65f, 0f, 2.25f);

        // Exact Miorine_Sample humanoid scale match (1.8092 m * 1.08 = 1.9539 m, CapsuleCollider 1.95 m / r 0.32 m)
        public const float DummyModelScale = 1.08f;
        public const float DummyColliderHeight = 1.95f;
        public const float DummyColliderRadius = 0.32f;
        public const float DummyLockOnFocusHeight = 1.24f;

        private const string SessionVerifiedKey = "CombatDummySetupTool.VerifiedV6";

        private static bool pendingAutoSetup;
        private static bool isRunning;

        static CombatDummySetupTool()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            if (!SessionState.GetBool(SessionVerifiedKey, false) ||
                !File.Exists(DummyPrefabPath) ||
                !File.Exists(DefaultNpcConfigPath) ||
                !File.Exists(UpperStanceMaskPath) ||
                !File.Exists(RunedCleaverPrefabPath) ||
                !File.Exists(LongswordPrefabPath) ||
                !File.Exists(XiphosPrefabPath) ||
                !File.Exists(RunedCleaverDefPath) ||
                !File.Exists(DefaultParryConfigPath) ||
                !File.Exists(RunedCleaverPickupPrefabPath))
            {
                ScheduleAutoSetup();
            }
        }

        public static Avatar LoadXBotAvatar()
        {
            return LoadAvatarFromModel(DummyModelPath);
        }

        public static void ScheduleAutoSetup()
        {
            if (pendingAutoSetup || isRunning) return;
            pendingAutoSetup = true;
            EditorApplication.update -= PollAutoSetup;
            EditorApplication.update += PollAutoSetup;
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (isRunning || mode != OpenSceneMode.Single) return;
            if (scene.path == MovementGymPath && File.Exists(DummyPrefabPath))
            {
                EnsureDummyInScene(scene, saveScene: false);
            }
        }

        private static void PollAutoSetup()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

            EditorApplication.update -= PollAutoSetup;
            pendingAutoSetup = false;

            if (!File.Exists(DummyModelPath)) return;
            if (SessionState.GetBool(SessionVerifiedKey, false) &&
                File.Exists(DummyPrefabPath) &&
                File.Exists(DefaultNpcConfigPath) &&
                File.Exists(UpperStanceMaskPath) &&
                File.Exists(RunedCleaverPrefabPath) &&
                File.Exists(LongswordPrefabPath) &&
                File.Exists(XiphosPrefabPath) &&
                File.Exists(RunedCleaverDefPath) &&
                File.Exists(DefaultParryConfigPath) &&
                File.Exists(RunedCleaverPickupPrefabPath) &&
                File.Exists(ControllerPath))
            {
                return;
            }

            BuildAndPlaceInMovementGym(interactive: false);
        }

        [MenuItem("Tools/Ethereal Star/Setup Combat Sparring Dummy (X Bot)")]
        public static void BuildFromMenu()
        {
            BuildAndPlaceInMovementGym(interactive: true);
        }

        public static void BuildAndPlaceInMovementGym(bool interactive)
        {
            if (isRunning) return;
            isRunning = true;
            try
            {
                if (!File.Exists(DummyModelPath))
                {
                    if (interactive)
                    {
                        Debug.LogError($"[CombatDummySetupTool] Missing X Bot FBX at {DummyModelPath}.");
                    }
                    return;
                }

                Avatar avatar = LoadAvatarFromModel(DummyModelPath);
                if (avatar == null || !avatar.isValid || !avatar.isHuman)
                {
                    Debug.LogWarning("[CombatDummySetupTool] X Bot Humanoid Avatar not ready yet; will retry on next focus.");
                    return;
                }

                // 1. Ensure all 9 authored full-body combat clips are imported cleanly as Humanoid clips
                EnsureCombatClipImportersConfigured(avatar);

                // 2. Weapon prefabs with BladeBase, BladeTip, and SecondaryGrip pommel sockets
                GameObject runedCleaverPrefab = EnsureRunedCleaverPrefab();
                GameObject longswordPrefab = EnsureLongswordPrefab();
                GameObject xiphosPrefab = EnsureXiphosPrefab();

                // 2b. Player Weapon Pickup, Equipment Definition & Sekiro Precision Parry Config
                WeaponDefinition runedCleaverDef = EnsureRunedCleaverWeaponDefinition(runedCleaverPrefab);
                ParryConfig parryConfig = EnsureDefaultParryConfigAsset();
                Material pickupRingMat = EnsurePickupGroundRingMaterial();
                EnsureRunedCleaverPickupPrefab(runedCleaverDef, pickupRingMat);

                // 3. Default Soulslike NPC Combat Config wired with all 6 authored full-body attack clips + deflectability tiers
                HumanoidNpcCombatConfig npcConfig = EnsureDefaultNpcConfigAsset();

                // 4. X Bot cel materials & 2-layer Humanoid AnimatorController (8-way loco + 1H/2H/DW stances + full-body attacks)
                Material surfaceMat = EnsureDummyMaterial(SurfaceMatPath, new Color(0.84f, 0.86f, 0.90f, 1f), outlinePx: 0.95f);
                Material jointsMat = EnsureDummyMaterial(JointsMatPath, new Color(0.24f, 0.27f, 0.33f, 1f), outlinePx: 0.75f);
                AvatarMask upperStanceMask = EnsureUpperStanceAvatarMask();
                AnimatorController controller = EnsureSparringAnimatorController(upperStanceMask);

                // Validate clip binding loudly so missing clips can never silently fall back to Idle01!
                int boundAttacks = 0;
                if (npcConfig != null && npcConfig.attacks != null)
                {
                    for (int i = 0; i < npcConfig.attacks.Count; i++)
                    {
                        if (npcConfig.attacks[i].overrideClip != null) boundAttacks++;
                    }
                }
                if (boundAttacks < 6)
                {
                    Debug.LogError($"[CombatDummySetupTool] Only {boundAttacks}/6 full-body attack clips bound! Re-run Tools/generate-combat-dummy-attacks.py or check FBX rig import.");
                }

                // 5. X Bot Sparring Dummy prefab matched to Miorine_Sample scale + modular NPC stack
                GameObject dummyPrefab = EnsureDummyPrefab(
                    avatar,
                    controller,
                    npcConfig,
                    surfaceMat,
                    jointsMat,
                    runedCleaverPrefab,
                    longswordPrefab,
                    xiphosPrefab);

                if (dummyPrefab != null)
                {
                    EnsureDummyInMovementGymAsset();
                    SessionState.SetBool(SessionVerifiedKey, true);
                    AssetDatabase.SaveAssets();
                    Debug.Log($"[CombatDummySetupTool] Built {DummyPrefabPath} (Miorine-matched 1.95 m, 6 weighted attacks + deflected recoil), {RunedCleaverPickupPrefabPath}, {DefaultParryConfigPath}, and wired MovementGym player equipment/parry stack.");
                }
            }
            finally
            {
                isRunning = false;
            }
        }

        public static GameObject WireIntoActiveScene(Transform parent = null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath);
            if (prefab == null) return null;
            return PlaceOrUpdateInstance(SceneManager.GetActiveScene(), prefab, parent);
        }

        private static void EnsureCombatClipImportersConfigured(Avatar xbotAvatar)
        {
            string[] clipPaths =
            {
                ClipStance1HPath, ClipStance2HPath, ClipStanceDWPath,
                Clip1HHeavyWideSlashPath, Clip1HChainedCrossComboPath, Clip1HLungingPiercerPath,
                Clip2HOverheadBreakerPath, Clip2HWhirlwindCleavePath, ClipDWTwinCrossFlurryPath,
                ClipDeflectedRecoilPath
            };

            for (int i = 0; i < clipPaths.Length; i++)
            {
                string path = clipPaths[i];
                if (!File.Exists(path)) continue;
                ModelImporter imp = AssetImporter.GetAtPath(path) as ModelImporter;
                if (imp == null) continue;

                bool needsReimport = imp.animationType != ModelImporterAnimationType.Human ||
                                     imp.avatarSetup != ModelImporterAvatarSetup.CopyFromOther ||
                                     imp.sourceAvatar != xbotAvatar ||
                                     !imp.importAnimation ||
                                     imp.clipAnimations == null ||
                                     imp.clipAnimations.Length == 0 ||
                                     LoadFirstClip(path) == null;

                if (needsReimport)
                {
                    imp.animationType = ModelImporterAnimationType.Human;
                    imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                    imp.sourceAvatar = xbotAvatar;
                    imp.importAnimation = true;
                    ConfigureClipLockSettings(imp, path);
                    imp.SaveAndReimport();
                }
            }
        }

        public static void ConfigureClipLockSettings(ModelImporter importer, string assetPath)
        {
            if (importer == null) return;
            string clipName = Path.GetFileNameWithoutExtension(assetPath);
            bool isStanceLoop = clipName.StartsWith("Npc_Stance_");

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0)
            {
                clips = importer.defaultClipAnimations;
            }
            if (clips == null || clips.Length == 0) return;

            clips[0].name = clipName;
            clips[0].loopTime = isStanceLoop;
            clips[0].loopPose = isStanceLoop;
            clips[0].lockRootRotation = true;
            clips[0].keepOriginalOrientation = true;
            clips[0].lockRootHeightY = true;
            clips[0].keepOriginalPositionY = true;
            clips[0].heightFromFeet = false;
            clips[0].lockRootPositionXZ = true;
            clips[0].keepOriginalPositionXZ = true;
            importer.clipAnimations = clips;
        }

        public static HumanoidNpcCombatConfig EnsureDefaultNpcConfigAsset()
        {
            EnsureFolder(NpcSettingsDir);
            HumanoidNpcCombatConfig cfg = AssetDatabase.LoadAssetAtPath<HumanoidNpcCombatConfig>(DefaultNpcConfigPath);
            bool createdOrUpgraded = false;

            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<HumanoidNpcCombatConfig>();
                cfg.PopulateDefaultSparringMoveset();
                AssetDatabase.CreateAsset(cfg, DefaultNpcConfigPath);
                createdOrUpgraded = true;
            }
            else if (cfg.attacks == null || cfg.attacks.Count < 6 || cfg.attacks.Find(a => a.attackId == "TwoHandedOverheadBreaker") == null)
            {
                // Upgrade earlier 4-move placeholder config to the full 6-move 1H/2H/DW weighted moveset
                cfg.PopulateDefaultSparringMoveset();
                createdOrUpgraded = true;
            }

            // Wire authored full-body Humanoid clips whenever not manually overridden
            bool boundAny = false;
            boundAny |= TryBindAttackClip(cfg, "HeavyWideSlash", Clip1HHeavyWideSlashPath);
            boundAny |= TryBindAttackClip(cfg, "ChainedCrossCombo", Clip1HChainedCrossComboPath);
            boundAny |= TryBindAttackClip(cfg, "LungingPiercer", Clip1HLungingPiercerPath);
            boundAny |= TryBindAttackClip(cfg, "TwoHandedOverheadBreaker", Clip2HOverheadBreakerPath);
            boundAny |= TryBindAttackClip(cfg, "Special_WhirlwindCleave", Clip2HWhirlwindCleavePath);
            boundAny |= TryBindAttackClip(cfg, "DualWieldTwinCrossFlurry", ClipDWTwinCrossFlurryPath);

            // Ensure Sekiro deflection tiers are configured cleanly across moveset (normal / heavy / perilous)
            NpcAttackDefinition overhead = cfg.attacks.Find(a => a != null && a.attackId == "TwoHandedOverheadBreaker");
            if (overhead != null && overhead.deflectability == IncomingAttackDeflectability.Deflectable)
            {
                overhead.deflectability = IncomingAttackDeflectability.HeavyDeflectable;
                boundAny = true;
            }

            NpcAttackDefinition whirlwind = cfg.attacks.Find(a => a != null && a.attackId == "Special_WhirlwindCleave");
            if (whirlwind != null && whirlwind.deflectability == IncomingAttackDeflectability.Deflectable)
            {
                whirlwind.deflectability = IncomingAttackDeflectability.PerilousUndeflectable;
                boundAny = true;
            }

            if (createdOrUpgraded || boundAny)
            {
                EditorUtility.SetDirty(cfg);
            }
            return cfg;
        }

        private static bool TryBindAttackClip(HumanoidNpcCombatConfig cfg, string attackId, string fbxPath)
        {
            if (cfg == null || cfg.attacks == null || !File.Exists(fbxPath)) return false;
            NpcAttackDefinition def = cfg.attacks.Find(a => a != null && a.attackId == attackId);
            if (def == null || def.overrideClip != null) return false;

            AnimationClip clip = LoadFirstClip(fbxPath);
            if (clip == null) return false;
            def.overrideClip = clip;
            return true;
        }

        private static Avatar LoadAvatarFromModel(string fbxPath)
        {
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Avatar av) return av;
            }
            return null;
        }

        private static AvatarMask EnsureUpperStanceAvatarMask()
        {
            EnsureFolder(DummyAnimationsDir);
            AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperStanceMaskPath);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, UpperStanceMaskPath);
            }

            // Enable Upper Body (Spine/Chest/Arms/Hands/Head) for 1H/2H/DW stances while keeping 8-way leg footwork untouched!
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);

            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, false);

            EditorUtility.SetDirty(mask);
            return mask;
        }

        private static Material EnsureDummyMaterial(string matPath, Color baseColor, float outlinePx)
        {
            EnsureFolder(DummyMaterialsDir);
            Shader shader = Shader.Find(CharacterShaderName);
            if (shader == null)
            {
                Debug.LogError($"[CombatDummySetupTool] Shader '{CharacterShaderName}' not found.");
                return null;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetTexture("_BaseMap", null);
            mat.SetTexture("_MainTex", null);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_Color", baseColor);
            mat.SetFloat("_Cull", 2f);
            mat.SetFloat("_CelThresholdLow", 0.32f);
            mat.SetFloat("_CelThresholdHigh", 0.48f);
            mat.SetFloat("_DirectDiffuseFill", 0.18f);
            mat.SetFloat("_AmbientSHStrength", 0f);
            mat.SetFloat("_CloudShadeStrength", 0.80f);

            mat.SetColor("_CharAmbientColor", new Color(0.472f, 0.494f, 0.591f, 1f));
            mat.SetColor("_ShadowBiasColor", new Color(0.248f, 0.294f, 0.424f, 1f));
            mat.SetColor("_CharKeyColor", new Color(0.526f, 0.505f, 0.472f, 1f));
            mat.SetVector("_CharKeyDir", new Vector4(-0.42f, 0.55f, 0.72f, 0f));
            mat.SetColor("_SssColor", new Color(0.32f, 0.34f, 0.40f, 1f));
            mat.SetColor("_RimColor", new Color(1.0f, 0.973f, 0.926f, 1f));

            mat.SetFloat("_IsFace", 0f);
            mat.SetFloat("_IsHair", 0f);
            mat.SetFloat("_RimStrength", 0.22f);
            mat.SetFloat("_HairSheenStrength", 0f);
            mat.SetFloat("_OutlineEnabled", 1f);
            mat.SetFloat("_OutlineWidthPx", outlinePx);
            mat.SetFloat("_OutlineDarken", 1.0f);
            mat.SetFloat("_OutlineZBias", 0f);
            mat.SetFloat("_UseOutlineVertexColorAlpha", 0f);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material EnsureWeaponMaterial(string matName, string textureFileName, Color fallbackTint)
        {
            EnsureFolder(WeaponsMaterialsDir);
            string matPath = WeaponsMaterialsDir + "/" + matName + ".mat";
            Shader shader = Shader.Find(WorldToonShaderName) ?? Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) return null;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            Texture2D tex = string.IsNullOrEmpty(textureFileName)
                ? null
                : AssetDatabase.LoadAssetAtPath<Texture2D>(WeaponsTexturesDir + "/" + textureFileName);

            mat.SetTexture("_BaseMap", tex);
            mat.SetTexture("_MainTex", tex);
            Color col = tex != null ? Color.white : fallbackTint;
            mat.SetColor("_BaseColor", col);
            mat.SetColor("_Color", col);
            if (mat.HasProperty("_CloudShadeStrength")) mat.SetFloat("_CloudShadeStrength", 0.35f);
            if (mat.HasProperty("_RimStrength")) mat.SetFloat("_RimStrength", 0.14f);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject EnsureRunedCleaverPrefab()
        {
            if (!File.Exists(RunedCleaverModelPath)) return null;
            EnsureFolder(WeaponsPrefabsDir);

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(RunedCleaverModelPath);
            if (fbx == null) return null;

            Material mat = EnsureWeaponMaterial("RunedCleaverSword_Mat", "RunedCleaverSword_Albedo.png", new Color(0.68f, 0.71f, 0.76f, 1f));

            GameObject root = new("Weapon_RunedCleaverSword");
            try
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
                model.name = "Mesh";
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;

                MeshRenderer[] mrs = model.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < mrs.Length; i++)
                {
                    AssignSingleMaterial(mrs[i], mat);
                }

                AddWeaponMarkers(root.transform, bladeBaseY: 0.16f, bladeTipY: 1.03f, secondaryGripY: -0.130f);
                return PrefabUtility.SaveAsPrefabAsset(root, RunedCleaverPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject EnsureLongswordPrefab()
        {
            if (!File.Exists(LongswordModelPath)) return null;
            EnsureFolder(WeaponsPrefabsDir);

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(LongswordModelPath);
            if (fbx == null) return null;

            Material steel = EnsureWeaponMaterial("Longsword_Steel", "Longsword_steel.png", new Color(0.76f, 0.79f, 0.84f, 1f));
            Material iron = EnsureWeaponMaterial("Longsword_Iron", "Longsword_iron.png", new Color(0.28f, 0.30f, 0.34f, 1f));
            Material leather = EnsureWeaponMaterial("Longsword_Leather", "Longsword_leather.png", new Color(0.32f, 0.22f, 0.16f, 1f));
            Material brass = EnsureWeaponMaterial("Longsword_Brass", "Longsword_brass.png", new Color(0.72f, 0.58f, 0.28f, 1f));

            GameObject root = new("Weapon_Longsword");
            try
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
                model.name = "Mesh";
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;

                MeshRenderer[] mrs = model.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < mrs.Length; i++)
                {
                    string n = mrs[i].name.ToLowerInvariant();
                    Material mat = n.Contains("blade") ? steel
                        : n.Contains("leather") || n.Contains("grip") ? leather
                        : n.Contains("brass") ? brass
                        : iron;
                    AssignSingleMaterial(mrs[i], mat);
                }

                AddWeaponMarkers(root.transform, bladeBaseY: 0.13f, bladeTipY: 0.99f, secondaryGripY: -0.115f);
                return PrefabUtility.SaveAsPrefabAsset(root, LongswordPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject EnsureXiphosPrefab()
        {
            if (!File.Exists(XiphosModelPath)) return null;
            EnsureFolder(WeaponsPrefabsDir);

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(XiphosModelPath);
            if (fbx == null) return null;

            Material bronze = EnsureWeaponMaterial("Xiphos_Bronze", "Xiphos_bronze.png", new Color(0.74f, 0.57f, 0.34f, 1f));
            Material iron = EnsureWeaponMaterial("Xiphos_Iron", "Xiphos_iron.png", new Color(0.32f, 0.34f, 0.38f, 1f));
            Material leather = EnsureWeaponMaterial("Xiphos_Leather", "Xiphos_leather.png", new Color(0.35f, 0.23f, 0.16f, 1f));

            GameObject root = new("Weapon_XiphosSword");
            try
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
                model.name = "Mesh";
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;

                MeshRenderer[] mrs = model.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < mrs.Length; i++)
                {
                    string n = mrs[i].name.ToLowerInvariant();
                    Material mat = n.Contains("blade") || n.Contains("bronze") ? bronze
                        : n.Contains("leather") || n.Contains("cord") ? leather
                        : iron;
                    AssignSingleMaterial(mrs[i], mat);
                }

                AddWeaponMarkers(root.transform, bladeBaseY: 0.11f, bladeTipY: 0.82f, secondaryGripY: null);
                return PrefabUtility.SaveAsPrefabAsset(root, XiphosPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void AssignSingleMaterial(MeshRenderer mr, Material mat)
        {
            if (mr == null || mat == null) return;
            Material[] slots = new Material[Mathf.Max(1, mr.sharedMaterials.Length)];
            for (int i = 0; i < slots.Length; i++) slots[i] = mat;
            mr.sharedMaterials = slots;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
        }

        private static void AddWeaponMarkers(Transform weaponRoot, float bladeBaseY, float bladeTipY, float? secondaryGripY)
        {
            GameObject baseGo = new("BladeBase");
            baseGo.transform.SetParent(weaponRoot, false);
            baseGo.transform.localPosition = new Vector3(0f, bladeBaseY, 0f);

            GameObject tipGo = new("BladeTip");
            tipGo.transform.SetParent(weaponRoot, false);
            tipGo.transform.localPosition = new Vector3(0f, bladeTipY, 0f);

            if (secondaryGripY.HasValue)
            {
                GameObject secGrip = new("SecondaryGrip");
                secGrip.transform.SetParent(weaponRoot, false);
                secGrip.transform.localPosition = new Vector3(0f, secondaryGripY.Value, 0f);
            }
        }

        /// <summary>
        /// Builds the 2-layer Humanoid NPC AnimatorController:
        ///   - Layer 0 (Base Layer): 2D Freeform Directional Locomotion Blend Tree (Idle + 8-way Walk +
        ///     8-way Run + 5-way Sprint), TurnLeft/TurnRight, and full-body ActionOverride state.
        ///   - Layer 1 (CombatStanceLayer, Upper-Body AvatarMask): 1H / 2H / Dual-Wield weapon stances
        ///     smoothly blended during combat locomotion and muted to 0 during full-body attacks.
        /// </summary>
        private static AnimatorController EnsureSparringAnimatorController(AvatarMask upperStanceMask)
        {
            EnsureFolder(DummyAnimationsDir);

            if (File.Exists(ControllerPath))
            {
                AssetDatabase.DeleteAsset(ControllerPath);
            }

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
            controller.AddParameter("SpeedNorm", AnimatorControllerParameterType.Float);
            controller.AddParameter("TurnState", AnimatorControllerParameterType.Int);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "LocomotionSpeedMul",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "WeaponStyle",
                type = AnimatorControllerParameterType.Int,
                defaultInt = (int)NpcWeaponHandlingStyle.TwoHanded
            });

            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            // --- LAYER 0: 2D Freeform Directional Locomotion + Turns + Full-Body ActionOverride ---
            BlendTree locoTree = new()
            {
                name = "Locomotion2D",
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = "MoveX",
                blendParameterY = "MoveZ",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(locoTree, controller);

            AnimationClip idleClip = LoadFirstClip(StandardMaleIdleFbxPath);
            AddMotionIfPresent(locoTree, idleClip, Vector2.zero);

            const float w = 0.50f;
            const float wd = 0.3536f;
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Walk/HumanM@Walk01_Forward.fbx"), new Vector2(0f, w));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Walk/HumanM@Walk01_ForwardLeft.fbx"), new Vector2(-wd, wd));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Walk/HumanM@Walk01_ForwardRight.fbx"), new Vector2(wd, wd));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Walk/HumanM@Walk01_Left.fbx"), new Vector2(-w, 0f));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Walk/HumanM@Walk01_Right.fbx"), new Vector2(w, 0f));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Walk/HumanM@Walk01_Backward.fbx"), new Vector2(0f, -w));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Walk/HumanM@Walk01_BackwardLeft.fbx"), new Vector2(-wd, -wd));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Walk/HumanM@Walk01_BackwardRight.fbx"), new Vector2(wd, -wd));

            const float r = 1.00f;
            const float rd = 0.7071f;
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Run/HumanM@Run01_Forward.fbx"), new Vector2(0f, r));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Run/HumanM@Run01_ForwardLeft.fbx"), new Vector2(-rd, rd));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Run/HumanM@Run01_ForwardRight.fbx"), new Vector2(rd, rd));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Run/HumanM@Run01_Left.fbx"), new Vector2(-r, 0f));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Run/HumanM@Run01_Right.fbx"), new Vector2(r, 0f));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Run/HumanM@Run01_Backward.fbx"), new Vector2(0f, -r));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Run/HumanM@Run01_BackwardLeft.fbx"), new Vector2(-rd, -rd));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Run/HumanM@Run01_BackwardRight.fbx"), new Vector2(rd, -rd));

            const float s = 1.45f;
            const float sd = 1.0253f;
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Sprint/HumanM@Sprint01_Forward.fbx"), new Vector2(0f, s));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Sprint/HumanM@Sprint01_ForwardLeft.fbx"), new Vector2(-sd, sd));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Sprint/HumanM@Sprint01_ForwardRight.fbx"), new Vector2(sd, sd));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Sprint/HumanM@Sprint01_Left.fbx"), new Vector2(-s, 0f));
            AddMotionIfPresent(locoTree, LoadFirstClip(MaleAnimRoot + "/Movement/Sprint/HumanM@Sprint01_Right.fbx"), new Vector2(s, 0f));

            AnimatorState locoState = sm.AddState("Locomotion", new Vector3(260f, 120f, 0f));
            locoState.motion = locoTree;
            locoState.speed = 1f;
            locoState.speedParameterActive = true;
            locoState.speedParameter = "LocomotionSpeedMul";
            sm.defaultState = locoState;

            AnimationClip turnLeftClip = LoadFirstClip(MaleAnimRoot + "/Movement/Turn/HumanM@Turn01_Left.fbx");
            AnimationClip turnRightClip = LoadFirstClip(MaleAnimRoot + "/Movement/Turn/HumanM@Turn01_Right.fbx");

            AnimatorState turnLeftState = sm.AddState("TurnLeft", new Vector3(120f, 250f, 0f));
            turnLeftState.motion = turnLeftClip != null ? turnLeftClip : idleClip;

            AnimatorState turnRightState = sm.AddState("TurnRight", new Vector3(400f, 250f, 0f));
            turnRightState.motion = turnRightClip != null ? turnRightClip : idleClip;

            AddTurnTransitions(locoState, turnLeftState, turnConditionVal: -1);
            AddTurnTransitions(locoState, turnRightState, turnConditionVal: 1);

            AnimationClip slotClip = new() { name = "Npc_ActionOverrideSlot" };
            AssetDatabase.AddObjectToAsset(slotClip, controller);
            AnimatorState actionOverrideState = sm.AddState("ActionOverride", new Vector3(540f, 120f, 0f));
            actionOverrideState.motion = slotClip;

            // Dedicated named full-body attack states (zero runtime AnimatorOverrideController rebind stutter!)
            AddNamedAttackState(sm, "Attack_HeavyWideSlash", LoadFirstClip(Clip1HHeavyWideSlashPath), new Vector3(540f, 200f, 0f));
            AddNamedAttackState(sm, "Attack_ChainedCrossCombo", LoadFirstClip(Clip1HChainedCrossComboPath), new Vector3(540f, 260f, 0f));
            AddNamedAttackState(sm, "Attack_LungingPiercer", LoadFirstClip(Clip1HLungingPiercerPath), new Vector3(540f, 320f, 0f));
            AddNamedAttackState(sm, "Attack_TwoHandedOverheadBreaker", LoadFirstClip(Clip2HOverheadBreakerPath), new Vector3(540f, 380f, 0f));
            AddNamedAttackState(sm, "Attack_Special_WhirlwindCleave", LoadFirstClip(Clip2HWhirlwindCleavePath), new Vector3(540f, 440f, 0f));
            AddNamedAttackState(sm, "Attack_DualWieldTwinCrossFlurry", LoadFirstClip(ClipDWTwinCrossFlurryPath), new Vector3(540f, 500f, 0f));
            AddNamedAttackState(sm, "React_Deflected", LoadFirstClip(ClipDeflectedRecoilPath), new Vector3(540f, 580f, 0f));

            // --- LAYER 1: Upper-Body Weapon Stance Guard Layer (1H / 2H / Dual-Wield) ---
            AnimatorStateMachine stanceSm = new()
            {
                name = "CombatStanceLayer",
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(stanceSm, controller);

            AnimationClip stance1H = LoadFirstClip(ClipStance1HPath) ?? idleClip;
            AnimationClip stance2H = LoadFirstClip(ClipStance2HPath) ?? stance1H;
            AnimationClip stanceDW = LoadFirstClip(ClipStanceDWPath) ?? stance1H;

            AnimatorState st1H = stanceSm.AddState("Stance_1H", new Vector3(240f, 60f, 0f));
            st1H.motion = stance1H;

            AnimatorState st2H = stanceSm.AddState("Stance_2H", new Vector3(240f, 160f, 0f));
            st2H.motion = stance2H;
            stanceSm.defaultState = st2H;

            AnimatorState stDW = stanceSm.AddState("Stance_DW", new Vector3(240f, 260f, 0f));
            stDW.motion = stanceDW;

            AddStyleTransitions(stanceSm, st1H, (int)NpcWeaponHandlingStyle.OneHanded);
            AddStyleTransitions(stanceSm, st2H, (int)NpcWeaponHandlingStyle.TwoHanded);
            AddStyleTransitions(stanceSm, stDW, (int)NpcWeaponHandlingStyle.DualWield);

            AnimatorControllerLayer stanceLayer = new()
            {
                name = "CombatStanceLayer",
                stateMachine = stanceSm,
                avatarMask = upperStanceMask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 0f
            };
            controller.AddLayer(stanceLayer);

            EditorUtility.SetDirty(locoTree);
            EditorUtility.SetDirty(stanceSm);
            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void AddNamedAttackState(AnimatorStateMachine sm, string stateName, AnimationClip clip, Vector3 pos)
        {
            if (sm == null || clip == null) return;
            AnimatorState st = sm.AddState(stateName, pos);
            st.motion = clip;
        }

        private static void AddStyleTransitions(AnimatorStateMachine sm, AnimatorState targetState, int styleValue)
        {
            AnimatorStateTransition t = sm.AddAnyStateTransition(targetState);
            t.hasExitTime = false;
            t.canTransitionToSelf = false;
            t.duration = 0.18f;
            t.AddCondition(AnimatorConditionMode.Equals, styleValue, "WeaponStyle");
        }

        private static void AddTurnTransitions(AnimatorState locoState, AnimatorState turnState, int turnConditionVal)
        {
            AnimatorStateTransition enter = locoState.AddTransition(turnState);
            enter.hasExitTime = false;
            enter.duration = 0.12f;
            enter.AddCondition(AnimatorConditionMode.Equals, turnConditionVal, "TurnState");

            AnimatorStateTransition exit = turnState.AddTransition(locoState);
            exit.hasExitTime = false;
            exit.duration = 0.14f;
            exit.AddCondition(AnimatorConditionMode.NotEqual, turnConditionVal, "TurnState");
        }

        private static void AddMotionIfPresent(BlendTree tree, AnimationClip clip, Vector2 position)
        {
            if (tree == null || clip == null) return;
            tree.AddChild(clip, position);
        }

        private static AnimationClip LoadFirstClip(string fbxPath)
        {
            if (!File.Exists(fbxPath)) return null;
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    return clip;
                }
            }
            return null;
        }

        private static GameObject EnsureDummyPrefab(
            Avatar avatar,
            AnimatorController controller,
            HumanoidNpcCombatConfig npcConfig,
            Material surfaceMat,
            Material jointsMat,
            GameObject runedCleaverPrefab,
            GameObject longswordPrefab,
            GameObject xiphosPrefab)
        {
            EnsureFolder(DummyPrefabsDir);

            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(DummyModelPath);
            if (fbxAsset == null) return null;

            GameObject root = new("CombatDummy_XBot");
            try
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
                model.name = "XBot_Model";
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * DummyModelScale;

                SkinnedMeshRenderer[] smrs = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < smrs.Length; i++)
                {
                    SkinnedMeshRenderer smr = smrs[i];
                    bool isJoints = smr.name.ToLowerInvariant().Contains("joint");
                    Material mat = isJoints ? jointsMat : surfaceMat;
                    if (mat != null)
                    {
                        Material[] slots = new Material[Mathf.Max(1, smr.sharedMaterials.Length)];
                        for (int m = 0; m < slots.Length; m++) slots[m] = mat;
                        smr.sharedMaterials = slots;
                    }
                    smr.shadowCastingMode = ShadowCastingMode.On;
                    smr.receiveShadows = true;
                    smr.updateWhenOffscreen = true;
                }

                Animator anim = model.GetComponent<Animator>();
                if (anim == null) anim = model.AddComponent<Animator>();
                anim.avatar = avatar;
                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                GameObject defaultRight = runedCleaverPrefab != null ? runedCleaverPrefab : longswordPrefab;

                // 1. Reusable anatomical weapon mount (with SecondaryGrip pommel query + left-hand 2H grip curl)
                HumanoidWeaponMount weaponMount = root.AddComponent<HumanoidWeaponMount>();
                weaponMount.ConfigureDefaults(defaultRight, null, anim);
                weaponMount.ResolveBonesAndSockets(forceRefresh: true);
                if (defaultRight != null)
                {
                    weaponMount.Equip(WeaponHandSlot.RightHand, defaultRight);
                }

                // 2. Lock-on targetable focus point at Miorine-matched chest height (~1.24 m)
                GameObject lockFocus = new("LockOnFocus");
                lockFocus.transform.SetParent(root.transform, false);
                lockFocus.transform.localPosition = new Vector3(0f, DummyLockOnFocusHeight, 0f);
                CameraTargetable targetable = root.AddComponent<CameraTargetable>();
                SerializedObject targetSo = new(targetable);
                SerializedProperty focusProp = targetSo.FindProperty("focusPoint");
                if (focusProp != null) focusProp.objectReferenceValue = lockFocus.transform;
                targetSo.ApplyModifiedPropertiesWithoutUndo();

                // 3. Modular Soulslike Humanoid NPC runtime stack
                HumanoidNpcMotor npcMotor = root.AddComponent<HumanoidNpcMotor>();
                npcMotor.Configure(npcConfig);

                HumanoidNpcAnimationDriver animDriver = root.AddComponent<HumanoidNpcAnimationDriver>();
                animDriver.Configure(anim, npcMotor, npcConfig, weaponMount);

                HumanoidNpcCombatExecutor combatExec = root.AddComponent<HumanoidNpcCombatExecutor>();
                combatExec.Configure(npcConfig, npcMotor, animDriver, weaponMount);

                HumanoidNpcBrain npcBrain = root.AddComponent<HumanoidNpcBrain>();
                npcBrain.Configure(npcConfig, npcMotor, combatExec, animDriver, lockFocus.transform);
                npcBrain.SetWeaponHandlingProfile(NpcWeaponHandlingStyle.TwoHanded, allowMixed1HAnd2H: true);

                // 4. Thin DevGym sparring harness (N cycles 1H/2H/Dual-Wield loadouts, F10 toggles AI vs passive dummy)
                CombatSparringDummyController gymHarness = root.AddComponent<CombatSparringDummyController>();
                gymHarness.ConfigureSetup(
                    weaponMount,
                    npcBrain,
                    runedCleaverPrefab,
                    longswordPrefab,
                    xiphosPrefab,
                    runedCleaverPrefab != null ? SparringWeaponLoadout.RunedCleaver : SparringWeaponLoadout.Longsword);

                // 5. Grounding contact shadow matching Miorine_Sample
                CharacterContactShadow contactShadow = root.AddComponent<CharacterContactShadow>();
                Material shadowMat = AssetDatabase.LoadAssetAtPath<Material>(ContactShadowMatPath);
                if (shadowMat != null) contactShadow.Configure(shadowMat);

                // 6. Solid humanoid capsule matching Miorine_Sample.prefab (height 1.95 m, radius 0.32 m, center Y = 0.975 m)
                CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
                cc.radius = DummyColliderRadius;
                cc.height = DummyColliderHeight;
                cc.center = new Vector3(0f, DummyColliderHeight * 0.5f, 0f);

                return PrefabUtility.SaveAsPrefabAsset(root, DummyPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void EnsureDummyInMovementGymAsset()
        {
            if (!File.Exists(MovementGymPath)) return;

            Scene active = SceneManager.GetActiveScene();
            if (active.path == MovementGymPath)
            {
                EnsureDummyInScene(active, saveScene: !active.isDirty);
                return;
            }

            if (active.isDirty) return;

            string prevScenePath = active.path;
            Scene gymScene = EditorSceneManager.OpenScene(MovementGymPath, OpenSceneMode.Single);
            try
            {
                EnsureDummyInScene(gymScene, saveScene: true);
            }
            finally
            {
                if (!string.IsNullOrEmpty(prevScenePath) && prevScenePath != MovementGymPath && File.Exists(prevScenePath))
                {
                    EditorSceneManager.OpenScene(prevScenePath, OpenSceneMode.Single);
                }
            }
        }

        private static WeaponDefinition EnsureRunedCleaverWeaponDefinition(GameObject runedCleaverPrefab)
        {
            EnsureFolder(CombatSettingsDir);
            WeaponDefinition def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(RunedCleaverDefPath);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<WeaponDefinition>();
                AssetDatabase.CreateAsset(def, RunedCleaverDefPath);
            }

            def.weaponId = "RunedCleaverSword";
            def.displayName = "Runed Cleaver";
            def.equippedPrefab = runedCleaverPrefab;
            def.preferredSlot = WeaponHandSlot.RightHand;
            def.bladeHitRadius = 0.44f;
            def.lightAttackImpulse = 0.92f;
            def.heavyAttackImpulse = 1.40f;
            def.parryPostureDamageMultiplier = 1.0f;
            def.pickupGroundHeight = 0.62f;
            def.pickupRestEuler = new Vector3(162f, 25f, 14f);
            EditorUtility.SetDirty(def);
            return def;
        }

        private static ParryConfig EnsureDefaultParryConfigAsset()
        {
            EnsureFolder(CombatSettingsDir);
            ParryConfig cfg = AssetDatabase.LoadAssetAtPath<ParryConfig>(DefaultParryConfigPath);
            if (cfg == null)
            {
                cfg = ScriptableObject.CreateInstance<ParryConfig>();
                AssetDatabase.CreateAsset(cfg, DefaultParryConfigPath);
                EditorUtility.SetDirty(cfg);
            }
            return cfg;
        }

        private static Material EnsurePickupGroundRingMaterial()
        {
            EnsureFolder(WeaponsMaterialsDir);
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (sh == null) return null;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(PickupRingMatPath);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, PickupRingMatPath);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            Color gold = new(0.98f, 0.84f, 0.42f, 0.62f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", gold);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", gold);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject EnsureRunedCleaverPickupPrefab(WeaponDefinition weaponDef, Material ringMat)
        {
            if (weaponDef == null || weaponDef.equippedPrefab == null) return null;
            EnsureFolder(WeaponsPrefabsDir);

            GameObject root = new(PickupSceneObjectName);
            try
            {
                WorldWeaponPickup pickup = root.AddComponent<WorldWeaponPickup>();
                pickup.Configure(weaponDef, radius: 2.6f, destroyWhenCollected: true, ringMaterial: ringMat);
                return PrefabUtility.SaveAsPrefabAsset(root, RunedCleaverPickupPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void EnsureDummyInScene(Scene scene, bool saveScene)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DummyPrefabPath);
            if (prefab == null) return;

            Transform actorsRoot = null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == "GymActors")
                {
                    actorsRoot = roots[i].transform;
                    break;
                }
            }

            GameObject inst = PlaceOrUpdateInstance(scene, prefab, actorsRoot);
            GameObject pickupInst = PlaceOrUpdatePickupInstance(scene, actorsRoot);
            bool playerWired = EnsurePlayerEquipmentAndParryInScene(scene);

            if ((inst != null || pickupInst != null || playerWired) && saveScene)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        private static GameObject PlaceOrUpdatePickupInstance(Scene scene, Transform parent)
        {
            GameObject pickupPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RunedCleaverPickupPrefabPath);
            if (pickupPrefab == null) return null;

            GameObject existing = null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length && existing == null; i++)
            {
                if (roots[i].name == PickupSceneObjectName)
                {
                    existing = roots[i];
                    break;
                }
                Transform found = roots[i].transform.Find(PickupSceneObjectName);
                if (found != null)
                {
                    existing = found.gameObject;
                    break;
                }
            }

            Quaternion rot = Quaternion.Euler(0f, 35f, 0f);
            if (existing != null)
            {
                existing.transform.SetPositionAndRotation(DevGymPickupPosition, rot);
                return existing;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(pickupPrefab, scene);
            inst.name = PickupSceneObjectName;
            if (parent != null) inst.transform.SetParent(parent, false);
            inst.transform.SetPositionAndRotation(DevGymPickupPosition, rot);
            return inst;
        }

        private static bool EnsurePlayerEquipmentAndParryInScene(Scene scene)
        {
            CharacterLocomotionController playerLoco = null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length && playerLoco == null; i++)
            {
                playerLoco = roots[i].GetComponentInChildren<CharacterLocomotionController>(true);
            }
            if (playerLoco == null) return false;

            GameObject playerGo = playerLoco.gameObject;
            CharacterRigController rig = playerGo.GetComponentInChildren<CharacterRigController>(true);
            Animator playerAnim = rig != null
                ? rig.GetComponentInChildren<Animator>(true)
                : playerGo.GetComponentInChildren<Animator>(true);

            HumanoidWeaponMount mount = playerGo.GetComponent<HumanoidWeaponMount>() ?? playerGo.AddComponent<HumanoidWeaponMount>();
            mount.ConfigureDefaults(null, null, playerAnim);
            mount.SetWeaponWorldScale(0.88f);
            mount.ResolveBonesAndSockets(forceRefresh: true);

            CharacterEquipmentController equipment = playerGo.GetComponent<CharacterEquipmentController>() ?? playerGo.AddComponent<CharacterEquipmentController>();
            equipment.Configure(mount);

            ParryDeflectionFeedbackVfx feedbackVfx = playerGo.GetComponent<ParryDeflectionFeedbackVfx>() ?? playerGo.AddComponent<ParryDeflectionFeedbackVfx>();

            ParryConfig parryConfig = AssetDatabase.LoadAssetAtPath<ParryConfig>(DefaultParryConfigPath);
            CharacterParryController parryCtrl = playerGo.GetComponent<CharacterParryController>() ?? playerGo.AddComponent<CharacterParryController>();
            parryCtrl.Configure(parryConfig, equipment, feedbackVfx);

            CharacterWeaponCombatController weaponCombat = playerGo.GetComponent<CharacterWeaponCombatController>() ?? playerGo.AddComponent<CharacterWeaponCombatController>();
            weaponCombat.Configure(equipment, parryCtrl, feedbackVfx);

            CharacterSwordPoseDriver swordPose = playerGo.GetComponent<CharacterSwordPoseDriver>() ?? playerGo.AddComponent<CharacterSwordPoseDriver>();
            swordPose.Configure(rig, equipment, parryCtrl, weaponCombat);

            EditorUtility.SetDirty(mount);
            EditorUtility.SetDirty(equipment);
            EditorUtility.SetDirty(feedbackVfx);
            EditorUtility.SetDirty(parryCtrl);
            EditorUtility.SetDirty(weaponCombat);
            EditorUtility.SetDirty(swordPose);
            EditorUtility.SetDirty(playerGo);
            return true;
        }

        private static GameObject PlaceOrUpdateInstance(Scene scene, GameObject prefab, Transform parent)
        {
            Vector3 toHub = DevGymPlayerWarpPosition - DevGymDummyPosition;
            toHub.y = 0f;
            Quaternion faceHubRot = toHub.sqrMagnitude > 1e-4f
                ? Quaternion.LookRotation(toHub.normalized, Vector3.up)
                : Quaternion.Euler(0f, -115f, 0f);

            GameObject existing = null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length && existing == null; i++)
            {
                if (roots[i].name == SceneObjectName)
                {
                    existing = roots[i];
                    break;
                }
                Transform found = roots[i].transform.Find(SceneObjectName);
                if (found != null)
                {
                    existing = found.gameObject;
                    break;
                }
            }

            if (existing != null)
            {
                existing.transform.SetPositionAndRotation(DevGymDummyPosition, faceHubRot);
                return existing;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            inst.name = SceneObjectName;
            if (parent != null) inst.transform.SetParent(parent, false);
            inst.transform.SetPositionAndRotation(DevGymDummyPosition, faceHubRot);
            return inst;
        }

        private static void EnsureFolder(string folderPath)
        {
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
