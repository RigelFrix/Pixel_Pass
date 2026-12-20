using System.Collections.Generic;
using System.IO;
using PixelPass.Grass;
using PixelPass.World;
using EtherealStar.Lighting;
using EtherealStar.Vfx;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using EtherealStar.Diagnostics;

namespace EtherealStar.Character.Editor
{
    /// <summary>
    /// Native Unity Editor asset builder for:
    /// 1. Niko's stylized materials, modular clothing prefabs, Wardrobe Catalog, and Niko.prefab.
    /// 2. RigelFrix exact scene lighting (DefaultDaylightPreset.asset, RigelFrixLightingRig.prefab,
    ///    SampleSceneProfile split-toning/exposure, PC_RPAsset shadow calibration, SampleScene wiring).
    ///
    /// Runs automatically once when Niko.prefab or RigelFrixLightingRig.prefab does not exist yet
    /// after FBXs finish importing, and stays available under Tools -> RigelFrix anytime.
    /// </summary>
    [InitializeOnLoad]
    public static class RigelFrixSetupTool
    {
        private const string NikoRoot = "Assets/Characters/Niko";
        private const string ModelsDir = NikoRoot + "/Models";
        private const string TexturesDir = NikoRoot + "/Textures";
        private const string EyesDir = TexturesDir + "/Eyes";
        private const string MaterialsDir = NikoRoot + "/Materials";
        private const string PrefabsDir = NikoRoot + "/Prefabs";
        private const string WardrobePrefabsDir = PrefabsDir + "/Wardrobe";
        private const string CatalogPath = NikoRoot + "/CharacterWardrobeCatalog.asset";
        private const string NikoPrefabPath = PrefabsDir + "/Niko.prefab";

        private const string LightingSettingsDir = "Assets/Settings/Lighting";
        private const string LightingPresetPath = LightingSettingsDir + "/DefaultDaylightPreset.asset";
        private const string LightingPrefabsDir = "Assets/Prefabs/Lighting";
        private const string LightingRigPrefabPath = LightingPrefabsDir + "/RigelFrixLightingRig.prefab";

        private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
        private const string SampleProfilePath = "Assets/Settings/SampleSceneProfile.asset";
        private const string PcRpAssetPath = "Assets/Settings/PC_RPAsset.asset";
        private const string PlayerControllerPath = "Assets/Characters/Player Animation.controller";

        private const string CharacterShaderName = "Stylized/Character Lit";
        private const string EyesShaderName = "Stylized/Character Eyes";

        // User-verified Niko_Hair fit under Armature/.../Head in Unity (matches SampleScene alignment).
        private static readonly Vector3 VerifiedHairLocalPosition = new(-0.017f, -0.03f, 0.009f);
        private static readonly Vector3 VerifiedHairLocalEuler = new(-90f, 0f, 0f);
        private static readonly Vector3 VerifiedHairLocalScale = new(1.1f, 1.1f, 1.1f);

        private const string SessionVerifiedKey = "RigelFrixSetupTool.VerifiedV7";

        static RigelFrixSetupTool()
        {
            if (SessionState.GetBool(SessionVerifiedKey, false) &&
                File.Exists(NikoPrefabPath) && File.Exists(LightingRigPrefabPath))
            {
                return;
            }
            EditorApplication.delayCall += TryAutoBootstrapOnce;
        }

        private static void TryAutoBootstrapOnce()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            bool hasNikoPrefab = File.Exists(NikoPrefabPath);
            bool hasLightingPrefab = File.Exists(LightingRigPrefabPath);
            if (hasNikoPrefab && hasLightingPrefab)
            {
                EnsureWeatherAndVolumeUpgraded();
                EnsureNikoFaceMaterialsUpgraded();
                SessionState.SetBool(SessionVerifiedKey, true);
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelsDir + "/Niko_Body.fbx") == null)
            {
                return;
            }

