using System.IO;
using EtherealStar.CameraRig;
using EtherealStar.Character;
using EtherealStar.Combat;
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
    /// outline tangents, and RigelFrix weapon FBXs (XiphosSword.fbx, Longsword.fbx) import with
    /// readable geometry and clean non-rigged settings.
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
                    p == CombatDummySetupTool.XiphosModelPath)
                {
                    CombatDummySetupTool.ScheduleAutoSetup();
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Native Unity Editor setup tool for the Mixamo X Bot Combat Sparring Dummy and RigelFrix swords
    /// (Longsword &amp; Xiphos) on the Movement Dev Gym:
    ///   - Configures CombatDummy_XBot.fbx as a valid 65-bone Unity Humanoid Avatar
    ///   - Builds native Stylized/Character Lit materials for X Bot (Surface + Joints)
    ///   - Builds native Stylized/World Toon Lit weapon materials &amp; prefabs with BladeBase/BladeTip sockets
    ///   - Builds CombatDummy_Sparring.controller (HumanM@Idle01 default stance)
    ///   - Builds CombatDummy_XBot.prefab with HumanoidWeaponMount, CombatSparringDummyController,
    ///     CameraTargetable, CharacterContactShadow, and CapsuleCollider
    ///   - Places CombatDummy_XBot_Sparring on an open sparring pad beside the MovementGym hub.
    /// </summary>
    [InitializeOnLoad]
    public static class CombatDummySetupTool
    {
        public const string DummyRootDir = "Assets/Characters/CombatDummy";
        public const string DummyModelsDir = DummyRootDir + "/Models";
        public const string DummyMaterialsDir = DummyRootDir + "/Materials";
        public const string DummyAnimationsDir = DummyRootDir + "/Animations";
        public const string DummyPrefabsDir = DummyRootDir + "/Prefabs";

        public const string DummyModelPath = DummyModelsDir + "/CombatDummy_XBot.fbx";
        public const string SurfaceMatPath = DummyMaterialsDir + "/CombatDummy_Surface.mat";
        public const string JointsMatPath = DummyMaterialsDir + "/CombatDummy_Joints.mat";
        public const string ControllerPath = DummyAnimationsDir + "/CombatDummy_Sparring.controller";
        public const string DummyPrefabPath = DummyPrefabsDir + "/CombatDummy_XBot.prefab";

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

        private const string StandardMaleIdleFbxPath = "Assets/Kevin Iglesias/Human Animations/Animations/Male/Idles/HumanM@Idle01.fbx";
        private const string MovementGymPath = "Assets/Scenes/MovementGym.unity";
        private const string CharacterShaderName = "Stylized/Character Lit";
        private const string WorldToonShaderName = "Stylized/World Toon Lit";
        private const string ContactShadowMatPath = "Assets/Island/Materials/Mat_Island_ContactShadow.mat";

        public const string SceneObjectName = "CombatDummy_XBot_Sparring";
        // Clean open sparring spot ~7.4m NE of Hub spawn (5, 0, 0), facing straight toward Niko
        public static readonly Vector3 DevGymDummyPosition = new(11.5f, 0f, 3.5f);
        public static readonly Vector3 DevGymPlayerWarpPosition = new(7.0f, 0f, 1.5f);
        // 1.809 m * 1.17 = 2.116 m (matches Niko's 2.12 m height cleanly for 1v1 humanoid combat)
        public const float DummyModelScale = 1.17f;

        private const string SessionVerifiedKey = "CombatDummySetupTool.VerifiedV2";

        private static bool pendingAutoSetup;
        private static bool isRunning;

        static CombatDummySetupTool()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            if (!SessionState.GetBool(SessionVerifiedKey, false) ||
                !File.Exists(DummyPrefabPath) ||
                !File.Exists(RunedCleaverPrefabPath) ||
                !File.Exists(LongswordPrefabPath) ||
                !File.Exists(XiphosPrefabPath))
            {
                ScheduleAutoSetup();
            }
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
                File.Exists(RunedCleaverPrefabPath) &&
                File.Exists(LongswordPrefabPath) &&
                File.Exists(XiphosPrefabPath) &&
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
                        Debug.LogError($"[CombatDummySetupTool] Missing X Bot FBX at {DummyModelPath}. Run Tools/export-combat-dummy-and-weapons.py first.");
                    }
                    return;
                }

                EnsureHumanoidAvatarConfigured();
                Avatar avatar = LoadAvatarFromModel(DummyModelPath);
                if (avatar == null || !avatar.isValid || !avatar.isHuman)
                {
                    Debug.LogWarning("[CombatDummySetupTool] X Bot Humanoid Avatar not ready yet; will retry on next focus.");
                    return;
                }

                // 1. Weapon prefabs (Regenerated RunedCleaverSword + Longsword + Xiphos)
                GameObject runedCleaverPrefab = EnsureRunedCleaverPrefab();
                GameObject longswordPrefab = EnsureLongswordPrefab();
                GameObject xiphosPrefab = EnsureXiphosPrefab();

                // 2. X Bot cel materials & Animator controller
                Material surfaceMat = EnsureDummyMaterial(SurfaceMatPath, new Color(0.84f, 0.86f, 0.90f, 1f), outlinePx: 0.95f);
                Material jointsMat = EnsureDummyMaterial(JointsMatPath, new Color(0.24f, 0.27f, 0.33f, 1f), outlinePx: 0.75f);
                AnimatorController controller = EnsureSparringAnimatorController();

                // 3. X Bot Sparring Dummy prefab (equips RunedCleaverSword by default)
                GameObject dummyPrefab = EnsureDummyPrefab(avatar, controller, surfaceMat, jointsMat, runedCleaverPrefab, longswordPrefab, xiphosPrefab);
                if (dummyPrefab != null)
                {
                    EnsureDummyInMovementGymAsset();
                    SessionState.SetBool(SessionVerifiedKey, true);
                    AssetDatabase.SaveAssets();
                    Debug.Log($"[CombatDummySetupTool] Built {DummyPrefabPath}, {RunedCleaverPrefabPath}, {LongswordPrefabPath}, {XiphosPrefabPath}, and placed {SceneObjectName} in {MovementGymPath}.");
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

        private static void EnsureHumanoidAvatarConfigured()
        {
            ModelImporter importer = AssetImporter.GetAtPath(DummyModelPath) as ModelImporter;
            if (importer == null) return;

            bool needsReimport = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                needsReimport = true;
            }
            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                needsReimport = true;
            }

            Avatar current = LoadAvatarFromModel(DummyModelPath);
            if (needsReimport || current == null || !current.isValid || !current.isHuman)
            {
                importer.SaveAndReimport();
            }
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

                AddBladeMarkers(root.transform, bladeBaseY: 0.16f, bladeTipY: 1.03f);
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

                AddBladeMarkers(root.transform, bladeBaseY: 0.13f, bladeTipY: 0.99f);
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

                AddBladeMarkers(root.transform, bladeBaseY: 0.11f, bladeTipY: 0.82f);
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

        private static void AddBladeMarkers(Transform weaponRoot, float bladeBaseY, float bladeTipY)
        {
            GameObject baseGo = new("BladeBase");
            baseGo.transform.SetParent(weaponRoot, false);
            baseGo.transform.localPosition = new Vector3(0f, bladeBaseY, 0f);

            GameObject tipGo = new("BladeTip");
            tipGo.transform.SetParent(weaponRoot, false);
            tipGo.transform.localPosition = new Vector3(0f, bladeTipY, 0f);
        }

        private static AnimatorController EnsureSparringAnimatorController()
        {
            EnsureFolder(DummyAnimationsDir);
            AnimationClip idleClip = LoadStandardMaleIdleClip();

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            }

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState idleState = null;
            for (int i = 0; i < sm.states.Length; i++)
            {
                if (sm.states[i].state.name == "Idle")
                {
                    idleState = sm.states[i].state;
                    break;
                }
            }

            if (idleState == null)
            {
                idleState = sm.AddState("Idle");
                sm.defaultState = idleState;
            }

            if (idleClip != null)
            {
                idleState.motion = idleClip;
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimationClip LoadStandardMaleIdleClip()
        {
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(StandardMaleIdleFbxPath);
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

                // Reusable humanoid weapon mount with pre-created anatomical RightHand/LeftHand sockets
                HumanoidWeaponMount weaponMount = root.AddComponent<HumanoidWeaponMount>();
                weaponMount.ConfigureDefaults(defaultRight, null, anim);
                weaponMount.ResolveBonesAndSockets(forceRefresh: true);
                if (defaultRight != null)
                {
                    weaponMount.Equip(WeaponHandSlot.RightHand, defaultRight);
                }

                // Sparring dummy combat receiver + weapon loadout switcher
                CombatSparringDummyController controllerComp = root.AddComponent<CombatSparringDummyController>();
                controllerComp.ConfigureSetup(
                    weaponMount,
                    anim,
                    model.transform,
                    runedCleaverPrefab,
                    longswordPrefab,
                    xiphosPrefab,
                    runedCleaverPrefab != null ? SparringWeaponLoadout.RunedCleaver : SparringWeaponLoadout.Longsword);

                // Lock-on targetable point at chest height (~1.35 m)
                GameObject lockFocus = new("LockOnFocus");
                lockFocus.transform.SetParent(root.transform, false);
                lockFocus.transform.localPosition = new Vector3(0f, 1.35f, 0f);
                CameraTargetable targetable = root.AddComponent<CameraTargetable>();
                SerializedObject targetSo = new(targetable);
                SerializedProperty focusProp = targetSo.FindProperty("focusPoint");
                if (focusProp != null) focusProp.objectReferenceValue = lockFocus.transform;
                targetSo.ApplyModifiedPropertiesWithoutUndo();

                // Grounding contact shadow matching Niko & BaseFemale
                CharacterContactShadow contactShadow = root.AddComponent<CharacterContactShadow>();
                Material shadowMat = AssetDatabase.LoadAssetAtPath<Material>(ContactShadowMatPath);
                if (shadowMat != null) contactShadow.Configure(shadowMat);

                // Solid humanoid hit/collision capsule matching Niko scale (~2.12 m)
                CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
                cc.radius = 0.36f;
                cc.height = 2.08f;
                cc.center = new Vector3(0f, 1.04f, 0f);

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
            if (inst != null && saveScene)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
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
