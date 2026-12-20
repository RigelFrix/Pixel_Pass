using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace EtherealStar.Character.Editor
{
    /// <summary>
    /// Ensures Miorine.fbx and Miorine_Palette.png import cleanly with Humanoid Avatar,
    /// smooth welded outline tangents, and mip-safe uncompressed gradient swatches.
    /// </summary>
    public sealed class MiorineAssetPostprocessor : AssetPostprocessor
    {
        private const string MiorineModelPath = MiorineSampleSetupTool.ModelPath;
        private const string MiorineTexturesDir = MiorineSampleSetupTool.TexturesDir + "/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(MiorineTexturesDir)) return;

            TextureImporter importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            // Gradient-swatch palette: Bilinear keeps smooth gradients while disabling mipmaps avoids cross-swatch bleed
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
        }

        private void OnPreprocessModel()
        {
            if (assetPath != MiorineModelPath) return;

            ModelImporter importer = (ModelImporter)assetImporter;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = true;
            importer.weldVertices = false;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        }

        private void OnPostprocessModel(GameObject root)
        {
            if (assetPath != MiorineModelPath || root == null) return;
            SmoothOutlineNormals.BakeHierarchy(root.transform);
        }

        private static void OnPostprocessAllAssets(
            string[] importedAssets,
            string[] deletedAssets,
            string[] movedAssets,
            string[] movedFromAssetPaths)
        {
            for (int i = 0; i < importedAssets.Length; i++)
            {
                if (importedAssets[i] == MiorineModelPath || importedAssets[i] == MiorineSampleSetupTool.PalettePath)
                {
                    MiorineSampleSetupTool.ScheduleAutoSetup();
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Native Unity Editor setup tool for the Miorine sample character on the Movement Dev Gym:
    /// - Maps Miorine's 66-bone Blender rig cleanly to a valid Unity Humanoid Avatar
    /// - Builds native Stylized/Character Lit materials (Body, Face, Hair) using Miorine_Palette.png
    /// - Builds a native AnimatorController (Miorine_Idle.controller) playing HumanF@Idle01
    /// - Builds Miorine_Sample.prefab and places it near the MovementGym spawn hub.
    /// </summary>
    [InitializeOnLoad]
    public static class MiorineSampleSetupTool
    {
        public const string RootDir = "Assets/Characters/Miorine";
        public const string ModelsDir = RootDir + "/Models";
        public const string TexturesDir = RootDir + "/Textures";
        public const string MaterialsDir = RootDir + "/Materials";
        public const string AnimationsDir = RootDir + "/Animations";
        public const string PrefabsDir = RootDir + "/Prefabs";

        public const string ModelPath = ModelsDir + "/Miorine.fbx";
        public const string PalettePath = TexturesDir + "/Miorine_Palette.png";
        public const string BodyMatPath = MaterialsDir + "/Miorine_Body.mat";
        public const string FaceMatPath = MaterialsDir + "/Miorine_Face.mat";
        public const string HairMatPath = MaterialsDir + "/Miorine_Hair.mat";
        public const string ControllerPath = AnimationsDir + "/Miorine_Idle.controller";
        public const string PrefabPath = PrefabsDir + "/Miorine_Sample.prefab";

        private const string StandardIdleFbxPath = "Assets/Kevin Iglesias/Human Animations/Animations/Female/Idles/HumanF@Idle01.fbx";
        private const string MovementGymPath = "Assets/Scenes/MovementGym.unity";
        private const string CharacterShaderName = "Stylized/Character Lit";
        private const string ContactShadowMatPath = "Assets/Island/Materials/Mat_Island_ContactShadow.mat";

        // Right beside Player (5, 0, 0) and across from TrainingDummy_Hub (2.74, 0, -2.26), facing camera/spawn (+45 deg)
        public static readonly Vector3 DevGymSamplePosition = new(7.4f, 0f, -2.0f);
        public const float DevGymSampleYawDeg = 35f;
        public const float SampleModelScale = 1.22f; // 1.69 m * 1.22 = ~2.06 m (matches Niko's 2.17 m hero scale in Dev Gym)

        private const string SessionVerifiedKey = "MiorineSampleSetupTool.VerifiedV1";

        private static readonly (string humanName, string boneName)[] MiorineBoneMap =
        {
            ("Hips", "Hips"),
            ("Spine", "Spine"),
            ("Chest", "Spine1"),
            ("UpperChest", "Spine2"),
            ("Neck", "Neck"),
            ("Head", "Head"),
            ("LeftEye", "eye.L"),
            ("RightEye", "eye.R"),
            ("LeftShoulder", "shoulder.L"),
            ("LeftUpperArm", "arm.L"),
            ("LeftLowerArm", "elbow.L"),
            ("LeftHand", "hand.L"),
            ("RightShoulder", "shoulder.R"),
            ("RightUpperArm", "arm.R"),
            ("RightLowerArm", "elbow.R"),
            ("RightHand", "hand.R"),
            ("LeftUpperLeg", "leg.L"),
            ("LeftLowerLeg", "knee.L"),
            ("LeftFoot", "foot.L"),
            ("LeftToes", "toes.L"),
            ("RightUpperLeg", "leg.R"),
            ("RightLowerLeg", "knee.R"),
            ("RightFoot", "foot.R"),
            ("RightToes", "toes.R"),
            ("Left Thumb Proximal", "thumbs.L"),
            ("Left Thumb Intermediate", "thumbs.L.001"),
            ("Left Thumb Distal", "thumbs.L.002"),
            ("Left Index Proximal", "index.L"),
            ("Left Index Intermediate", "index.L.001"),
            ("Left Index Distal", "index.L.002"),
            ("Left Middle Proximal", "middle.L"),
            ("Left Middle Intermediate", "middle.L.001"),
            ("Left Middle Distal", "middle.L.002"),
            ("Left Ring Proximal", "ring.L"),
            ("Left Ring Intermediate", "ring.L.001"),
            ("Left Ring Distal", "ring.L.002"),
            ("Left Little Proximal", "index.L.003"),
            ("Left Little Intermediate", "index.L.004"),
            ("Left Little Distal", "index.L.005"),
            ("Right Thumb Proximal", "thumbs.R"),
            ("Right Thumb Intermediate", "thumbs.R.001"),
            ("Right Thumb Distal", "thumbs.R.002"),
            ("Right Index Proximal", "index.R"),
            ("Right Index Intermediate", "index.R.001"),
            ("Right Index Distal", "index.R.002"),
            ("Right Middle Proximal", "middle.R"),
            ("Right Middle Intermediate", "middle.R.001"),
            ("Right Middle Distal", "middle.R.002"),
            ("Right Ring Proximal", "ring.R"),
            ("Right Ring Intermediate", "ring.R.001"),
            ("Right Ring Distal", "ring.R.002"),
            ("Right Little Proximal", "index.R.003"),
            ("Right Little Intermediate", "index.R.004"),
            ("Right Little Distal", "index.R.005"),
        };

        private static bool pendingAutoSetup;
        private static bool isRunning;

        static MiorineSampleSetupTool()
        {
            EditorSceneManager.sceneOpened += OnSceneOpened;
            if (!SessionState.GetBool(SessionVerifiedKey, false) || !File.Exists(PrefabPath))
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
            if (scene.path == MovementGymPath && File.Exists(ModelPath))
            {
                EnsureMiorineInScene(scene, saveScene: false);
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

            if (!File.Exists(ModelPath)) return;
            if (SessionState.GetBool(SessionVerifiedKey, false) && File.Exists(PrefabPath) && File.Exists(ControllerPath))
            {
                return;
            }

            BuildAndPlaceInMovementGym(interactive: false);
        }

        [MenuItem("Tools/Ethereal Star/Setup Miorine DevGym Sample")]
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
                if (!File.Exists(ModelPath))
                {
                    if (interactive)
                    {
                        Debug.LogError($"[MiorineSampleSetupTool] Missing FBX at {ModelPath}");
                    }
                    return;
                }

                EnsureHumanoidAvatarConfigured();

                Avatar avatar = LoadAvatarFromModel();
                if (avatar == null || !avatar.isValid || !avatar.isHuman)
                {
                    Debug.LogWarning("[MiorineSampleSetupTool] Miorine Humanoid Avatar not ready yet; will retry on next focus.");
                    return;
                }

                Texture2D palette = AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath);
                Material bodyMat = EnsureCharacterMaterial(BodyMatPath, palette, isFace: false, isHair: false, doubleSided: true, outlinePx: 0.85f);
                Material faceMat = EnsureCharacterMaterial(FaceMatPath, palette, isFace: true, isHair: false, doubleSided: false, outlinePx: 0.65f);
                Material hairMat = EnsureCharacterMaterial(HairMatPath, palette, isFace: false, isHair: true, doubleSided: true, outlinePx: 0.78f);

                AnimatorController controller = EnsureIdleAnimatorController();
                GameObject prefab = EnsureSamplePrefab(avatar, controller, bodyMat, faceMat, hairMat);

                if (prefab != null)
                {
                    EnsureMiorineInMovementGymAsset();
                    SessionState.SetBool(SessionVerifiedKey, true);
                    AssetDatabase.SaveAssets();
                    Debug.Log($"[MiorineSampleSetupTool] Built {PrefabPath}, {ControllerPath}, and placed Miorine_Sample in {MovementGymPath}.");
                }
            }
            finally
            {
                isRunning = false;
            }
        }

        /// <summary>
        /// Places or updates Miorine_Sample inside the currently active scene (called by MovementGymBuilder as well).
        /// </summary>
        public static GameObject WireIntoActiveScene(Transform parent = null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                return null;
            }

            Scene activeScene = SceneManager.GetActiveScene();
            return PlaceOrUpdateInstance(activeScene, prefab, parent);
        }

        private static void EnsureHumanoidAvatarConfigured()
        {
            ModelImporter importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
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

            // Ensure Unity has built the initial SkeletonBone[] array before we patch the HumanBone[] map
            if (needsReimport || importer.humanDescription.skeleton == null || importer.humanDescription.skeleton.Length == 0)
            {
                importer.SaveAndReimport();
                importer = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
                if (importer == null) return;
            }

            HumanDescription desc = importer.humanDescription;
            HashSet<string> skeletonNames = new HashSet<string>();
            if (desc.skeleton != null)
            {
                for (int i = 0; i < desc.skeleton.Length; i++)
                {
                    skeletonNames.Add(desc.skeleton[i].name);
                }
            }

            List<HumanBone> mapped = new List<HumanBone>(MiorineBoneMap.Length);
            for (int i = 0; i < MiorineBoneMap.Length; i++)
            {
                (string humanName, string boneName) = MiorineBoneMap[i];
                if (skeletonNames.Count > 0 && !skeletonNames.Contains(boneName)) continue;

                HumanBone hb = new HumanBone
                {
                    humanName = humanName,
                    boneName = boneName,
                    limit = new HumanLimit { useDefaultValues = true }
                };
                mapped.Add(hb);
            }

            bool mapMatches = desc.human != null && desc.human.Length == mapped.Count;
            if (mapMatches)
            {
                for (int i = 0; i < mapped.Count; i++)
                {
                    if (desc.human[i].humanName != mapped[i].humanName || desc.human[i].boneName != mapped[i].boneName)
                    {
                        mapMatches = false;
                        break;
                    }
                }
            }

            Avatar currentAvatar = LoadAvatarFromModel();
            if (!mapMatches || currentAvatar == null || !currentAvatar.isValid || !currentAvatar.isHuman)
            {
                desc.human = mapped.ToArray();
                desc.upperArmTwist = 0.5f;
                desc.lowerArmTwist = 0.5f;
                desc.upperLegTwist = 0.5f;
                desc.lowerLegTwist = 0.5f;
                desc.armStretch = 0.05f;
                desc.legStretch = 0.05f;
                desc.feetSpacing = 0f;
                desc.hasTranslationDoF = false;
                importer.humanDescription = desc;
                importer.SaveAndReimport();
            }
        }

        private static Avatar LoadAvatarFromModel()
        {
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(ModelPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Avatar av) return av;
            }
            return null;
        }

        private static Material EnsureCharacterMaterial(
            string matPath,
            Texture2D palette,
            bool isFace,
            bool isHair,
            bool doubleSided,
            float outlinePx)
        {
            EnsureFolder(MaterialsDir);
            Shader shader = Shader.Find(CharacterShaderName);
            if (shader == null)
            {
                Debug.LogError($"[MiorineSampleSetupTool] Shader '{CharacterShaderName}' not found.");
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

            mat.SetTexture("_BaseMap", palette);
            mat.SetTexture("_MainTex", palette);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetColor("_Color", Color.white);
            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            mat.SetFloat("_CelThresholdLow", 0.32f);
            mat.SetFloat("_CelThresholdHigh", 0.48f);
            mat.SetFloat("_DirectDiffuseFill", 0.18f);
            mat.SetFloat("_AmbientSHStrength", 0f);
            mat.SetFloat("_CloudShadeStrength", 0.80f);

            // Exact sRGB-stored RigelFrix linear Genshin cel constants (matching Niko materials)
            mat.SetColor("_CharAmbientColor", new Color(0.472f, 0.494f, 0.591f, 1f));
            mat.SetColor("_ShadowBiasColor", new Color(0.248f, 0.294f, 0.424f, 1f));
            mat.SetColor("_CharKeyColor", new Color(0.526f, 0.505f, 0.472f, 1f));
            mat.SetVector("_CharKeyDir", new Vector4(-0.42f, 0.55f, 0.72f, 0f));
            mat.SetColor("_SssColor", new Color(0.461f, 0.314f, 0.191f, 1f));
            mat.SetColor("_FaceSssColor", new Color(0.583f, 0.397f, 0.248f, 1f));
            mat.SetColor("_RimColor", new Color(1.0f, 0.973f, 0.926f, 1f));
            mat.SetColor("_HairSheenColor", new Color(0.977f, 0.986f, 1.0f, 1f));

            mat.SetFloat("_IsFace", isFace ? 1f : 0f);
            mat.SetFloat("_FaceLightBoost", 0.14f);
            mat.SetFloat("_IsHair", isHair ? 1f : 0f);
            mat.SetFloat("_RimStrength", isHair ? 0.28f : 0.18f);
            mat.SetFloat("_HairSheenStrength", 0.22f);

            mat.SetFloat("_OutlineEnabled", 1f);
            mat.SetFloat("_OutlineWidthPx", outlinePx);
            mat.SetFloat("_OutlineDarken", 1.0f);
            mat.SetFloat("_OutlineZBias", 0f);
            mat.SetFloat("_UseOutlineVertexColorAlpha", 0f);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static AnimatorController EnsureIdleAnimatorController()
        {
            EnsureFolder(AnimationsDir);

            AnimationClip idleClip = LoadStandardIdleClip();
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
            else
            {
                Debug.LogWarning($"[MiorineSampleSetupTool] Standard idle clip not found at {StandardIdleFbxPath}");
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimationClip LoadStandardIdleClip()
        {
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(StandardIdleFbxPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    return clip;
                }
            }
            return null;
        }

        private static GameObject EnsureSamplePrefab(
            Avatar avatar,
            AnimatorController controller,
            Material bodyMat,
            Material faceMat,
            Material hairMat)
        {
            EnsureFolder(PrefabsDir);

            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            if (fbxAsset == null) return null;

            GameObject root = new GameObject("Miorine_Sample");
            try
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
                model.name = "Miorine_Model";
                model.transform.SetParent(root.transform, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * SampleModelScale;

                SkinnedMeshRenderer[] smrs = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < smrs.Length; i++)
                {
                    SkinnedMeshRenderer smr = smrs[i];
                    string lower = smr.name.ToLowerInvariant();
                    Material mat = lower.Contains("face") ? faceMat
                                 : lower.Contains("hair") ? hairMat
                                 : bodyMat;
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

                // Drive standard Humanoid idle on the model's Animator (same Transform as Armature)
                Animator anim = model.GetComponent<Animator>();
                if (anim == null) anim = model.AddComponent<Animator>();
                anim.avatar = avatar;
                anim.runtimeAnimatorController = controller;
                anim.applyRootMotion = false;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                // Grounding contact shadow matching Niko & Dev Gym aesthetic
                CharacterContactShadow contactShadow = root.AddComponent<CharacterContactShadow>();
                Material shadowMat = AssetDatabase.LoadAssetAtPath<Material>(ContactShadowMatPath);
                if (shadowMat != null)
                {
                    contactShadow.Configure(shadowMat);
                }

                // Light capsule collider so player can walk around/inspect her cleanly in Dev Gym
                CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
                cc.radius = 0.32f;
                cc.height = 1.95f;
                cc.center = new Vector3(0f, 0.975f, 0f);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                return saved;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void EnsureMiorineInMovementGymAsset()
        {
            if (!File.Exists(MovementGymPath)) return;

            Scene active = SceneManager.GetActiveScene();
            if (active.path == MovementGymPath)
            {
                EnsureMiorineInScene(active, saveScene: !active.isDirty);
                return;
            }

            // Do not hijack unsaved edits in another open scene during background auto-setup
            if (active.isDirty)
            {
                return;
            }

            string prevScenePath = active.path;
            Scene gymScene = EditorSceneManager.OpenScene(MovementGymPath, OpenSceneMode.Single);
            try
            {
                EnsureMiorineInScene(gymScene, saveScene: true);
            }
            finally
            {
                if (!string.IsNullOrEmpty(prevScenePath) && prevScenePath != MovementGymPath && File.Exists(prevScenePath))
                {
                    EditorSceneManager.OpenScene(prevScenePath, OpenSceneMode.Single);
                }
            }
        }

        private static void EnsureMiorineInScene(Scene scene, bool saveScene)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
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
            GameObject existing = null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length && existing == null; i++)
            {
                if (roots[i].name == "Miorine_Sample")
                {
                    existing = roots[i];
                    break;
                }
                Transform found = roots[i].transform.Find("Miorine_Sample");
                if (found != null)
                {
                    existing = found.gameObject;
                    break;
                }
            }

            if (existing != null)
            {
                return existing;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            inst.name = "Miorine_Sample";
            if (parent != null)
            {
                inst.transform.SetParent(parent, false);
            }
            inst.transform.SetPositionAndRotation(DevGymSamplePosition, Quaternion.Euler(0f, DevGymSampleYawDeg, 0f));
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