            BuildAllInternal(saveActiveScene: true, silentIfAlreadyWired: true);
        }

        [MenuItem("Tools/Ethereal Star/Build Niko Prefabs & Apply Scene Lighting")]
        public static void BuildAllMenu()
        {
            BuildAllInternal(saveActiveScene: true, silentIfAlreadyWired: false);
        }

        [MenuItem("Tools/Ethereal Star/Build Niko Prefabs Only")]
        public static void BuildNikoPrefabsMenu()
        {
            BuildNikoPrefabs();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[RigelFrixSetupTool] Built Niko materials, wardrobe prefabs, catalog, and Niko.prefab.");
        }

        [MenuItem("Tools/Ethereal Star/Apply Exact RigelFrix Lighting to Active Scene")]
        public static void ApplyLightingMenu()
        {
            ApplyPostAndShadowSettings();
            StylizedLightingPreset preset = EnsureDefaultLightingPreset();
            GameObject lightingPrefab = EnsureLightingRigPrefab(preset);
            WireLightingIntoActiveScene(lightingPrefab, preset);
            AssetDatabase.SaveAssets();
            Debug.Log("[RigelFrixSetupTool] Applied exact RigelFrix lighting rig and presets to active scene.");
        }

        private static void BuildAllInternal(bool saveActiveScene, bool silentIfAlreadyWired)
        {
            ApplyPostAndShadowSettings();
            StylizedLightingPreset preset = EnsureDefaultLightingPreset();
            GameObject lightingPrefab = EnsureLightingRigPrefab(preset);
            GameObject nikoPrefab = BuildNikoPrefabs();

            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid() && activeScene.path == SampleScenePath)
            {
                WireLightingIntoActiveScene(lightingPrefab, preset);
                WireNikoIntoSampleScene(nikoPrefab);
                if (saveActiveScene)
                {
                    EditorSceneManager.MarkSceneDirty(activeScene);
                    EditorSceneManager.SaveScene(activeScene);
                }
            }
            else if (!silentIfAlreadyWired)
            {
                WireLightingIntoActiveScene(lightingPrefab, preset);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            DevLog.Action("RigelFrixSetup", "BuildAll", "Niko prefab + RigelFrix lighting ready");
            Debug.Log("[RigelFrixSetupTool] Completed Niko prefab build and RigelFrix exact lighting setup.");
        }

        // ------------------------------------------------------------------
        // 1. Lighting Preset, Prefab, Post-Processing & Shadow Settings
        // ------------------------------------------------------------------

        private static StylizedLightingPreset EnsureDefaultLightingPreset()
        {
            EnsureFolder(LightingSettingsDir);
            StylizedLightingPreset preset = AssetDatabase.LoadAssetAtPath<StylizedLightingPreset>(LightingPresetPath);
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<StylizedLightingPreset>();
                AssetDatabase.CreateAsset(preset, LightingPresetPath);
            }

            preset.defaultHour = 9.5f;
            preset.defaultWeather = StylizedWeatherKind.Fair;
            preset.autoAdvanceDay = false;
            preset.autoAdvanceWeather = false;
            preset.dayDurationSeconds = 600f;
            preset.sunriseHour = 5.5f;
            preset.sunsetHour = 19.5f;
            preset.sunBaseIntensity = 0.96f;
            preset.fillBaseIntensity = 0.09f;
            preset.rimBaseIntensity = 0.075f;
            preset.ambientBaseIntensity = 0.62f;
            preset.sunShadowStrength = 0.98f;
            preset.basePostExposure = 0.06f;
            EditorUtility.SetDirty(preset);
            return preset;
        }

        private static GameObject EnsureLightingRigPrefab(StylizedLightingPreset preset)
        {
            EnsureFolder(LightingPrefabsDir);

            GameObject root = new GameObject("RigelFrixLightingRig");
            try
            {
                Light sun = CreateChildLight(root.transform, "Sun Light", true);
                Light fill = CreateChildLight(root.transform, "Cool Fill Light", false);
                Light rim = CreateChildLight(root.transform, "Warm Rim Light", false);

                StylizedSceneLighting controller = root.AddComponent<StylizedSceneLighting>();
                controller.ConfigureLights(sun, fill, rim);
                controller.Preset = preset;

                AttachWeatherComponents(root);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, LightingRigPrefabPath);
                return saved;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static bool AttachWeatherComponents(GameObject root)
        {
            bool changed = false;
            if (root.GetComponent<StylizedWindRibbons>() == null)
            {
                root.AddComponent<StylizedWindRibbons>();
                changed = true;
            }
            if (root.GetComponent<StylizedRainSystem>() == null)
            {
                root.AddComponent<StylizedRainSystem>();
                changed = true;
            }
            if (root.GetComponent<StylizedSunRays>() == null)
            {
                root.AddComponent<StylizedSunRays>();
                changed = true;
            }
            if (root.GetComponent<StylizedWeatherTesterHud>() == null)
            {
                root.AddComponent<StylizedWeatherTesterHud>();
                changed = true;
            }
            return changed;
        }

        private static void EnsureNikoFaceMaterialsUpgraded()
        {
            GameObject bodyFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsDir + "/Niko_Body.fbx");
            if (bodyFbx == null || !File.Exists(NikoPrefabPath))
            {
                return;
            }

            GameObject nikoPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NikoPrefabPath);
            if (nikoPrefab == null)
            {
                return;
            }

            bool fbxHasSeparateHead = FindDeepChild(bodyFbx.transform, "Niko_Head") != null;
            bool prefabHasSeparateHead = FindDeepChild(nikoPrefab.transform, "Niko_Head") != null;
            bool fbxHasEyeDecals = FindDeepChild(bodyFbx.transform, "Niko_Eye_L") != null;
            bool prefabHasEyeDecals = FindDeepChild(nikoPrefab.transform, "Niko_Eye_L") != null;

            bool needsRebuild = (fbxHasSeparateHead != prefabHasSeparateHead) ||
                                (fbxHasEyeDecals != prefabHasEyeDecals);

            if (!needsRebuild)
            {
                Material faceMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/Niko_Face.mat");
                if (faceMat == null || faceMat.GetTexture("_BaseMap") == null)
                {
                    needsRebuild = true;
                }
                else if (fbxHasSeparateHead)
                {
                    Transform headT = FindDeepChild(nikoPrefab.transform, "Niko_Head");
                    SkinnedMeshRenderer headSmr = headT != null ? headT.GetComponent<SkinnedMeshRenderer>() : null;
                    if (headSmr == null || headSmr.sharedMaterials == null || headSmr.sharedMaterials.Length < 3)
                    {
                        needsRebuild = true;
                    }
                }
                else
                {
                    Transform bodyT = FindDeepChild(nikoPrefab.transform, "Niko_Body");
                    SkinnedMeshRenderer bodySmr = bodyT != null ? bodyT.GetComponent<SkinnedMeshRenderer>() : null;
                    if (bodySmr == null || bodySmr.sharedMesh == null ||
                        (bodySmr.sharedMesh.subMeshCount >= 2 && (bodySmr.sharedMaterials == null || bodySmr.sharedMaterials.Length < 2)))
                    {
                        needsRebuild = true;
                    }
                }
            }

            if (needsRebuild)
            {
                BuildNikoPrefabs();
                AssetDatabase.SaveAssets();
            }
        }

        private static void EnsureWeatherAndVolumeUpgraded()
        {
            bool anyAssetChanged = false;

            // 1. Upgrade RigelFrixLightingRig.prefab with all weather systems (Wind, Rain, Sun Rays, F6 HUD)
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LightingRigPrefabPath);
            if (prefab != null && (
                prefab.GetComponent<StylizedWindRibbons>() == null ||
                prefab.GetComponent<StylizedRainSystem>() == null ||
                prefab.GetComponent<StylizedSunRays>() == null ||
                prefab.GetComponent<StylizedWeatherTesterHud>() == null))
            {
                GameObject contents = PrefabUtility.LoadPrefabContents(LightingRigPrefabPath);
                try
                {
                    if (AttachWeatherComponents(contents))
                    {
                        PrefabUtility.SaveAsPrefabAsset(contents, LightingRigPrefabPath);
                        anyAssetChanged = true;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }

            // 2. Auto-heal SampleSceneProfile.asset if null components exist, Tonemapping != ACES, or SplitToning/ColorAdjustments missing
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(SampleProfilePath);
            if (profile != null && NeedsVolumeProfileUpgrade(profile))
            {
                ApplyPostAndShadowSettings();
                anyAssetChanged = true;
            }

            // 3. Auto-upgrade DefaultDaylightPreset.asset to exact RigelFrix Three.js 1/PI parity (0.96 sun / 0.62 hemi / 0.98 shadow / +0.06 EV)
            StylizedLightingPreset preset = AssetDatabase.LoadAssetAtPath<StylizedLightingPreset>(LightingPresetPath);
            if (preset != null && (Mathf.Abs(preset.sunBaseIntensity - 0.96f) > 0.02f || Mathf.Abs(preset.sunShadowStrength - 0.98f) > 0.02f))
            {
                EnsureDefaultLightingPreset();
                anyAssetChanged = true;
            }

            if (anyAssetChanged)
            {
                AssetDatabase.SaveAssets();
                Debug.Log("[RigelFrixSetupTool] Auto-upgraded RigelFrix lighting preset, ACES Volume profile, and full weather rig.");
            }
        }

        private static bool NeedsVolumeProfileUpgrade(VolumeProfile profile)
        {
            if (profile == null) return false;

            for (int i = 0; i < profile.components.Count; i++)
            {
                if (profile.components[i] == null) return true;
            }

            // Match world-post.js 48% scalar Narkowicz filmic roll-off without URP ACES green->olive hue shift
            if (!profile.TryGet(out Tonemapping tm) || !tm.active || tm.mode.value != TonemappingMode.Neutral)
            {
                return true;
            }

            if (!profile.TryGet(out ColorAdjustments ca) || !ca.active ||
                Mathf.Abs(ca.postExposure.value - 0.06f) > 0.02f ||
                Mathf.Abs(ca.saturation.value) > 1f)
            {
                return true;
            }

            if (!profile.TryGet(out SplitToning st) || !st.active)
            {
                return true;
            }

            return false;
        }

        private static T GetOrAddPersistedVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T comp) || comp == null)
            {
                comp = profile.Add<T>(true);
            }

            if (!AssetDatabase.Contains(comp) && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(comp)))
            {
                comp.hideFlags = HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(comp, profile);
            }

            comp.active = true;
            return comp;
        }

        private static Light CreateChildLight(Transform parent, string name, bool castShadows)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Light light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = castShadows ? LightShadows.Soft : LightShadows.None;
            light.useColorTemperature = false;
            UniversalAdditionalLightData urpData = go.AddComponent<UniversalAdditionalLightData>();
            urpData.usePipelineSettings = true;
            return light;
        }

        private static void ApplyPostAndShadowSettings()
        {
            // Match RigelFrix world-post.js color volume:
            // ACES filmic curve (replaces dark Neutral), +0.28 EV bright exposure, soft -4 contrast, +6 saturation,
            // cool shadow / warm highlight split toning, crisp high-threshold Bloom (1.24 / 0.26), subtle Vignette (0.11).
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(SampleProfilePath);
            if (profile != null)
            {
                // Strip any broken {fileID: 0} null slots left by previous Add<T>() calls without AddObjectToAsset
                for (int i = profile.components.Count - 1; i >= 0; i--)
                {
                    if (profile.components[i] == null)
                    {
                        profile.components.RemoveAt(i);
                    }
                }

                // Scalar Neutral tonemapping matches world-post.js's 48% Narkowicz filmic roll-off
                // without URP ACES's dark midtone crush or yellow-green -> olive hue shift.
                Tonemapping tonemapping = GetOrAddPersistedVolumeComponent<Tonemapping>(profile);
                tonemapping.mode.Override(TonemappingMode.Neutral);

                ColorAdjustments colorAdjustments = GetOrAddPersistedVolumeComponent<ColorAdjustments>(profile);
                colorAdjustments.postExposure.Override(0.06f);
                colorAdjustments.contrast.Override(0f);
                colorAdjustments.saturation.Override(0f);
                colorAdjustments.colorFilter.Override(Color.white);

                SplitToning splitToning = GetOrAddPersistedVolumeComponent<SplitToning>(profile);
                splitToning.shadows.Override(new Color(0.47f, 0.49f, 0.54f, 1f));
                splitToning.highlights.Override(new Color(0.515f, 0.50f, 0.48f, 1f));
                splitToning.balance.Override(0f);

                Bloom bloom = GetOrAddPersistedVolumeComponent<Bloom>(profile);
                bloom.threshold.Override(1.24f);
                bloom.intensity.Override(0.16f);
                bloom.scatter.Override(0.42f);
                bloom.highQualityFiltering.Override(true);

                Vignette vignette = GetOrAddPersistedVolumeComponent<Vignette>(profile);
                vignette.intensity.Override(0.11f);
                vignette.smoothness.Override(0.35f);

                EditorUtility.SetDirty(profile);
            }

            // Grounded crisp shadows matching world-post.js (4096 2-cascade ortho frustum: tight ~1.1cm near cascade on Niko/hair + 64m island far cascade)
            UniversalRenderPipelineAsset rpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PcRpAssetPath);
            if (rpAsset != null)
            {
                SerializedObject so = new SerializedObject(rpAsset);
                SerializedProperty resProp = so.FindProperty("m_MainLightShadowmapResolution");
                if (resProp != null) resProp.intValue = 4096;
                SerializedProperty distProp = so.FindProperty("m_ShadowDistance");
                if (distProp != null) distProp.floatValue = 64f;
                SerializedProperty cascadesProp = so.FindProperty("m_ShadowCascadeCount");
                if (cascadesProp != null) cascadesProp.intValue = 2;
                SerializedProperty split2Prop = so.FindProperty("m_Cascade2Split");
                if (split2Prop != null) split2Prop.floatValue = 0.25f;
                SerializedProperty depthBiasProp = so.FindProperty("m_ShadowDepthBias");
                if (depthBiasProp != null) depthBiasProp.floatValue = 0.006f;
                SerializedProperty normalBiasProp = so.FindProperty("m_ShadowNormalBias");
                if (normalBiasProp != null) normalBiasProp.floatValue = 0.015f;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rpAsset);
            }
        }

        private static void WireLightingIntoActiveScene(GameObject lightingPrefab, StylizedLightingPreset preset)
        {
            if (lightingPrefab == null)
            {
                return;
            }

            StylizedSceneLighting existingRig = Object.FindFirstObjectByType<StylizedSceneLighting>();
            GameObject rigInstance;
            if (existingRig != null)
            {
                rigInstance = existingRig.gameObject;
            }
            else
            {
                rigInstance = (GameObject)PrefabUtility.InstantiatePrefab(lightingPrefab);
                rigInstance.name = "RigelFrixLightingRig";
            }

            StylizedSceneLighting rig = rigInstance.GetComponent<StylizedSceneLighting>();

            // Coordinate with existing PixelPassWorldLighting (keep cloud shade active, release sun ownership)
            PixelPassWorldLighting cloudLighting = Object.FindFirstObjectByType<PixelPassWorldLighting>();
            if (cloudLighting != null)
            {
                SerializedObject cloudSo = new SerializedObject(cloudLighting);
                SerializedProperty ownSunProp = cloudSo.FindProperty("ownDirectionalLight");
                if (ownSunProp != null) ownSunProp.boolValue = false;
                SerializedProperty dirLightProp = cloudSo.FindProperty("directionalLight");
                if (dirLightProp != null && rig != null && rig.SunLight != null)
                {
                    dirLightProp.objectReferenceValue = rig.SunLight;
                }
                cloudSo.ApplyModifiedPropertiesWithoutUndo();

                // Disable legacy standalone Directional Light component on the cloud helper object so there is only 1 sun
                Light legacyLight = cloudLighting.GetComponent<Light>();
                if (legacyLight != null && (rig == null || legacyLight != rig.SunLight))
                {
                    legacyLight.enabled = false;
                }
            }

            // Disable legacy PixelPass demo spotlights if present (archived, not deleted)
            DisableSceneObjectByName("Warm Spotlight");
            DisableSceneObjectByName("Warm Spotlight (1)");

            if (rig != null)
            {
                rig.ConfigureLights(rig.SunLight, rig.FillLight, rig.RimLight, cloudLighting);
                rig.Preset = preset;
                rig.ApplyNow();
            }
        }

        private static void DisableSceneObjectByName(string objectName)
        {
            Scene active = SceneManager.GetActiveScene();
            if (!active.IsValid()) return;
            GameObject[] roots = active.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == objectName)
                {
                    roots[i].SetActive(false);
                }
            }
        }

        // ------------------------------------------------------------------
        // 2. Niko Materials, Wardrobe Prefabs, Catalog & Niko.prefab
        // ------------------------------------------------------------------

        private static GameObject BuildNikoPrefabs()
        {
            EnsureFolder(MaterialsDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder(WardrobePrefabsDir);
            EnsureNikoAssetsImportedWithSettings();

            Shader charShader = Shader.Find(CharacterShaderName);
            Shader eyeShader = Shader.Find(EyesShaderName);
            if (charShader == null || eyeShader == null)
            {
                Debug.LogError("[RigelFrixSetupTool] Missing Stylized/Character Lit or Stylized/Niko Eyes shader.");
                return null;
            }

            // Base Body, 3D Genshin Head (Face / Eyes / EyeOverlay) & Hair materials
            // Keep isFace: true so Niko_Body (neck/torso/limbs) shares exact shadow-floor lift & SSS with Niko_Face.
            Material bodyMat = CreateOrUpdateCharMaterial(
                MaterialsDir + "/Niko_Body.mat",
                charShader,
                LoadTex(TexturesDir + "/Body_low-poly-humanoid-v5-clean-texture.jpg"),
                Color.white,
                outlineWidth: 0.85f,
                useOutlineVertexAlpha: true,
                isFace: true,
                isHair: false,
                doubleSided: true);

            Texture2D faceTex = LoadTex(TexturesDir + "/Niko_Face_Albedo.png");
            Texture2D facePartsTex = LoadTex(TexturesDir + "/Niko_FaceParts_Albedo.png");

            // Dedicated Genshin Face material (matched skin tone, smile, cheek blush, ear tint, outline masked on inner face)
            Material faceMat = CreateOrUpdateCharMaterial(
                MaterialsDir + "/Niko_Face.mat",
                charShader,
                faceTex,
                faceTex != null ? Color.white : Hex("#f9c3aa"),
                outlineWidth: 0.85f,
                useOutlineVertexAlpha: true,
                isFace: true,
                isHair: false,
                doubleSided: false);

            Material eyesMat = null;
            Material eyeOverlayMat = null;
            if (facePartsTex != null)
            {
                eyesMat = CreateOrUpdateCharMaterial(
                    MaterialsDir + "/Niko_Eyes.mat",
                    charShader,
                    facePartsTex,
                    Color.white,
                    outlineWidth: 0f,
                    useOutlineVertexAlpha: false,
                    isFace: true,
                    isHair: false,
                    doubleSided: false);
                eyesMat.SetFloat("_ReceiveShadowsOff", 1f);
                eyesMat.EnableKeyword("_RECEIVE_SHADOWS_OFF");
                EditorUtility.SetDirty(eyesMat);

                eyeOverlayMat = CreateOrUpdateCharMaterial(
                    MaterialsDir + "/Niko_EyeOverlay.mat",
                    charShader,
                    facePartsTex,
                    Color.white,
                    outlineWidth: 0f,
                    useOutlineVertexAlpha: false,
                    isFace: true,
                    isHair: false,
                    doubleSided: true);
                eyeOverlayMat.SetFloat("_ReceiveShadowsOff", 1f);
                eyeOverlayMat.EnableKeyword("_RECEIVE_SHADOWS_OFF");
                eyeOverlayMat.SetFloat("_AlphaClip", 1f);
                eyeOverlayMat.SetFloat("_Cutoff", 0.25f);
                eyeOverlayMat.EnableKeyword("_ALPHATEST_ON");
                eyeOverlayMat.SetFloat("_Surface", 1f);
                eyeOverlayMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                eyeOverlayMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                eyeOverlayMat.SetFloat("_ZWrite", 0f);
                eyeOverlayMat.renderQueue = 3003;
                EditorUtility.SetDirty(eyeOverlayMat);
            }

            Material hairMat = CreateOrUpdateCharMaterial(
                MaterialsDir + "/Niko_Hair.mat",
                charShader,
                null,
                new Color(0.89f, 0.915f, 0.965f, 1f),
                outlineWidth: 1.12f,
                useOutlineVertexAlpha: false,
                isFace: false,
                isHair: true,
                doubleSided: true);
            if (hairMat != null)
            {
                hairMat.SetFloat("_OutlineDarken", 0.72f);
                hairMat.SetFloat("_HairSheenStrength", 0.28f);
                hairMat.SetFloat("_HairCreaseStrength", 0.58f);
                hairMat.SetFloat("_HairCreaseThreshold", 0.26f);
                hairMat.SetFloat("_HairBackfaceDarken", 0.42f);
                hairMat.SetFloat("_HairTipGradient", 0.22f);
                hairMat.SetColor("_HairInkColor", new Color(0.32f, 0.37f, 0.55f, 1f));
                EditorUtility.SetDirty(hairMat);
            }

            // Layered Genshin Eye & Brow materials
            Material eyeLMat = CreateOrUpdateEyeMaterial(MaterialsDir + "/Niko_Eye_L.mat", eyeShader, "L", isBrow: false, renderQueue: 3003);
            Material eyeRMat = CreateOrUpdateEyeMaterial(MaterialsDir + "/Niko_Eye_R.mat", eyeShader, "R", isBrow: false, renderQueue: 3003);
            Material browLMat = CreateOrUpdateEyeMaterial(MaterialsDir + "/Niko_Brow_L.mat", eyeShader, "L", isBrow: true, renderQueue: 3004);
            Material browRMat = CreateOrUpdateEyeMaterial(MaterialsDir + "/Niko_Brow_R.mat", eyeShader, "R", isBrow: true, renderQueue: 3004);

            // Clothing materials (exact RigelFrix world-wardrobe.js colors, textures, outlines & lantern emission)
            Material topTunicOuter = CreateOrUpdateCharMaterial(MaterialsDir + "/Top_TunicOuter.mat", charShader, LoadTex(TexturesDir + "/Top_Mat_TunicFabric_Tex.png"), Color.white, 0.85f);
            Material topTunicInner = CreateOrUpdateCharMaterial(MaterialsDir + "/Top_TunicBody.mat", charShader, LoadTex(TexturesDir + "/Top_Mat_TunicFabric_Tex.png"), Color.white, 0.80f);
            Material topNavyLining = CreateOrUpdateCharMaterial(MaterialsDir + "/Top_NavyLining.mat", charShader, null, FromLinear(0.17f, 0.21f, 0.32f), 0f);
            Material leatherMat = CreateOrUpdateCharMaterial(MaterialsDir + "/Wardrobe_Leather.mat", charShader, null, FromLinear(0.29f, 0.19f, 0.14f), 0.85f);
            Material leatherNoOutline = CreateOrUpdateCharMaterial(MaterialsDir + "/Wardrobe_LeatherStrap.mat", charShader, null, FromLinear(0.29f, 0.19f, 0.14f), 0f);

            Material bottomShorts = CreateOrUpdateCharMaterial(MaterialsDir + "/Bottom_Shorts.mat", charShader, LoadTex(TexturesDir + "/Bottom_Mat_ShortsFabric_Tex.png"), Color.white, 0.80f);
            Material bottomTabards = CreateOrUpdateCharMaterial(MaterialsDir + "/Bottom_Tabards.mat", charShader, LoadTex(TexturesDir + "/Bottom_Mat_TabardFabric_Tex.png"), Color.white, 0.85f);
            Material bottomBelt = CreateOrUpdateCharMaterial(MaterialsDir + "/Bottom_Belt.mat", charShader, LoadTex(TexturesDir + "/Bottom_Mat_BeltLeather_Tex.png"), Color.white, 0.85f);
            Material bottomSash = CreateOrUpdateCharMaterial(MaterialsDir + "/Bottom_Sash.mat", charShader, LoadTex(TexturesDir + "/Bottom_Mat_SashFabric_Tex.png"), Color.white, 0.85f);
            Material goldMetal = CreateOrUpdateCharMaterial(MaterialsDir + "/Wardrobe_GoldMetal.mat", charShader, null, FromLinear(0.87f, 0.67f, 0.27f), 0f);
            Material blueBead = CreateOrUpdateCharMaterial(MaterialsDir + "/Bottom_BlueBead.mat", charShader, null, FromLinear(0.38f, 0.49f, 0.69f), 0f);
            Material starGlow = CreateOrUpdateCharMaterial(
                MaterialsDir + "/Bottom_StarGlow.mat",
                charShader,
                null,
                FromLinear(1.0f, 0.89f, 0.52f),
                outlineWidth: 0f,
                emissionColor: new Color(1.5f, 1.1f, 0.32f, 1f));

            Material shoesSocks = CreateOrUpdateCharMaterial(MaterialsDir + "/Shoes_Socks.mat", charShader, LoadTex(TexturesDir + "/Shoes_Mat_BootSocks_Tex.png"), Color.white, 0.80f);
            Material shoesBoots = CreateOrUpdateCharMaterial(MaterialsDir + "/Shoes_Boots.mat", charShader, LoadTex(TexturesDir + "/Shoes_Mat_BootLeather_Tex.png"), Color.white, 0.85f);
            Material shoesSoles = CreateOrUpdateCharMaterial(MaterialsDir + "/Shoes_Soles.mat", charShader, LoadTex(TexturesDir + "/Shoes_Mat_BootSole_Tex.png"), Color.white, 0.85f);
            Material shoesCuffs = CreateOrUpdateCharMaterial(MaterialsDir + "/Shoes_Cuffs.mat", charShader, LoadTex(TexturesDir + "/Shoes_Mat_BootCuff_Tex.png"), Color.white, 0.85f);

            Material capeOuter = CreateOrUpdateCharMaterial(MaterialsDir + "/Cape_Outer.mat", charShader, LoadTex(TexturesDir + "/Cape_Mat_CapeOuter_Tex.png"), Color.white, 0.85f, doubleSided: true);
            Material capeLining = CreateOrUpdateCharMaterial(MaterialsDir + "/Cape_Lining.mat", charShader, null, FromLinear(0.30f, 0.25f, 0.43f), 0f, doubleSided: true);
            Material capeScarf = CreateOrUpdateCharMaterial(MaterialsDir + "/Cape_Scarf.mat", charShader, LoadTex(TexturesDir + "/Cape_Mat_CapeScarf_Tex.png"), Color.white, 0.85f);
            Material capeRibbon = CreateOrUpdateCharMaterial(MaterialsDir + "/Cape_Ribbon.mat", charShader, LoadTex(TexturesDir + "/Cape_Mat_CapeScarf_Tex.png"), Color.white, 0f);
            Material capeGold = CreateOrUpdateCharMaterial(MaterialsDir + "/Cape_Gold.mat", charShader, null, FromLinear(0.89f, 0.71f, 0.35f), 0f);

            // Build 4 modular wardrobe prefabs
            GameObject topPrefab = BuildClothingPrefab(
                ModelsDir + "/Top_Adventurer.fbx",
                WardrobePrefabsDir + "/Top_Adventurer.prefab",
                new Dictionary<string, Material>
                {
                    { "Top_TunicBody", topTunicInner },
                    { "Top_Collar", topTunicOuter },
                    { "Top_Sleeves", topTunicOuter },
                    { "Top_InnerNeck", topNavyLining },
                    { "Top_Strap", leatherNoOutline },
                });

            GameObject bottomPrefab = BuildClothingPrefab(
                ModelsDir + "/Bottom_Shorts.fbx",
                WardrobePrefabsDir + "/Bottom_Shorts.prefab",
                new Dictionary<string, Material>
                {
                    { "Bottom_Shorts", bottomShorts },
                    { "Bottom_Tabards", bottomTabards },
                    { "Bottom_Belt", bottomBelt },
                    { "Bottom_Buckle", goldMetal },
                    { "Bottom_Satchel", leatherMat },
                    { "Bottom_StarLanternFrame", leatherMat },
                    { "Bottom_StarLanternGlow", starGlow },
                    { "Bottom_Sash", bottomSash },
                    { "Bottom_SashBead", blueBead },
                    { "Bottom_SashWeight", goldMetal },
                });

            GameObject shoesPrefab = BuildClothingPrefab(
                ModelsDir + "/Shoes_Boots.fbx",
                WardrobePrefabsDir + "/Shoes_Boots.prefab",
                new Dictionary<string, Material>
                {
                    { "Shoes_Socks", shoesSocks },
                    { "Shoes_Boots", shoesBoots },
                    { "Shoes_Soles", shoesSoles },
                    { "Shoes_Cuffs", shoesCuffs },
                    { "Shoes_Ornaments", goldMetal },
                });

            GameObject capePrefab = BuildClothingPrefab(
                ModelsDir + "/Cape_Wanderer.fbx",
                WardrobePrefabsDir + "/Cape_Wanderer.prefab",
                new Dictionary<string, Material>
                {
                    { "Cape_CollarScarf", capeScarf },
                    { "Cape_ClaspRibbon", capeRibbon },
                    { "Cape_StarClasp", capeGold },
                    { "Cape_DrapeOuter", capeOuter },
                    { "Cape_DrapeLining", capeLining },
                    { "Cape_Tassels", capeGold },
                });

            // Build CharacterWardrobeCatalog.asset
            CharacterWardrobeCatalog catalog = AssetDatabase.LoadAssetAtPath<CharacterWardrobeCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CharacterWardrobeCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            catalog.defaultTopId = "adventurer-tunic";
            catalog.defaultBottomId = "explorer-shorts";
            catalog.defaultShoesId = "explorer-boots";
            catalog.defaultCapeId = "wanderer-cape";
            catalog.items = new List<WardrobeItem>
            {
                new() { id = "adventurer-tunic", label = "Adventurer Tunic", slot = WardrobeSlot.Top, prefab = topPrefab, primarySwatch = Hex("#f2e9d8"), accentSwatch = Hex("#d8a45c") },
                new() { id = "explorer-shorts", label = "Explorer Shorts", slot = WardrobeSlot.Bottom, prefab = bottomPrefab, primarySwatch = Hex("#463631"), accentSwatch = Hex("#efe5d3") },
                new() { id = "explorer-boots", label = "Explorer Boots", slot = WardrobeSlot.Shoes, prefab = shoesPrefab, primarySwatch = Hex("#4e372c"), accentSwatch = Hex("#efe5d3") },
                new() { id = "wanderer-cape", label = "Starlight Cape", slot = WardrobeSlot.Cape, prefab = capePrefab, primarySwatch = Hex("#48568a"), accentSwatch = Hex("#deb065") },
            };
            EditorUtility.SetDirty(catalog);

            // Build master Niko.prefab
            GameObject bodyFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsDir + "/Niko_Body.fbx");
            GameObject hairFbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelsDir + "/Niko_Hair.fbx");
            if (bodyFbx == null)
            {
                Debug.LogError("[RigelFrixSetupTool] Missing Niko_Body.fbx");
                return null;
            }

            GameObject nikoRoot = (GameObject)Object.Instantiate(bodyFbx);
            nikoRoot.name = "Niko";
            try
            {
                // Assign materials to Base Body, 3D Genshin Head, & legacy Eye/Brow decals (if present)
                SkinnedMeshRenderer bodySmr = null;
                SkinnedMeshRenderer headSmr = null;
                Renderer eyeLRenderer = null;
                Renderer eyeRRenderer = null;

                SkinnedMeshRenderer[] smrs = nikoRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < smrs.Length; i++)
                {
                    SkinnedMeshRenderer smr = smrs[i];
                    smr.updateWhenOffscreen = true;
                    switch (smr.name)
                    {
                        case "Niko_Body":
                            if (smr.sharedMesh != null && smr.sharedMesh.subMeshCount >= 2)
                            {
                                smr.sharedMaterials = new[] { bodyMat, faceMat };
                            }
                            else
                            {
                                smr.sharedMaterial = bodyMat;
                            }
                            smr.shadowCastingMode = ShadowCastingMode.On;
                            smr.receiveShadows = true;
                            bodySmr = smr;
                            break;
                        case "Niko_Head":
                            if (smr.sharedMesh != null && smr.sharedMesh.subMeshCount >= 3 && eyesMat != null && eyeOverlayMat != null)
                            {
                                smr.sharedMaterials = new[] { faceMat, eyesMat, eyeOverlayMat };
                            }
                            else
                            {
                                smr.sharedMaterial = faceMat;
                            }
                            smr.shadowCastingMode = ShadowCastingMode.On;
                            smr.receiveShadows = true;
                            headSmr = smr;
                            break;
                        case "Niko_Eye_L":
                            smr.sharedMaterial = eyeLMat;
                            smr.shadowCastingMode = ShadowCastingMode.Off;
                            smr.receiveShadows = true;
                            eyeLRenderer = smr;
                            break;
                        case "Niko_Eye_R":
                            smr.sharedMaterial = eyeRMat;
                            smr.shadowCastingMode = ShadowCastingMode.Off;
                            smr.receiveShadows = true;
                            eyeRRenderer = smr;
                            break;
                        case "Niko_Brow_L":
                            smr.sharedMaterial = browLMat;
                            smr.shadowCastingMode = ShadowCastingMode.Off;
                            smr.receiveShadows = true;
                            break;
                        case "Niko_Brow_R":
                            smr.sharedMaterial = browRMat;
                            smr.shadowCastingMode = ShadowCastingMode.Off;
                            smr.receiveShadows = true;
                            break;
                    }
                }

                // Mount Hair cleanly under Head bone using user-verified Unity fit transform
                Transform armatureRoot = nikoRoot.transform.Find("Armature") ?? nikoRoot.transform;
                Transform headBone = FindDeepChild(armatureRoot, "Head");
                Transform hairTransform = null;
                if (hairFbx != null && headBone != null)
                {
                    GameObject hairInstance = Object.Instantiate(hairFbx);
                    hairInstance.name = "Niko_Hair";
                    hairInstance.transform.SetParent(headBone, worldPositionStays: false);
                    hairInstance.transform.localPosition = VerifiedHairLocalPosition;
                    hairInstance.transform.localRotation = Quaternion.Euler(VerifiedHairLocalEuler);
                    hairInstance.transform.localScale = VerifiedHairLocalScale;

                    MeshRenderer[] hairRenderers = hairInstance.GetComponentsInChildren<MeshRenderer>(true);
                    for (int i = 0; i < hairRenderers.Length; i++)
                    {
                        hairRenderers[i].sharedMaterial = hairMat;
                        hairRenderers[i].shadowCastingMode = ShadowCastingMode.On;
                        hairRenderers[i].receiveShadows = true;
                    }
                    hairTransform = hairInstance.transform;
                }

                // Ensure Animator has Niko's Humanoid Avatar + existing Player Animation.controller
                Animator animator = nikoRoot.GetComponent<Animator>();
                if (animator == null) animator = nikoRoot.AddComponent<Animator>();
                Avatar nikoAvatar = LoadNikoAvatar();
                if (nikoAvatar != null) animator.avatar = nikoAvatar;
                RuntimeAnimatorController playerController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(PlayerControllerPath);
                if (playerController != null) animator.runtimeAnimatorController = playerController;
                animator.applyRootMotion = false;

                // Create clean Wardrobe mount container
                GameObject wardrobeRoot = new GameObject("Wardrobe");
                wardrobeRoot.transform.SetParent(nikoRoot.transform, false);

                // Attach modular Niko components
                CharacterCloakPhysics cloakPhysics = nikoRoot.AddComponent<CharacterCloakPhysics>();
                CharacterEyeController eyeController = nikoRoot.AddComponent<CharacterEyeController>();
                eyeController.SetHeadRenderer(headSmr != null ? headSmr : bodySmr);
                eyeController.SetEyeRenderers(eyeLRenderer, eyeRRenderer);
                CharacterRigController rigController = nikoRoot.AddComponent<CharacterRigController>();
                CharacterWardrobe wardrobe = nikoRoot.AddComponent<CharacterWardrobe>();

                wardrobe.Configure(catalog, armatureRoot, wardrobeRoot.transform, cloakPhysics, rigController);
                rigController.Configure(armatureRoot, bodySmr, hairTransform, wardrobe, cloakPhysics, eyeController);

                // Equip default outfit directly into Niko.prefab so developers see clothed Niko in Project & Scene
                wardrobe.EquipDefaultOutfit();

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(nikoRoot, NikoPrefabPath);
                return savedPrefab;
            }
            finally
            {
                Object.DestroyImmediate(nikoRoot);
            }
        }

        private static GameObject BuildClothingPrefab(
            string fbxPath,
            string prefabPath,
            Dictionary<string, Material> materialByMeshName)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null)
            {
                Debug.LogError($"[RigelFrixSetupTool] Missing clothing FBX at {fbxPath}");
                return null;
            }

            GameObject instance = Object.Instantiate(fbx);
            instance.name = Path.GetFileNameWithoutExtension(prefabPath);
            try
            {
                SkinnedMeshRenderer[] smrs = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < smrs.Length; i++)
                {
                    SkinnedMeshRenderer smr = smrs[i];
                    smr.updateWhenOffscreen = true;
                    if (materialByMeshName.TryGetValue(smr.name, out Material mat) && mat != null)
                    {
                        smr.sharedMaterial = mat;
                    }
                    bool isGlow = smr.name.Contains("Glow");
                    smr.shadowCastingMode = isGlow ? ShadowCastingMode.Off : ShadowCastingMode.On;
                    smr.receiveShadows = !isGlow;
                }

                return PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static void WireNikoIntoSampleScene(GameObject nikoPrefab)
        {
            if (nikoPrefab == null)
            {
                return;
            }

            GameObject player = GameObject.Find("Player");
            if (player == null)
            {
                return;
            }

            // Normalize Player to clean 1:1 world meters grounded on Grass Floor (Y = -3.8)
            Transform playerT = player.transform;
            float floorY = -3.8f;
            GameObject grassRoot = GameObject.Find("PixelPass Grass Field");
            if (grassRoot != null)
            {
                floorY = grassRoot.transform.position.y;
            }
            playerT.localScale = Vector3.one;
            playerT.position = new Vector3(playerT.position.x, floorY, playerT.position.z);

            CapsuleCollider capsule = player.GetComponent<CapsuleCollider>();
            if (capsule != null)
            {
                capsule.center = new Vector3(0f, 1.075f, 0f);
                capsule.height = 2.15f;
                capsule.radius = 0.38f;
            }

            // Disable legacy Y Bot Animator on Player root so Niko.prefab's Animator is the single owner
            Animator legacyAnimator = player.GetComponent<Animator>();
            if (legacyAnimator != null)
            {
                legacyAnimator.enabled = false;
            }

            Transform playerModel = playerT.Find("PlayerModel");
            if (playerModel == null)
            {
                GameObject pm = new GameObject("PlayerModel");
                playerModel = pm.transform;
                playerModel.SetParent(playerT, false);
                pm.AddComponent<PixelPassGrassDisplacement>();
            }
            playerModel.localPosition = Vector3.zero;
            playerModel.localRotation = Quaternion.identity;
            playerModel.localScale = Vector3.one;

            // Remove old Y Bot child under PlayerModel (keep Y Bot.fbx asset untouched on disk)
            for (int i = playerModel.childCount - 1; i >= 0; i--)
            {
                Transform child = playerModel.GetChild(i);
                if (child.name == "Y Bot" || child.name == "Niko")
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }

            GameObject nikoInstance = (GameObject)PrefabUtility.InstantiatePrefab(nikoPrefab, playerModel);
            nikoInstance.name = "Niko";
            nikoInstance.transform.localPosition = Vector3.zero;
            nikoInstance.transform.localRotation = Quaternion.identity;
            nikoInstance.transform.localScale = Vector3.one;
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        private static Material CreateOrUpdateCharMaterial(
            string assetPath,
            Shader shader,
            Texture2D baseMap,
            Color baseColor,
            float outlineWidth,
            bool useOutlineVertexAlpha = false,
            bool isFace = false,
            bool isHair = false,
            bool doubleSided = false,
            Color? emissionColor = null)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetTexture("_BaseMap", baseMap);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_IsFace", isFace ? 1f : 0f);
            mat.SetFloat("_IsHair", isHair ? 1f : 0f);
            mat.SetFloat("_RimStrength", isHair ? 0.28f : 0.18f);
            mat.SetFloat("_HairSheenStrength", isHair ? 0.22f : 0f);
            mat.SetFloat("_OutlineEnabled", outlineWidth > 0.01f ? 1f : 0f);
            mat.SetFloat("_OutlineWidthPx", outlineWidth);
            mat.SetFloat("_OutlineDarken", 1.0f);
            mat.SetFloat("_OutlineZBias", 0.0f);
            mat.SetFloat("_AmbientSHStrength", 0.0f);
            mat.SetColor("_CharAmbientColor", new Color(0.19f, 0.21f, 0.31f, 1f).gamma);
            mat.SetColor("_CharKeyColor", new Color(0.24f, 0.22f, 0.19f, 1f).gamma);
            mat.SetColor("_ShadowBiasColor", new Color(0.05f, 0.07f, 0.15f, 1f).gamma);
            mat.SetColor("_SssColor", new Color(0.18f, 0.08f, 0.03f, 1f).gamma);
            mat.SetColor("_FaceSssColor", new Color(0.30f, 0.13f, 0.05f, 1f).gamma);
            mat.SetColor("_RimColor", new Color(1.00f, 0.94f, 0.84f, 1f).gamma);
            mat.SetColor("_HairSheenColor", new Color(0.95f, 0.97f, 1.00f, 1f).gamma);
            mat.SetFloat("_UseOutlineVertexColorAlpha", useOutlineVertexAlpha ? 1f : 0f);
            mat.SetFloat("_Cull", doubleSided ? 0f : 2f);
            mat.SetFloat("_CloudShadeStrength", 0.80f);

            if (emissionColor.HasValue)
            {
                mat.SetFloat("_UseEmission", 1f);
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emissionColor.Value);
            }
            else
            {
                mat.SetFloat("_UseEmission", 0f);
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateEyeMaterial(
            string assetPath,
            Shader shader,
            string sideTag,
            bool isBrow,
            int renderQueue)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetTexture("_ScleraMap", LoadTex($"{EyesDir}/NikoEye_{sideTag}_Sclera.png"));
            mat.SetTexture("_IrisMap", LoadTex($"{EyesDir}/NikoEye_{sideTag}_Iris.png"));
            mat.SetTexture("_LashMap", LoadTex($"{EyesDir}/NikoEye_{sideTag}_Lash.png"));
            mat.SetTexture("_BrowMap", LoadTex($"{EyesDir}/NikoEye_{sideTag}_Brow.png"));
            mat.SetTexture("_ShutMap", LoadTex($"{EyesDir}/NikoEye_{sideTag}_Shut.png"));
            mat.SetColor("_BaseColor", Hex("#f4eeee"));
            mat.SetFloat("_IsBrow", isBrow ? 1f : 0f);
            mat.SetFloat("_IsLit", 1f);
            mat.SetFloat("_EyeShut", 0f);
            mat.SetVector("_EyeGaze", Vector4.zero);
            mat.SetFloat("_LodBias", -0.6f);
            mat.renderQueue = renderQueue;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void EnsureNikoAssetsImportedWithSettings()
        {
            // If FBXs/textures arrived in the same refresh before NikoAssetPostprocessor compiled,
            // force a clean reimport once so Generic Avatar & uncompressed eye clamp settings apply.
            ModelImporter bodyImporter = AssetImporter.GetAtPath(ModelsDir + "/Niko_Body.fbx") as ModelImporter;
            if (bodyImporter != null &&
                (bodyImporter.animationType != ModelImporterAnimationType.Generic ||
                 bodyImporter.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel))
            {
                string[] modelFiles =
                {
                    ModelsDir + "/Niko_Body.fbx",
                    ModelsDir + "/Niko_Hair.fbx",
                    ModelsDir + "/Top_Adventurer.fbx",
                    ModelsDir + "/Bottom_Shorts.fbx",
                    ModelsDir + "/Shoes_Boots.fbx",
                    ModelsDir + "/Cape_Wanderer.fbx",
                };
                for (int i = 0; i < modelFiles.Length; i++)
                {
                    if (File.Exists(modelFiles[i]))
                    {
                        AssetDatabase.ImportAsset(modelFiles[i], ImportAssetOptions.ForceUpdate);
                    }
                }
            }

            TextureImporter eyeImporter = AssetImporter.GetAtPath(EyesDir + "/NikoEye_L_Sclera.png") as TextureImporter;
            if (eyeImporter != null &&
                (eyeImporter.wrapMode != TextureWrapMode.Clamp ||
                 eyeImporter.textureCompression != TextureImporterCompression.Uncompressed))
            {
                string[] eyeGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { EyesDir });
                for (int i = 0; i < eyeGuids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(eyeGuids[i]);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }
            }
        }

        private static Avatar LoadNikoAvatar()
        {
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(ModelsDir + "/Niko_Body.fbx");
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Avatar avatar)
                {
                    return avatar;
                }
            }
            return null;
        }

        private static Texture2D LoadTex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        private static Color FromLinear(float r, float g, float b) => new Color(r, g, b, 1f).gamma;

        private static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out Color c) ? c : Color.white;

        private static Transform FindDeepChild(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform hit = FindDeepChild(root.GetChild(i), name);
                if (hit != null) return hit;
            }
            return null;
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath)) return;
            string[] parts = assetFolderPath.Split('/');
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
