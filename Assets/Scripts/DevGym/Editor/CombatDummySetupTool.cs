using System.IO;
using EtherealStar.CameraRig;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using EtherealStar.Npc;
using EtherealStar.Vfx;
using EtherealStar.Vfx.Editor;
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

            if (assetPath == CombatDummySetupTool.OdachiGreatswordModelPath ||
                assetPath == CombatDummySetupTool.RunedCleaverModelPath ||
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
                    p == CombatDummySetupTool.OdachiGreatswordModelPath ||
                    p == CombatDummySetupTool.RunedCleaverModelPath ||
                    p == CombatDummySetupTool.LongswordModelPath ||
                    p == CombatDummySetupTool.XiphosModelPath ||
                    p.StartsWith(CombatDummySetupTool.SwordSlashTexturesDir + "/") ||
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
        public const string OdachiGreatswordDefPath = CombatSettingsDir + "/WeaponDef_OdachiGreatsword.asset";
        public const string RunedCleaverDefPath = CombatSettingsDir + "/WeaponDef_RunedCleaver.asset";
        public const string DefaultParryConfigPath = CombatSettingsDir + "/DefaultParryConfig.asset";

        public const string VfxSettingsDir = "Assets/Settings/VFX";
        public const string StylizedMaterialsDir = "Assets/Materials/Stylized";
        public const string SwordSlashTexturesDir = "Assets/Textures/VFX/SwordSlash";
        public const string TexMainPath = SwordSlashTexturesDir + "/TexMain.png";
        public const string TexEdgePath = SwordSlashTexturesDir + "/TexEdge.png";
        public const string TexNoisePath = SwordSlashTexturesDir + "/TexNoise.png";
        public const string SlashMainMaterialPath = StylizedMaterialsDir + "/SlashMain.mat";
        public const string SlashEdgeMaterialPath = StylizedMaterialsDir + "/SlashEdge.mat";
        public const string SlashWindMaterialPath = StylizedMaterialsDir + "/SlashWind.mat";
        public const string SlashSparkMaterialPath = StylizedMaterialsDir + "/SlashSpark.mat";
        public const string SlashImpactMaterialPath = StylizedMaterialsDir + "/SlashImpact.mat";

        // Completely separate Hit-Confirmed Slash material & preset copies (ZTest Always overlay on top of character, zero coupling to Main Swing Slash)
        public const string HitSlashMainMaterialPath = StylizedMaterialsDir + "/HitSlashMain.mat";
        public const string HitSlashEdgeMaterialPath = StylizedMaterialsDir + "/HitSlashEdge.mat";
        public const string HitSlashWindMaterialPath = StylizedMaterialsDir + "/HitSlashWind.mat";
        public const string HitSlashSparkMaterialPath = StylizedMaterialsDir + "/HitSlashSpark.mat";
        public const string HitSlashImpactMaterialPath = StylizedMaterialsDir + "/HitSlashImpact.mat";
        public const string HitSlashDefaultPresetPath = VfxSettingsDir + "/HitSlash_Default.asset";
        public const string HitSlashCritGoldPresetPath = VfxSettingsDir + "/HitSlash_CritGold.asset";
        public const string SwordSlashEnemySteelPresetPath = VfxSettingsDir + "/SwordSlash_EnemySteel.asset";
        public const string SwordSlashPlayerAzurePresetPath = VfxSettingsDir + "/SwordSlash_PlayerAzure.asset";
        public const string SwordSlashHeavyGoldPresetPath = VfxSettingsDir + "/SwordSlash_HeavyGold.asset";
        public const string SwordSlashDeflectCounterPresetPath = VfxSettingsDir + "/SwordSlash_DeflectCounter.asset";
        public const string SwordSlashPerilousCrimsonPresetPath = VfxSettingsDir + "/SwordSlash_PerilousCrimson.asset";

        public const string WeaponsRootDir = "Assets/Weapons";
        public const string WeaponsModelsDir = WeaponsRootDir + "/Models";
        public const string WeaponsTexturesDir = WeaponsRootDir + "/Textures";
        public const string WeaponsMaterialsDir = WeaponsRootDir + "/Materials";
        public const string WeaponsPrefabsDir = WeaponsRootDir + "/Prefabs";

        public const string OdachiGreatswordModelPath = WeaponsModelsDir + "/OdachiGreatsword.fbx";
        public const string RunedCleaverModelPath = WeaponsModelsDir + "/RunedCleaverSword.fbx";
        public const string XiphosModelPath = WeaponsModelsDir + "/XiphosSword.fbx";
        public const string LongswordModelPath = WeaponsModelsDir + "/Longsword.fbx";
        public const string OdachiGreatswordPrefabPath = WeaponsPrefabsDir + "/Weapon_OdachiGreatsword.prefab";
        public const string RunedCleaverPrefabPath = WeaponsPrefabsDir + "/Weapon_RunedCleaverSword.prefab";
        public const string XiphosPrefabPath = WeaponsPrefabsDir + "/Weapon_XiphosSword.prefab";
        public const string LongswordPrefabPath = WeaponsPrefabsDir + "/Weapon_Longsword.prefab";
        public const string RunedCleaverPickupPrefabPath = WeaponsPrefabsDir + "/Pickup_RunedCleaverSword.prefab";
        public const string PickupRingMatPath = WeaponsMaterialsDir + "/Pickup_GroundRing.mat";

        // Authored 60fps full-body Humanoid combat clips (generated by Tools/generate-combat-dummy-attacks.py)
        public const string ClipStance1HPath = DummyClipsDir + "/Npc_Stance_1H_Guard.fbx";
        public const string ClipStance2HPath = DummyClipsDir + "/Npc_Stance_2H_Guard.fbx";
        public const string ClipStanceDWPath = DummyClipsDir + "/Npc_Stance_DW_Guard.fbx";
        public const string Clip1HAnimeInwardSlashPath = DummyClipsDir + "/Npc_1H_AnimeInwardSlash.fbx";
        public const string Clip2HDoubleSpinSlashPath = DummyClipsDir + "/Npc_2H_DoubleSpinSlash.fbx";
        public const string Clip2HChargedPiercePath = DummyClipsDir + "/Npc_2H_ChargedPierce.fbx";
        public const string Clip2HTurnaroundBackSlashPath = DummyClipsDir + "/Npc_2H_TurnaroundBackSlash.fbx";
        public const string ClipDeflectedRecoilPath = DummyClipsDir + "/Npc_DeflectedRecoil.fbx";

        private const string MaleAnimRoot = "Assets/Kevin Iglesias/Human Animations/Animations/Male";
        private const string StandardMaleIdleFbxPath = MaleAnimRoot + "/Idles/HumanM@Idle01.fbx";
        private const string MovementGymPath = "Assets/Scenes/MovementGym.unity";
        private const string CharacterShaderName = "Stylized/Character Lit";
        private const string WorldToonShaderName = "Stylized/World Toon Lit";
        private const string ContactShadowMatPath = "Assets/Island/Materials/Mat_Island_ContactShadow.mat";

        public const string SceneObjectName = "CombatDummy_XBot_Sparring";
        public const string PickupSceneObjectName = "Pickup_RunedCleaverSword";
        public const bool SpawnDevGymWorldPickupInScene = false;
        private const string LegacySlashTestRangeObjectName = "SlashVfx_HitConfirmedTestRange";
        public static readonly Vector3 DevGymDummyPosition = new(11.5f, 0f, 3.5f);
        public static readonly Vector3 DevGymPlayerWarpPosition = new(7.0f, 0f, 1.5f);
        public static readonly Vector3 DevGymPickupPosition = new(8.65f, 0f, 2.25f);

        // Exact Miorine_Sample humanoid scale match (1.8092 m * 1.08 = 1.9539 m, CapsuleCollider 1.95 m / r 0.32 m)
        public const float DummyModelScale = 1.08f;
        public const float DummyColliderHeight = 1.95f;
        public const float DummyColliderRadius = 0.32f;
        public const float DummyLockOnFocusHeight = 1.24f;

        private const string SessionVerifiedKey = "CombatDummySetupTool.VerifiedV50";

        private static bool pendingAutoSetup;
        private static bool isRunning;

        static CombatDummySetupTool()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            if (!SessionState.GetBool(SessionVerifiedKey, false) ||
                !File.Exists(DummyPrefabPath) ||
                !File.Exists(DefaultNpcConfigPath) ||
                !File.Exists(UpperStanceMaskPath) ||
                !File.Exists(OdachiGreatswordPrefabPath) ||
                !File.Exists(OdachiGreatswordDefPath) ||
                !File.Exists(RunedCleaverPrefabPath) ||
                !File.Exists(LongswordPrefabPath) ||
                !File.Exists(XiphosPrefabPath) ||
                !File.Exists(RunedCleaverDefPath) ||
                !File.Exists(DefaultParryConfigPath) ||
                !File.Exists(RunedCleaverPickupPrefabPath) ||
                !File.Exists(SlashMainMaterialPath) ||
                !File.Exists(SlashEdgeMaterialPath) ||
                !File.Exists(SlashWindMaterialPath) ||
                !File.Exists(SlashSparkMaterialPath) ||
                !File.Exists(SlashImpactMaterialPath) ||
                !File.Exists(HitSlashMainMaterialPath) ||
                !File.Exists(HitSlashDefaultPresetPath) ||
                !File.Exists(HitSlashCritGoldPresetPath) ||
                !File.Exists(SwordSlashEnemySteelPresetPath))
            {
                ScheduleAutoSetup();
            }
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode &&
                !SessionState.GetBool(SessionVerifiedKey, false))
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
            if (isRunning || mode != OpenSceneMode.Single ||
                Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }
            if (scene.path == MovementGymPath && File.Exists(DummyPrefabPath))
            {
                EnsureDummyInScene(scene, saveScene: false);
            }
        }

        private static void PollAutoSetup()
        {
            if (Application.isPlaying || EditorApplication.isCompiling ||
                EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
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
                File.Exists(OdachiGreatswordPrefabPath) &&
                File.Exists(OdachiGreatswordDefPath) &&
                File.Exists(RunedCleaverPrefabPath) &&
                File.Exists(LongswordPrefabPath) &&
                File.Exists(XiphosPrefabPath) &&
                File.Exists(RunedCleaverDefPath) &&
                File.Exists(DefaultParryConfigPath) &&
                File.Exists(RunedCleaverPickupPrefabPath) &&
                File.Exists(SlashMainMaterialPath) &&
                File.Exists(SlashEdgeMaterialPath) &&
                File.Exists(SlashWindMaterialPath) &&
                File.Exists(SlashSparkMaterialPath) &&
                File.Exists(SlashImpactMaterialPath) &&
                File.Exists(HitSlashMainMaterialPath) &&
                File.Exists(HitSlashDefaultPresetPath) &&
                File.Exists(HitSlashCritGoldPresetPath) &&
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
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                ScheduleAutoSetup();
                return;
            }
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

                // 1. Ensure all authored full-body combat clips are imported cleanly as Humanoid clips
                EnsureCombatClipImportersConfigured(avatar);

                // 2. Weapon prefabs with BladeBase, BladeTip, and SecondaryGrip pommel sockets
                GameObject odachiGreatswordPrefab = EnsureOdachiGreatswordPrefab();
                GameObject runedCleaverPrefab = EnsureRunedCleaverPrefab();
                GameObject longswordPrefab = EnsureLongswordPrefab();
                GameObject xiphosPrefab = EnsureXiphosPrefab();

                // 2b. Weapon Definitions, Player Weapon Pickup & Sekiro Precision Parry Config
                EnsureOdachiGreatswordWeaponDefinition(odachiGreatswordPrefab);
                WeaponDefinition runedCleaverDef = EnsureRunedCleaverWeaponDefinition(runedCleaverPrefab);
                ParryConfig parryConfig = EnsureDefaultParryConfigAsset();
                Material pickupRingMat = EnsurePickupGroundRingMaterial();
                EnsureRunedCleaverPickupPrefab(runedCleaverDef, pickupRingMat);

                // 2c. Locked Main Swing Slash Materials & Presets (Steps 1-7 baseline — untouched)
                EnsureSwordSlashTexturesImported(out Texture2D texMain, out Texture2D texEdge, out Texture2D texNoise);
                EnsureSwordSlashMaterialAssets(
                    texMain,
                    texEdge,
                    texNoise,
                    out Material slashMainMat,
                    out Material slashEdgeMat,
                    out Material slashWindMat,
                    out Material slashSparkMat,
                    out Material slashImpactMat);
                SwordSlashVfxPreset enemySteelSlash = EnsureSwordSlashPresetAsset(SwordSlashEnemySteelPresetPath, SwordSlashStyleKind.EnemySteel, texMain, texEdge, texNoise);
                EnsureSwordSlashPresetAsset(SwordSlashPlayerAzurePresetPath, SwordSlashStyleKind.PlayerAzure, texMain, texEdge, texNoise);
                EnsureSwordSlashPresetAsset(SwordSlashHeavyGoldPresetPath, SwordSlashStyleKind.HeavyGold, texMain, texEdge, texNoise);
                EnsureSwordSlashPresetAsset(SwordSlashDeflectCounterPresetPath, SwordSlashStyleKind.DeflectCounter, texMain, texEdge, texNoise);
                EnsureSwordSlashPresetAsset(SwordSlashPerilousCrimsonPresetPath, SwordSlashStyleKind.PerilousCrimson, texMain, texEdge, texNoise);

                // 2d. Isolated Hit-Confirmed Slash Overlay Material & Preset Assets (separate from Main Swing Slash!)
                EnsureHitSlashMaterialAssets(
                    texMain,
                    texEdge,
                    texNoise,
                    out Material hitMainMat,
                    out Material hitEdgeMat,
                    out Material hitWindMat,
                    out Material hitSparkMat,
                    out Material hitImpactMat);
                SwordSlashVfxPreset hitDefaultPreset = EnsureHitSlashPresetAsset(HitSlashDefaultPresetPath, isCrit: false, texMain, texEdge, texNoise);
                SwordSlashVfxPreset hitCritGoldPreset = EnsureHitSlashPresetAsset(HitSlashCritGoldPresetPath, isCrit: true, texMain, texEdge, texNoise);

                // 3. Default Soulslike NPC Combat Config wired with our stylized AnimeInwardSlash clip + EnemySteel slash preset
                HumanoidNpcCombatConfig npcConfig = EnsureDefaultNpcConfigAsset(enemySteelSlash);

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
                if (boundAttacks < 3)
                {
                    Debug.LogError($"[CombatDummySetupTool] Only {boundAttacks}/3 full-body attack clips bound! Re-run Tools/generate-combat-dummy-attacks.py or check FBX rig import.");
                }

                // 5. X Bot Sparring Dummy prefab matched to Miorine_Sample scale + modular NPC stack + separate Main/Hit Slash
                GameObject dummyPrefab = EnsureDummyPrefab(
                    avatar,
                    controller,
                    npcConfig,
                    enemySteelSlash,
                    slashMainMat,
                    slashEdgeMat,
                    slashWindMat,
                    slashSparkMat,
                    slashImpactMat,
                    hitDefaultPreset,
                    hitCritGoldPreset,
                    hitMainMat,
                    hitEdgeMat,
                    hitWindMat,
                    hitSparkMat,
                    hitImpactMat,
                    surfaceMat,
                    jointsMat,
                    odachiGreatswordPrefab,
                    runedCleaverPrefab,
                    longswordPrefab,
                    xiphosPrefab);

                if (dummyPrefab != null)
                {
                    EnsureDummyInMovementGymAsset();
                    SessionState.SetBool(SessionVerifiedKey, true);
                    AssetDatabase.SaveAssets();
                    Debug.Log($"[CombatDummySetupTool] Built {DummyPrefabPath} (Miorine-matched 1.95 m, dedicated 2H OdachiGreatsword + fluid DoubleSpinSlash + deflected recoil), {OdachiGreatswordPrefabPath}, {RunedCleaverPickupPrefabPath}, {DefaultParryConfigPath}, and wired MovementGym player equipment/parry stack.");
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
                Clip1HAnimeInwardSlashPath,
                Clip2HDoubleSpinSlashPath,
                Clip2HChargedPiercePath,
                Clip2HTurnaroundBackSlashPath,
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

        public static HumanoidNpcCombatConfig EnsureDefaultNpcConfigAsset(SwordSlashVfxPreset defaultEnemySlashPreset = null)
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
            else
            {
                bool hasAnimeInward = cfg.attacks != null && cfg.attacks.Exists(a => a != null && a.attackId == "AnimeInwardSlash");
                bool hasDoubleSpin = cfg.attacks != null && cfg.attacks.Exists(a => a != null && a.attackId == "DoubleSpinSlash");
                bool hasChargedPierce = cfg.attacks != null && cfg.attacks.Exists(a => a != null && a.attackId == "ChargedPierce");
                bool hasTurnaroundBackSlash = cfg.attacks != null && cfg.attacks.Exists(a => a != null && a.attackId == "TurnaroundBackSlash");
                bool hasLegacyAttacks = cfg.attacks != null && cfg.attacks.Exists(a => a != null &&
                    (a.attackId == "HeavyWideSlash" ||
                     a.attackId == "AnimeBackhandSlash" ||
                     a.attackId == "ChainedCrossCombo" ||
                     a.attackId == "LungingPiercer" ||
                     a.attackId == "TwoHandedOverheadBreaker" ||
                     a.attackId == "Special_WhirlwindCleave" ||
                     a.attackId == "DualWieldTwinCrossFlurry"));

                // Dedicated 2H Odachi Greatsword roster: DoubleSpinSlash + ChargedPierce (legacy 1H disabled)
                NpcAttackDefinition existingSpin = cfg.attacks != null ? cfg.attacks.Find(a => a != null && a.attackId == "DoubleSpinSlash") : null;
                bool spinNeedsOdachiUpgrade = existingSpin != null &&
                    (existingSpin.enableAnimeSquashStretch ||
                     existingSpin.useTwoHandedGripIk ||
                     existingSpin.slashRadius < 2.0f ||
                     !existingSpin.slashSweepClockwise ||
                     existingSpin.enableAttackMotionBlur ||
                     !existingSpin.enableAttackSpeedLines);

                NpcAttackDefinition existingPierce = cfg.attacks != null ? cfg.attacks.Find(a => a != null && a.attackId == "ChargedPierce") : null;
                bool pierceNeedsUpgrade = existingPierce != null &&
                    (!existingPierce.allowSignedDisplacement ||
                     existingPierce.useTwoHandedGripIk ||
                     existingPierce.enableAttackMotionBlur ||
                     !existingPierce.enableAttackSpeedLines ||
                     !existingPierce.speedLinesIsBlitzRush ||
                     existingPierce.enableBlitzGroundBreak ||
                     !existingPierce.enableWindThrustVfx ||
                     existingPierce.windThrustLaunchShake <= 0.001f ||
                     !existingPierce.enableTakeoffRadialWindWave ||
                     !existingPierce.enableLandingRadialWindWave ||
                     !existingPierce.enableSpeedBlitzSmear ||
                     existingPierce.takeoffRadialWindWaveXzScale < 1.08f ||
                     existingPierce.windThrustTriggerNorm01 > 30.5f / 102f ||
                     existingPierce.takeoffRadialWindWaveNorm01 > 36.0f / 102f ||
                     existingPierce.anticipationSec < 0.50f ||
                     existingPierce.lungeDistance > 10.0f ||
                     existingPierce.hitWindows == null ||
                     existingPierce.hitWindows.Count == 0 ||
                     existingPierce.hitWindows[0].hitHand != NpcHitHand.BothHands);

                NpcAttackDefinition existingTurnaround = cfg.attacks != null ? cfg.attacks.Find(a => a != null && a.attackId == "TurnaroundBackSlash") : null;
                bool turnaroundNeedsUpgrade = existingTurnaround != null &&
                    (existingTurnaround.facingRequirement != NpcAttackFacingRequirement.RearOrFlank ||
                     existingTurnaround.turnTrackingWindows == null ||
                     existingTurnaround.turnTrackingWindows.Count == 0 ||
                     existingTurnaround.useTwoHandedGripIk ||
                     existingTurnaround.enableAttackMotionBlur ||
                     !existingTurnaround.enableAttackSpeedLines);

                if (hasAnimeInward || !hasDoubleSpin || !hasChargedPierce || !hasTurnaroundBackSlash || hasLegacyAttacks || spinNeedsOdachiUpgrade || pierceNeedsUpgrade || turnaroundNeedsUpgrade)
                {
                    cfg.PopulateDefaultSparringMoveset();
                    createdOrUpgraded = true;
                }
            }

            // Wire authored full-body Humanoid clips & sword slash preset whenever not manually overridden
            bool boundAny = TryBindAttackClip(cfg, "DoubleSpinSlash", Clip2HDoubleSpinSlashPath);
            boundAny |= TryBindAttackClip(cfg, "ChargedPierce", Clip2HChargedPiercePath);
            boundAny |= TryBindAttackClip(cfg, "TurnaroundBackSlash", Clip2HTurnaroundBackSlashPath);

            if (defaultEnemySlashPreset == null)
            {
                defaultEnemySlashPreset = AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>(SwordSlashEnemySteelPresetPath);
            }
            if (defaultEnemySlashPreset != null && cfg.attacks != null)
            {
                NpcAttackDefinition doubleSpin = cfg.attacks.Find(a => a != null && a.attackId == "DoubleSpinSlash");
                if (doubleSpin != null && doubleSpin.slashVfxPreset == null)
                {
                    doubleSpin.slashVfxPreset = defaultEnemySlashPreset;
                    boundAny = true;
                }
                NpcAttackDefinition turnaround = cfg.attacks.Find(a => a != null && a.attackId == "TurnaroundBackSlash");
                if (turnaround != null && turnaround.slashVfxPreset == null)
                {
                    turnaround.slashVfxPreset = defaultEnemySlashPreset;
                    boundAny = true;
                }
            }

            if (createdOrUpgraded || boundAny)
            {
                EditorUtility.SetDirty(cfg);
            }
            return cfg;
        }

        public static void EnsureSwordSlashTexturesImported(out Texture2D texMain, out Texture2D texEdge, out Texture2D texNoise)
        {
            ConfigureSlashTextureImporter(TexMainPath, TextureWrapMode.Clamp, keepAlphaFromInput: true);
            ConfigureSlashTextureImporter(TexEdgePath, TextureWrapMode.Clamp, keepAlphaFromInput: true);
            ConfigureSlashTextureImporter(TexNoisePath, TextureWrapMode.Repeat, keepAlphaFromInput: false);
            texMain = AssetDatabase.LoadAssetAtPath<Texture2D>(TexMainPath);
            texEdge = AssetDatabase.LoadAssetAtPath<Texture2D>(TexEdgePath);
            texNoise = AssetDatabase.LoadAssetAtPath<Texture2D>(TexNoisePath);
        }

        private static void ConfigureSlashTextureImporter(string assetPath, TextureWrapMode wrapMode, bool keepAlphaFromInput)
        {
            if (!File.Exists(assetPath)) return;
            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti == null) return;

            TextureImporterAlphaSource expectedAlpha = keepAlphaFromInput
                ? TextureImporterAlphaSource.FromInput
                : TextureImporterAlphaSource.None;

            bool dirty =
                ti.textureType != TextureImporterType.Default ||
                ti.sRGBTexture ||
                ti.alphaSource != expectedAlpha ||
                ti.alphaIsTransparency ||
                ti.mipmapEnabled ||
                ti.wrapMode != wrapMode ||
                ti.filterMode != FilterMode.Bilinear ||
                ti.textureCompression != TextureImporterCompression.Uncompressed;

            if (dirty)
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.alphaSource = expectedAlpha;
                ti.alphaIsTransparency = false;
                ti.mipmapEnabled = false;
                ti.wrapMode = wrapMode;
                ti.filterMode = FilterMode.Bilinear;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
        }

        public static void EnsureSwordSlashMaterialAssets(
            Texture2D texMain,
            Texture2D texEdge,
            Texture2D texNoise,
            out Material mainMat,
            out Material edgeMat,
            out Material windMat,
            out Material sparkMat,
            out Material impactMat)
        {
            EnsureFolder(StylizedMaterialsDir);

            mainMat = EnsureSingleSlashMaterial(SlashMainMaterialPath, SwordSlashVfx.ShaderMainName, 3010);
            if (mainMat != null)
            {
                if (texMain != null) mainMat.SetTexture("_MainTex", texMain);
                if (texNoise != null) mainMat.SetTexture("_NoiseTex", texNoise);
                mainMat.SetColor("_Color", Color.white);
                mainMat.SetFloat("_Offset", 0f);
                mainMat.SetFloat("_Erosion", 0.30f);
                EditorUtility.SetDirty(mainMat);
            }

            edgeMat = EnsureSingleSlashMaterial(SlashEdgeMaterialPath, SwordSlashVfx.ShaderEdgeName, 3020);
            if (edgeMat != null)
            {
                if (texEdge != null) edgeMat.SetTexture("_EdgeTex", texEdge);
                if (texNoise != null) edgeMat.SetTexture("_NoiseTex", texNoise);
                edgeMat.SetColor("_Color", Color.white);
                edgeMat.SetFloat("_HDRIntensity", 3.0f);
                edgeMat.SetFloat("_Offset", 0f);
                edgeMat.SetFloat("_Erosion", 0.30f);
                edgeMat.SetFloat("_EdgeFade", 1.0f);
                EditorUtility.SetDirty(edgeMat);
            }

            windMat = EnsureSingleSlashMaterial(SlashWindMaterialPath, SwordSlashVfx.ShaderWindName, 3000);
            if (windMat != null)
            {
                if (texNoise != null) windMat.SetTexture("_NoiseTex", texNoise);
                windMat.SetColor("_WindColor", new Color(0.85f, 0.82f, 0.78f, 1f));
                windMat.SetFloat("_OffsetWind", 0f);
                windMat.SetFloat("_ErosionWind", 0.05f);
                windMat.SetFloat("_WindAlpha", 0.35f);
                EditorUtility.SetDirty(windMat);
            }

            sparkMat = EnsureSingleSlashMaterial(SlashSparkMaterialPath, SwordSlashVfx.ShaderSparkName, 3030);
            if (sparkMat != null)
            {
                sparkMat.SetColor("_Color", Color.white);
                sparkMat.SetFloat("_SparkIntensity", 2.0f);
                EditorUtility.SetDirty(sparkMat);
            }

            impactMat = EnsureSingleSlashMaterial(SlashImpactMaterialPath, SwordSlashVfx.ShaderImpactName, 3040);
            if (impactMat != null)
            {
                impactMat.SetColor("_Color", Color.white);
                impactMat.SetFloat("_HDRIntensity", SwordSlashSettings.DefaultImpactHDRIntensity);
                impactMat.SetFloat("_ImpactAlpha", 1.0f);
                EditorUtility.SetDirty(impactMat);
            }
        }

        public static void EnsureHitSlashMaterialAssets(
            Texture2D texMain,
            Texture2D texEdge,
            Texture2D texNoise,
            out Material hitMainMat,
            out Material hitEdgeMat,
            out Material hitWindMat,
            out Material hitSparkMat,
            out Material hitImpactMat)
        {
            EnsureFolder(StylizedMaterialsDir);
            const float defaultHighlight = 0.85f;
            float alwaysZTest = (float)CompareFunction.Always;

            hitWindMat = EnsureSingleSlashMaterial(HitSlashWindMaterialPath, SwordSlashVfx.ShaderWindName, 3250);
            if (hitWindMat != null)
            {
                if (texNoise != null) hitWindMat.SetTexture("_NoiseTex", texNoise);
                hitWindMat.SetColor("_WindColor", new Color(0.85f, 0.82f, 0.78f, 1f));
                hitWindMat.SetFloat("_OffsetWind", 0f);
                hitWindMat.SetFloat("_ErosionWind", 0.05f);
                hitWindMat.SetFloat("_WindAlpha", 0.30f);
                if (hitWindMat.HasProperty("_ZTest")) hitWindMat.SetFloat("_ZTest", alwaysZTest);
                if (hitWindMat.HasProperty("_OverlayContrast")) hitWindMat.SetFloat("_OverlayContrast", defaultHighlight * 0.35f);
                EditorUtility.SetDirty(hitWindMat);
            }

            hitMainMat = EnsureSingleSlashMaterial(HitSlashMainMaterialPath, SwordSlashVfx.ShaderMainName, 3254);
            if (hitMainMat != null)
            {
                if (texMain != null) hitMainMat.SetTexture("_MainTex", texMain);
                if (texNoise != null) hitMainMat.SetTexture("_NoiseTex", texNoise);
                hitMainMat.SetColor("_Color", Color.white);
                hitMainMat.SetFloat("_Offset", 0f);
                hitMainMat.SetFloat("_Erosion", 0.30f);
                if (hitMainMat.HasProperty("_ZTest")) hitMainMat.SetFloat("_ZTest", alwaysZTest);
                if (hitMainMat.HasProperty("_OverlayContrast")) hitMainMat.SetFloat("_OverlayContrast", defaultHighlight);
                if (hitMainMat.HasProperty("_OverlayCoreBoost")) hitMainMat.SetFloat("_OverlayCoreBoost", Mathf.Lerp(1.0f, 1.32f, defaultHighlight));
                EditorUtility.SetDirty(hitMainMat);
            }

            hitEdgeMat = EnsureSingleSlashMaterial(HitSlashEdgeMaterialPath, SwordSlashVfx.ShaderEdgeName, 3258);
            if (hitEdgeMat != null)
            {
                if (texEdge != null) hitEdgeMat.SetTexture("_EdgeTex", texEdge);
                if (texNoise != null) hitEdgeMat.SetTexture("_NoiseTex", texNoise);
                hitEdgeMat.SetColor("_Color", Color.white);
                hitEdgeMat.SetFloat("_HDRIntensity", 3.4f);
                hitEdgeMat.SetFloat("_Offset", 0f);
                hitEdgeMat.SetFloat("_Erosion", 0.30f);
                hitEdgeMat.SetFloat("_EdgeFade", 1.0f);
                if (hitEdgeMat.HasProperty("_ZTest")) hitEdgeMat.SetFloat("_ZTest", alwaysZTest);
                if (hitEdgeMat.HasProperty("_OverlayContrast")) hitEdgeMat.SetFloat("_OverlayContrast", defaultHighlight * 0.90f);
                EditorUtility.SetDirty(hitEdgeMat);
            }

            hitSparkMat = EnsureSingleSlashMaterial(HitSlashSparkMaterialPath, SwordSlashVfx.ShaderSparkName, 3262);
            if (hitSparkMat != null)
            {
                hitSparkMat.SetColor("_Color", Color.white);
                hitSparkMat.SetFloat("_SparkIntensity", 2.2f);
                if (hitSparkMat.HasProperty("_ZTest")) hitSparkMat.SetFloat("_ZTest", alwaysZTest);
                if (hitSparkMat.HasProperty("_OverlayContrast")) hitSparkMat.SetFloat("_OverlayContrast", defaultHighlight * 0.78f);
                EditorUtility.SetDirty(hitSparkMat);
            }

            hitImpactMat = EnsureSingleSlashMaterial(HitSlashImpactMaterialPath, SwordSlashVfx.ShaderImpactName, 3265);
            if (hitImpactMat != null)
            {
                hitImpactMat.SetColor("_Color", Color.white);
                hitImpactMat.SetFloat("_HDRIntensity", 2.2f);
                hitImpactMat.SetFloat("_ImpactAlpha", 1.0f);
                if (hitImpactMat.HasProperty("_ZTest")) hitImpactMat.SetFloat("_ZTest", alwaysZTest);
                if (hitImpactMat.HasProperty("_OverlayContrast")) hitImpactMat.SetFloat("_OverlayContrast", defaultHighlight);
                if (hitImpactMat.HasProperty("_CenteredProfile")) hitImpactMat.SetFloat("_CenteredProfile", 1.0f);
                EditorUtility.SetDirty(hitImpactMat);
            }
        }

        private static Material EnsureSingleSlashMaterial(string assetPath, string shaderName, int renderQueue)
        {
            Shader sh = Shader.Find(shaderName);
            if (sh == null) return null;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }
            mat.renderQueue = renderQueue;
            return mat;
        }

        public static SwordSlashVfxPreset EnsureSwordSlashPresetAsset(
            string assetPath,
            SwordSlashStyleKind style,
            Texture2D texMain = null,
            Texture2D texEdge = null,
            Texture2D texNoise = null)
        {
            EnsureFolder(VfxSettingsDir);
            SwordSlashVfxPreset preset = AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>(assetPath);
            bool dirty = false;
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<SwordSlashVfxPreset>();
                preset.ApplyBuiltInStyle(style);
                preset.variant = AssetDatabase.LoadAssetAtPath<SwordSlashVariant>(VfxSettingsDir + "/SlashVariant_GildedBrush.asset");
                preset.impactEnabled = false;
                AssetDatabase.CreateAsset(preset, assetPath);
                dirty = true;
            }
            else if (preset.texMain == null || preset.texEdge == null || preset.texNoise == null)
            {
                preset.ApplyBuiltInStyle(style);
                preset.impactEnabled = false;
                dirty = true;
            }
            else if (preset.impactEnabled)
            {
                // Keep Main Swing Slash strictly Steps 1-6 (no Step 7 impact line on swings/whiffs/dodges)
                preset.impactEnabled = false;
                dirty = true;
            }

            float targetLifetime = SwordSlashSettings.CreateForStyle(style).TotalLifetimeSec;
            if (preset.totalLifetimeSec > 0.32f)
            {
                preset.totalLifetimeSec = targetLifetime;
                dirty = true;
            }
            if (preset.tipTaperLength <= 0.001f && preset.tipBreakupStrength <= 0.001f && preset.tipSoftness <= 0.001f)
            {
                preset.tipTaperLength = SwordSlashSettings.DefaultTipTaperLength;
                preset.tipBreakupStrength = SwordSlashSettings.DefaultTipBreakupStrength;
                preset.tipSoftness = SwordSlashSettings.DefaultTipSoftness;
                dirty = true;
            }

            if (texMain != null && preset.texMain != texMain)
            {
                preset.texMain = texMain;
                dirty = true;
            }
            if (texEdge != null && preset.texEdge != texEdge)
            {
                preset.texEdge = texEdge;
                dirty = true;
            }
            if (texNoise != null && preset.texNoise != texNoise)
            {
                preset.texNoise = texNoise;
                dirty = true;
            }

            if (dirty) EditorUtility.SetDirty(preset);
            return preset;
        }

        public static SwordSlashVfxPreset EnsureHitSlashPresetAsset(
            string assetPath,
            bool isCrit,
            Texture2D texMain = null,
            Texture2D texEdge = null,
            Texture2D texNoise = null)
        {
            EnsureFolder(VfxSettingsDir);
            SwordSlashVfxPreset preset = AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>(assetPath);
            bool dirty = false;
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<SwordSlashVfxPreset>();
                AssetDatabase.CreateAsset(preset, assetPath);
                dirty = true;
            }

            SwordSlashSettings compact = HitConfirmedSlashVfx.CreateCompactHitImpactDefaults(isCrit);
            if (dirty || preset.windAlpha > 0.01f || preset.sparkCount > 0 || preset.impactAnchorOffset.sqrMagnitude > 0.01f || preset.impactStartAge > 0.01f || preset.impactScale < 2.25f || preset.totalLifetimeSec < 0.42f || preset.texMain == null)
            {
                preset.color = compact.Color;
                preset.hdrIntensity = compact.HdrIntensity;
                preset.windColor = compact.WindColor;
                preset.windAlpha = compact.WindAlpha;
                preset.totalLifetimeSec = compact.TotalLifetimeSec;
                preset.anchorFollowFraction = compact.AnchorFollowFraction;
                preset.sparkCount = compact.SparkCount;
                preset.sparkIntensity = compact.SparkIntensity;
                preset.sparkSpeedMin = compact.SparkSpeedMin;
                preset.sparkSpeedMax = compact.SparkSpeedMax;
                preset.sparkLengthMin = compact.SparkLengthMin;
                preset.sparkLengthMax = compact.SparkLengthMax;
                preset.sparkWidthMin = compact.SparkWidthMin;
                preset.sparkWidthMax = compact.SparkWidthMax;
                preset.sparkLifeMinSec = compact.SparkLifeMinSec;
                preset.sparkLifeMaxSec = compact.SparkLifeMaxSec;
                preset.impactEnabled = compact.ImpactEnabled;
                preset.impactColor = compact.ImpactColor;
                preset.impactHDRIntensity = compact.ImpactHDRIntensity;
                preset.impactLength = compact.ImpactLength;
                preset.impactThickness = compact.ImpactThickness;
                preset.impactScale = compact.ImpactScale;
                preset.impactAnchorOffset = compact.ImpactAnchorOffset;
                preset.impactStartAge = compact.ImpactStartAge;
                preset.impactPeakAge = compact.ImpactPeakAge;
                preset.impactEndAge = compact.ImpactEndAge;
                dirty = true;
            }

            if (texMain != null && preset.texMain != texMain) { preset.texMain = texMain; dirty = true; }
            if (texEdge != null && preset.texEdge != texEdge) { preset.texEdge = texEdge; dirty = true; }
            if (texNoise != null && preset.texNoise != texNoise) { preset.texNoise = texNoise; dirty = true; }

            if (dirty) EditorUtility.SetDirty(preset);
            return preset;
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
            // Use Stylized/Character Lit so equipped swords match the character cel look, carry crisp
            // ink outlines, and natively support 5-pass curved Quadratic-Bezier blade smear in lockstep
            // with the swinging hand (ForwardLit, Outline, ShadowCaster, DepthOnly, DepthNormals).
            Shader shader = Shader.Find(CharacterShaderName) ?? Shader.Find(WorldToonShaderName) ?? Shader.Find("Universal Render Pipeline/Lit");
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
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 2f);
            if (mat.HasProperty("_CelThresholdLow")) mat.SetFloat("_CelThresholdLow", 0.30f);
            if (mat.HasProperty("_CelThresholdHigh")) mat.SetFloat("_CelThresholdHigh", 0.46f);
            if (mat.HasProperty("_DirectDiffuseFill")) mat.SetFloat("_DirectDiffuseFill", 0.22f);
            if (mat.HasProperty("_AmbientSHStrength")) mat.SetFloat("_AmbientSHStrength", 0f);
            if (mat.HasProperty("_CloudShadeStrength")) mat.SetFloat("_CloudShadeStrength", 0.45f);
            if (mat.HasProperty("_CharAmbientColor")) mat.SetColor("_CharAmbientColor", new Color(0.50f, 0.53f, 0.62f, 1f));
            if (mat.HasProperty("_ShadowBiasColor")) mat.SetColor("_ShadowBiasColor", new Color(0.28f, 0.33f, 0.46f, 1f));
            if (mat.HasProperty("_CharKeyColor")) mat.SetColor("_CharKeyColor", new Color(0.56f, 0.55f, 0.52f, 1f));
            if (mat.HasProperty("_CharKeyDir")) mat.SetVector("_CharKeyDir", new Vector4(-0.42f, 0.55f, 0.72f, 0f));
            if (mat.HasProperty("_SssColor")) mat.SetColor("_SssColor", new Color(0.34f, 0.38f, 0.46f, 1f));
            if (mat.HasProperty("_RimColor")) mat.SetColor("_RimColor", new Color(0.96f, 0.98f, 1.00f, 1f));
            if (mat.HasProperty("_RimStrength")) mat.SetFloat("_RimStrength", 0.28f);
            if (mat.HasProperty("_IsFace")) mat.SetFloat("_IsFace", 0f);
            if (mat.HasProperty("_IsHair")) mat.SetFloat("_IsHair", 0f);
            if (mat.HasProperty("_HairSheenStrength")) mat.SetFloat("_HairSheenStrength", 0f);
            if (mat.HasProperty("_OutlineEnabled")) mat.SetFloat("_OutlineEnabled", 1f);
            if (mat.HasProperty("_OutlineWidthPx")) mat.SetFloat("_OutlineWidthPx", 0.68f);
            if (mat.HasProperty("_OutlineDarken")) mat.SetFloat("_OutlineDarken", 0.95f);
            if (mat.HasProperty("_OutlineZBias")) mat.SetFloat("_OutlineZBias", 0f);
            if (mat.HasProperty("_UseOutlineVertexColorAlpha")) mat.SetFloat("_UseOutlineVertexColorAlpha", 0f);
            if (mat.HasProperty("_SmearStretch")) mat.SetFloat("_SmearStretch", 0f);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject EnsureOdachiGreatswordPrefab()
        {
            if (!File.Exists(OdachiGreatswordModelPath)) return null;
            EnsureFolder(WeaponsPrefabsDir);

            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(OdachiGreatswordModelPath);
            if (fbx == null) return null;

            Material mat = EnsureWeaponMaterial("OdachiGreatsword_Mat", "OdachiGreatsword_Albedo.png", new Color(0.66f, 0.70f, 0.76f, 1f));

            GameObject root = new("Weapon_OdachiGreatsword");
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

                // 1.96 m dedicated 2H Odachi Greatsword: BladeBase at +0.17 m, BladeTip at +1.52 m, SecondaryGrip at -0.220 m
                AddWeaponMarkers(root.transform, bladeBaseY: 0.17f, bladeTipY: 1.52f, secondaryGripY: -0.220f);
                return PrefabUtility.SaveAsPrefabAsset(root, OdachiGreatswordPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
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
            // Previous 1H Attack_AnimeInwardSlash is disabled from the active sparring controller;
            // CombatDummy fights with the dedicated 2H OdachiGreatsword DoubleSpinSlash, ChargedPierce, & TurnaroundBackSlash moveset.
            AddNamedAttackState(sm, "Attack_DoubleSpinSlash", LoadFirstClip(Clip2HDoubleSpinSlashPath), new Vector3(540f, 210f, 0f));
            AddNamedAttackState(sm, "Attack_ChargedPierce", LoadFirstClip(Clip2HChargedPiercePath), new Vector3(540f, 275f, 0f));
            AddNamedAttackState(sm, "Attack_TurnaroundBackSlash", LoadFirstClip(Clip2HTurnaroundBackSlashPath), new Vector3(540f, 340f, 0f));
            AddNamedAttackState(sm, "React_Deflected", LoadFirstClip(ClipDeflectedRecoilPath), new Vector3(540f, 405f, 0f));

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
            stanceSm.defaultState = st1H;

            AnimatorState st2H = stanceSm.AddState("Stance_2H", new Vector3(240f, 160f, 0f));
            st2H.motion = stance2H;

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
            SwordSlashVfxPreset defaultEnemySlashPreset,
            Material slashMainMat,
            Material slashEdgeMat,
            Material slashWindMat,
            Material slashSparkMat,
            Material slashImpactMat,
            SwordSlashVfxPreset hitDefaultPreset,
            SwordSlashVfxPreset hitCritGoldPreset,
            Material hitMainMat,
            Material hitEdgeMat,
            Material hitWindMat,
            Material hitSparkMat,
            Material hitImpactMat,
            Material surfaceMat,
            Material jointsMat,
            GameObject odachiGreatswordPrefab,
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

                GameObject defaultRight = odachiGreatswordPrefab != null
                    ? odachiGreatswordPrefab
                    : (runedCleaverPrefab != null ? runedCleaverPrefab : longswordPrefab);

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

                SwordSlashVfx slashVfx = root.AddComponent<SwordSlashVfx>();
                slashVfx.ConfigureTemplates(defaultEnemySlashPreset, slashMainMat, slashEdgeMat, slashWindMat, slashSparkMat, slashImpactMat);

                HitConfirmedSlashVfx hitSlashVfx = root.AddComponent<HitConfirmedSlashVfx>();
                hitSlashVfx.ConfigureTemplates(hitDefaultPreset, hitCritGoldPreset, hitMainMat, hitEdgeMat, hitWindMat, hitSparkMat, hitImpactMat);

                // Keep CombatDummy mesh & Odachi 100% razor-crisp (no mesh smear); use dual-polarity anime
                // speed lines for fast attacks + Wind Move 1 multi-layer Piercing Wind Thrust on ChargedPierce speed blitzes!
                CombatSpeedLinesVfx speedLinesVfx = root.AddComponent<CombatSpeedLinesVfx>();
                speedLinesVfx.Configure(weaponMount);

                if (!WindMove1SetupTool.IsSetupUpToDate())
                {
                    WindMove1SetupTool.SetupMove1Pierce(interactive: false, useLimeReferencePalette: false);
                }
                WindMove1Runner windThrustVfx = root.AddComponent<WindMove1Runner>();
                GameObject windMove1Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.Move1PrefabPath);
                GameObject windShockCollarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.ShockCollarPrefabPath);
                GameObject windGroundFracturePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.GroundFracturePrefabPath);
                windThrustVfx.Move1Prefab = windMove1Prefab;
                windThrustVfx.ShockCollarPrefab = windShockCollarPrefab;
                windThrustVfx.GroundFracturePrefab = windGroundFracturePrefab;
                if (windMove1Prefab == null || windShockCollarPrefab == null || windGroundFracturePrefab == null)
                {
                    Debug.LogWarning("[CombatDummySetupTool] One or more Wind Move 1 prefabs are missing; run Tools -> Ethereal Star -> VFX -> Setup Wind Move 1 (Piercing Thrust) and re-run dummy setup.");
                }

                // 2D-Strip-to-3D Anime Radial Wind Wave (v7 explosive f35.5 takeoff Mach cone + f49.5 landing brake collar)
                RadialWindWaveRunner radialWindWaveVfx = root.AddComponent<RadialWindWaveRunner>();
                GameObject radialWavePrefab = RadialWindWaveSetupTool.IsSetupUpToDate()
                    ? AssetDatabase.LoadAssetAtPath<GameObject>(RadialWindWaveSetupTool.PrefabPath)
                    : RadialWindWaveSetupTool.SetupRadialWindWave(interactive: false);
                if (radialWavePrefab == null)
                {
                    radialWavePrefab = RadialWindWaveSetupTool.SetupRadialWindWave(interactive: false);
                }
                radialWindWaveVfx.Configure(radialWavePrefab);

                // Localized speed-blitz directional blur & spiky velocity-extruded anime mesh smear (f35.5 -> f48.5)
                SpeedBlitzSmearDriver speedBlitzSmear = root.AddComponent<SpeedBlitzSmearDriver>();
                Material blitzSmearMat = RadialWindWaveSetupTool.EnsureSpeedBlitzSmearMaterial();
                speedBlitzSmear.Configure(blitzSmearMat);

                HumanoidNpcCombatExecutor combatExec = root.AddComponent<HumanoidNpcCombatExecutor>();
                combatExec.Configure(npcConfig, npcMotor, animDriver, weaponMount, slashVfx, hitSlashVfx, null, speedLinesVfx, null, windThrustVfx, radialWindWaveVfx, speedBlitzSmear);

                HumanoidNpcBrain npcBrain = root.AddComponent<HumanoidNpcBrain>();
                npcBrain.Configure(npcConfig, npcMotor, combatExec, animDriver, lockFocus.transform);
                npcBrain.SetWeaponHandlingProfile(NpcWeaponHandlingStyle.TwoHanded, allowMixed1HAnd2H: false);

                // 4. Thin DevGym sparring harness (N cycles loadouts, F10 toggles AI vs passive dummy, V/B triggers DoubleSpinSlash)
                CombatSparringDummyController gymHarness = root.AddComponent<CombatSparringDummyController>();
                gymHarness.ConfigureSetup(
                    weaponMount,
                    npcBrain,
                    odachiGreatswordPrefab,
                    runedCleaverPrefab,
                    longswordPrefab,
                    xiphosPrefab,
                    odachiGreatswordPrefab != null
                        ? SparringWeaponLoadout.OdachiGreatsword
                        : (runedCleaverPrefab != null ? SparringWeaponLoadout.RunedCleaver : SparringWeaponLoadout.Longsword));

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
            if (!File.Exists(MovementGymPath) ||
                Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                return;
            }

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

        private static WeaponDefinition EnsureOdachiGreatswordWeaponDefinition(GameObject odachiPrefab)
        {
            EnsureFolder(CombatSettingsDir);
            WeaponDefinition def = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(OdachiGreatswordDefPath);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<WeaponDefinition>();
                AssetDatabase.CreateAsset(def, OdachiGreatswordDefPath);
            }

            def.weaponId = "OdachiGreatsword";
            def.displayName = "Odachi Greatsword";
            def.equippedPrefab = odachiPrefab;
            def.preferredSlot = WeaponHandSlot.RightHand;
            def.bladeHitRadius = 0.115f;
            def.lightAttackImpulse = 1.15f;
            def.heavyAttackImpulse = 1.65f;
            def.parryPostureDamageMultiplier = 1.25f;
            def.pickupGroundHeight = 0.85f;
            def.pickupRestEuler = new Vector3(165f, 28f, 12f);
            EditorUtility.SetDirty(def);
            return def;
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
            def.bladeHitRadius = 0.095f;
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
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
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
            GameObject pickupInst = SpawnDevGymWorldPickupInScene
                ? PlaceOrUpdatePickupInstance(scene, actorsRoot)
                : DeactivateDevGymPickupIfPresent(scene);
            bool removedTestRange = RemoveLegacySlashTestRange(scene);
            bool playerWired = EnsurePlayerEquipmentAndParryInScene(scene);

            if ((inst != null || pickupInst != null || removedTestRange || playerWired) && saveScene)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }

        private static GameObject DeactivateDevGymPickupIfPresent(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                WorldWeaponPickup[] pickups = roots[i].GetComponentsInChildren<WorldWeaponPickup>(true);
                for (int k = 0; k < pickups.Length; k++)
                {
                    if (pickups[k] != null && pickups[k].gameObject.name == PickupSceneObjectName)
                    {
                        if (pickups[k].gameObject.activeSelf)
                        {
                            pickups[k].gameObject.SetActive(false);
                            EditorUtility.SetDirty(pickups[k].gameObject);
                            return pickups[k].gameObject;
                        }
                        return null;
                    }
                }
            }
            return null;
        }

        private static bool RemoveLegacySlashTestRange(Scene scene)
        {
            bool removedAny = false;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == LegacySlashTestRangeObjectName)
                {
                    Object.DestroyImmediate(roots[i]);
                    removedAny = true;
                    continue;
                }

                Transform found = roots[i].transform.Find(LegacySlashTestRangeObjectName);
                if (found != null)
                {
                    Object.DestroyImmediate(found.gameObject);
                    removedAny = true;
                }
            }
            return removedAny;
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

            GameObject vfxRig = PlayerArchitectureSetupTool.GetOrCreateCombatVfxRig(playerGo);

            HumanoidWeaponMount mount = playerGo.GetComponent<HumanoidWeaponMount>() ?? playerGo.AddComponent<HumanoidWeaponMount>();
            mount.ConfigureDefaults(null, null, playerAnim);
            mount.SetWeaponWorldScale(0.88f);
            mount.ResolveBonesAndSockets(forceRefresh: true);

            CharacterEquipmentController equipment = playerGo.GetComponent<CharacterEquipmentController>() ?? playerGo.AddComponent<CharacterEquipmentController>();
            WeaponDefinition runedCleaverDef = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(RunedCleaverDefPath);
            equipment.Configure(mount, runedCleaverDef);
            equipment.ConfigureDevGymToggleMode(
                runedCleaverDef,
                allowWorldPickupInput: false,
                allowDropInput: false,
                showPickupPrompt: false);

            CharacterCombatStanceController stance = playerGo.GetComponent<CharacterCombatStanceController>() ?? playerGo.AddComponent<CharacterCombatStanceController>();
            PlayerInputRouter router = playerGo.GetComponent<PlayerInputRouter>() ?? playerGo.AddComponent<PlayerInputRouter>();
            CharacterCombatCoordinator coordinator = playerGo.GetComponent<CharacterCombatCoordinator>() ?? playerGo.AddComponent<CharacterCombatCoordinator>();

            ParryDeflectionFeedbackVfx feedbackVfx = playerGo.GetComponentInChildren<ParryDeflectionFeedbackVfx>(true) ?? vfxRig.AddComponent<ParryDeflectionFeedbackVfx>();

            ParryConfig parryConfig = AssetDatabase.LoadAssetAtPath<ParryConfig>(DefaultParryConfigPath);
            CharacterParryController parryCtrl = playerGo.GetComponent<CharacterParryController>() ?? playerGo.AddComponent<CharacterParryController>();
            parryCtrl.Configure(parryConfig, equipment, feedbackVfx, router, stance);

            Material slashMainMat = AssetDatabase.LoadAssetAtPath<Material>(SlashMainMaterialPath);
            Material slashEdgeMat = AssetDatabase.LoadAssetAtPath<Material>(SlashEdgeMaterialPath);
            Material slashWindMat = AssetDatabase.LoadAssetAtPath<Material>(SlashWindMaterialPath);
            Material slashSparkMat = AssetDatabase.LoadAssetAtPath<Material>(SlashSparkMaterialPath);
            Material slashImpactMat = AssetDatabase.LoadAssetAtPath<Material>(SlashImpactMaterialPath);
            SwordSlashVfxPreset playerAzurePreset = AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>(SwordSlashPlayerAzurePresetPath);
            SwordSlashVfxPreset heavyGoldPreset = AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>(SwordSlashHeavyGoldPresetPath);
            SwordSlashVfxPreset deflectCounterPreset = AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>(SwordSlashDeflectCounterPresetPath);

            SwordSlashVfx playerSlashVfx = playerGo.GetComponentInChildren<SwordSlashVfx>(true) ?? vfxRig.AddComponent<SwordSlashVfx>();
            playerSlashVfx.ConfigureTemplates(playerAzurePreset, slashMainMat, slashEdgeMat, slashWindMat, slashSparkMat, slashImpactMat);

            Material hitMainMat = AssetDatabase.LoadAssetAtPath<Material>(HitSlashMainMaterialPath);
            Material hitEdgeMat = AssetDatabase.LoadAssetAtPath<Material>(HitSlashEdgeMaterialPath);
            Material hitWindMat = AssetDatabase.LoadAssetAtPath<Material>(HitSlashWindMaterialPath);
            Material hitSparkMat = AssetDatabase.LoadAssetAtPath<Material>(HitSlashSparkMaterialPath);
            Material hitImpactMat = AssetDatabase.LoadAssetAtPath<Material>(HitSlashImpactMaterialPath);
            SwordSlashVfxPreset hitDefaultPreset = AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>(HitSlashDefaultPresetPath);
            SwordSlashVfxPreset hitCritPreset = AssetDatabase.LoadAssetAtPath<SwordSlashVfxPreset>(HitSlashCritGoldPresetPath);

            HitConfirmedSlashVfx playerHitSlashVfx = playerGo.GetComponentInChildren<HitConfirmedSlashVfx>(true) ?? vfxRig.AddComponent<HitConfirmedSlashVfx>();
            playerHitSlashVfx.ConfigureTemplates(hitDefaultPreset, hitCritPreset, hitMainMat, hitEdgeMat, hitWindMat, hitSparkMat, hitImpactMat);
            if (!playerHitSlashVfx.StraightImpactLineOnly ||
                playerHitSlashVfx.OrientationMode != SwordSlashOrientationMode.CameraOverlayDirectional ||
                playerHitSlashVfx.SurfaceNormalOffset > 0.001f ||
                playerHitSlashVfx.RandomAngleJitterDegrees > 0.01f)
            {
                playerHitSlashVfx.StraightImpactLineOnly = true;
                playerHitSlashVfx.OverlayOnTopOfCharacter = true;
                playerHitSlashVfx.AnchorToTargetObjectSpace = true;
                playerHitSlashVfx.HitPointBlend = 0f;
                playerHitSlashVfx.SurfaceNormalOffset = 0f;
                playerHitSlashVfx.VerticalOffset = 0f;
                playerHitSlashVfx.OrientationMode = SwordSlashOrientationMode.CameraOverlayDirectional;
                playerHitSlashVfx.RandomAngleJitterDegrees = 0f;
                playerHitSlashVfx.FixedWorldWidth = 1.65f;
                playerHitSlashVfx.MinWidth = 1.05f;
                playerHitSlashVfx.MaxWidth = 2.60f;
            }

            CharacterWeaponCombatController weaponCombat = playerGo.GetComponent<CharacterWeaponCombatController>() ?? playerGo.AddComponent<CharacterWeaponCombatController>();
            weaponCombat.Configure(equipment, parryCtrl, feedbackVfx, playerSlashVfx, playerAzurePreset, heavyGoldPreset, deflectCounterPreset, playerHitSlashVfx, stance);

            stance.Configure(equipment, parryCtrl, weaponCombat);
            router.Configure(stance, blockOverUI: true, useRmbParry: true, altParryKey: UnityEngine.InputSystem.Key.C, unarmedRmbDodge: false, useWeaponToggle: true, toggleKey: UnityEngine.InputSystem.Key.Tab);
            coordinator.Configure(stance, weaponCombat, parryCtrl, playerGo.GetComponentInChildren<MeleeImpactVfxDriver>(true));

            CharacterSwordPoseDriver swordPose = playerGo.GetComponent<CharacterSwordPoseDriver>() ?? playerGo.AddComponent<CharacterSwordPoseDriver>();
            swordPose.Configure(rig, equipment, parryCtrl, weaponCombat);

            EditorUtility.SetDirty(mount);
            EditorUtility.SetDirty(equipment);
            EditorUtility.SetDirty(stance);
            EditorUtility.SetDirty(router);
            EditorUtility.SetDirty(coordinator);
            EditorUtility.SetDirty(feedbackVfx);
            EditorUtility.SetDirty(playerSlashVfx);
            EditorUtility.SetDirty(playerHitSlashVfx);
            EditorUtility.SetDirty(parryCtrl);
            EditorUtility.SetDirty(weaponCombat);
            EditorUtility.SetDirty(swordPose);
            EditorUtility.SetDirty(vfxRig);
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
