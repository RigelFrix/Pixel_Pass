using System.IO;
using EtherealStar.Character;
using EtherealStar.Locomotion;
using EtherealStar.Vfx;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using EtherealStar.CameraRig;

namespace EtherealStar.ScreenImpact.Editor
{
    [InitializeOnLoad]
    public static class ScreenImpactProjectSetup
    {
        private const string RootFolder = "Assets/Scripts/ScreenImpact";
        private const string ResourcesFolder = "Assets/Scripts/ScreenImpact/Resources";
        private const string ShaderPath = "Assets/Scripts/ScreenImpact/Shaders/ScreenImpactFilter.shader";
        private const string MaterialPath = "Assets/Scripts/ScreenImpact/Resources/ScreenImpact/ScreenImpactFilter.mat";
        private const string SilhouetteShaderPath = "Assets/Scripts/ScreenImpact/Shaders/ScreenImpactSilhouette.shader";
        private const string SilhouetteMaterialPath =
            "Assets/Scripts/ScreenImpact/Resources/ScreenImpact/ScreenImpactSilhouette.mat";
        private const string HitPresetPath = "Assets/Scripts/ScreenImpact/Presets/HitImpact_BWFlash.asset";
        private const string VefectsPresetPath = "Assets/Scripts/ScreenImpact/Presets/HitImpact_VefectsFrame.asset";
        private const string AnimePunchPresetPath = "Assets/Scripts/ScreenImpact/Presets/HitImpact_AnimePunch.asset";
        private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";
        private const string MobileRendererPath = "Assets/Settings/Mobile_Renderer.asset";

        static ScreenImpactProjectSetup()
        {
            EditorApplication.delayCall += EnsureWired;
        }

        private static void EnsureWired()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null)
                return;

            Material material = EnsureMaterial(shader);
            Material silhouette = EnsureSilhouetteMaterial();
            EnsureRendererFeature(PcRendererPath, material, silhouette);
            EnsureRendererFeature(MobileRendererPath, material, silhouette);

            if (AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(HitPresetPath) == null)
                EnsureHitPreset(forceDefaults: true);
            if (AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(AnimePunchPresetPath) == null)
                EnsureAnimePunchPreset(forceDefaults: true);
        }

        [MenuItem("Tools/Ethereal Star/Screen Impact/Apply Setup")]
        public static void ApplySetup()
        {
            EnsureFolders();

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null)
                throw new FileNotFoundException($"Could not find screen impact shader at {ShaderPath}.");

            Material material = EnsureMaterial(shader);
            Material silhouette = EnsureSilhouetteMaterial();
            EnsureRendererFeature(PcRendererPath, material, silhouette);
            EnsureRendererFeature(MobileRendererPath, material, silhouette);
            EnsureHitPreset(forceDefaults: true);
            EnsureAnimePunchPreset(forceDefaults: false);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Screen Impact: setup applied (renderer features + HitImpact_BWFlash + HitImpact_AnimePunch presets).");
        }

        [MenuItem("Tools/Ethereal Star/Screen Impact/Create Anime Punch Impact Preset")]
        public static ScreenImpactPreset CreateAnimePunchPresetMenu()
        {
            EnsureFolders();
            ScreenImpactPreset preset = EnsureAnimePunchPreset(forceDefaults: true);
            AssetDatabase.SaveAssets();
            Selection.activeObject = preset;
            EditorGUIUtility.PingObject(preset);
            Debug.Log("Screen Impact: HitImpact_AnimePunch preset created/reset with 5-beat reference palette.");
            return preset;
        }

        [MenuItem("Tools/Ethereal Star/Screen Impact/Wire Anime Punch Impact In Active Scene")]
        public static void WireAnimePunchInActiveScene()
        {
            EnsureFolders();
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader != null)
            {
                Material mat = EnsureMaterial(shader);
                Material sil = EnsureSilhouetteMaterial();
                EnsureRendererFeature(PcRendererPath, mat, sil);
                EnsureRendererFeature(MobileRendererPath, mat, sil);
            }

            ScreenImpactPreset preset = EnsureAnimePunchPreset(forceDefaults: false);
            CharacterLocomotionController loco = Object.FindAnyObjectByType<CharacterLocomotionController>();
            if (loco == null)
            {
                Debug.LogWarning("Screen Impact: no CharacterLocomotionController found in the active scene.");
                return;
            }

            GameObject vfxHost = loco.GetOrCreateCombatVfxRigTransform().gameObject;

            ScreenImpactDirector director = Object.FindAnyObjectByType<ScreenImpactDirector>();
            if (director == null)
            {
                director = Undo.AddComponent<ScreenImpactDirector>(vfxHost);
            }

            Camera mainCam = GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null
                ? GameCameraController.Active.DrivenCamera
                : Camera.main;
            if (mainCam != null)
            {
                SerializedObject dirSo = new SerializedObject(director);
                dirSo.FindProperty("impactCamera").objectReferenceValue = mainCam;
                dirSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(director);
            }

            MeleeImpactVfxDriver driver = loco.GetComponent<MeleeImpactVfxDriver>()
                ?? loco.GetComponentInChildren<MeleeImpactVfxDriver>(true);
            if (driver == null)
            {
                driver = Undo.AddComponent<MeleeImpactVfxDriver>(vfxHost);
            }

            CharacterRigController rig = loco.GetComponent<CharacterRigController>()
                ?? loco.GetComponentInChildren<CharacterRigController>(true);
            SerializedObject drvSo = new SerializedObject(driver);
            drvSo.FindProperty("animePunchPreset").objectReferenceValue = preset;
            drvSo.FindProperty("screenImpactDirector").objectReferenceValue = director;
            drvSo.FindProperty("locomotion").objectReferenceValue = loco;
            drvSo.FindProperty("rigController").objectReferenceValue = rig;
            drvSo.FindProperty("enablePunchImpactVfx").boolValue = true;
            drvSo.FindProperty("enableReleasePressureVfx").boolValue = true;
            drvSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(driver);

            SerializedObject locoSo = new SerializedObject(loco);
            SerializedProperty meleeProp = locoSo.FindProperty("meleeImpactVfx") ?? locoSo.FindProperty("punchImpactVfx");
            if (meleeProp != null) meleeProp.objectReferenceValue = driver;
            locoSo.FindProperty("testAttackKey").intValue = (int)Key.U;
            locoSo.FindProperty("testPunchKey").intValue = (int)Key.J;
            locoSo.FindProperty("testLmbAnimeImpactPunch").boolValue = true;
            locoSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(loco);

            EditorSceneManager.MarkSceneDirty(loco.gameObject.scene);
            AssetDatabase.SaveAssets();
            Selection.activeObject = driver;
            Debug.Log($"Screen Impact: wired explicit ScreenImpactDirector + MeleeImpactVfxDriver on '{loco.name}' (LMB=Anime Impact Punch, J=Plain Punch, U=Tornado Kick).");
        }

        [MenuItem("Tools/Ethereal Star/Screen Impact/Create HitImpact_BWFlash Preset")]
        public static void CreateHitPresetMenu()
        {
            EnsureFolders();
            ScreenImpactPreset preset = EnsureHitPreset(forceDefaults: true);
            Selection.activeObject = preset;
            EditorGUIUtility.PingObject(preset);
        }

        /// <summary>
        /// One step that reproduces VFX_Impact_Frame_01 through the Director instead of the
        /// separate Port driver: same 1s lifetime, same Custom Data curves, same scales.
        /// Kept as its own asset so hand-tuned values in HitImpact_BWFlash survive.
        /// </summary>
        [MenuItem("Tools/Ethereal Star/Screen Impact/Create Vefects Frame Preset")]
        public static ScreenImpactPreset CreateVefectsFramePreset()
        {
            EnsureFolders();

            ScreenImpactPreset preset = AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(VefectsPresetPath);
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<ScreenImpactPreset>();
                preset.name = "HitImpact_VefectsFrame";
                AssetDatabase.CreateAsset(preset, VefectsPresetPath);
            }

            SerializedObject so = new SerializedObject(preset);
            so.FindProperty("priority").intValue = 10;
            SerializedProperty flashes = so.FindProperty("flashes");
            flashes.arraySize = 1;

            SerializedProperty step = flashes.GetArrayElementAtIndex(0);
            SetFlash(step, Color.white, 1f, 1f, screenDistort: true);
            step.FindPropertyRelative("distortIntensity").floatValue = 4f;
            step.FindPropertyRelative("distortSize").floatValue = 1f;
            step.FindPropertyRelative("distortBoost").floatValue = 2f;
            step.FindPropertyRelative("distortContrast").floatValue = 10f;
            step.FindPropertyRelative("distortDesaturate").floatValue = 1f;
            step.FindPropertyRelative("polarityCurve").animationCurveValue =
                ScreenImpactTintFlash.DefaultPolarityCurve;

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(preset);
            AssetDatabase.SaveAssets();

            Selection.activeObject = preset;
            EditorGUIUtility.PingObject(preset);
            Debug.Log(
                "Screen Impact: HitImpact_VefectsFrame created. Assign it to the Screen Impact Test Trigger " +
                "on the Player, then press F.");
            return preset;
        }

        [MenuItem("Tools/Ethereal Star/Screen Impact/Add Director + Test Trigger To Selection")]
        public static void AddTestRigToSelection()
        {
            GameObject selected = Selection.activeGameObject;
            if (selected == null)
            {
                Debug.LogWarning("Screen Impact: select a GameObject (e.g. the player) first.");
                return;
            }

            ScreenImpactDirector director = Object.FindAnyObjectByType<ScreenImpactDirector>();
            if (director == null)
            {
                GameObject host = new GameObject("ScreenImpactDirector");
                director = host.AddComponent<ScreenImpactDirector>();
                Undo.RegisterCreatedObjectUndo(host, "Create Screen Impact Director");
            }

            ScreenImpactTestTrigger trigger = selected.GetComponent<ScreenImpactTestTrigger>();
            if (trigger == null)
                trigger = Undo.AddComponent<ScreenImpactTestTrigger>(selected);

            SerializedObject so = new SerializedObject(trigger);
            so.FindProperty("preset").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(HitPresetPath);
            so.FindProperty("director").objectReferenceValue = director;
            so.FindProperty("impactCenter").objectReferenceValue = selected.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(trigger);

            Selection.activeObject = trigger;
            Debug.Log("Screen Impact: director + test trigger ready. Press F in Play Mode to fire HitImpact_BWFlash.");
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Scripts", "ScreenImpact");
            EnsureFolder(RootFolder, "Resources");
            EnsureFolder(ResourcesFolder, "ScreenImpact");
            EnsureFolder(RootFolder, "Presets");
            EnsureFolder(RootFolder, "Shaders");
            EnsureFolder(RootFolder, "Editor");
        }

        private static void EnsureFolder(string parent, string folderName)
        {
            string fullPath = Path.Combine(parent, folderName).Replace("\\", "/");
            if (!AssetDatabase.IsValidFolder(fullPath))
                AssetDatabase.CreateFolder(parent, folderName);
        }

        private static Material EnsureMaterial(Shader shader)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(shader)
                {
                    name = "ScreenImpactFilter"
                };
                AssetDatabase.CreateAsset(material, MaterialPath);
                return material;
            }

            if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
            }

            return material;
        }

        /// <summary>
        /// The silhouette shader is Hidden and only ever used as an override shader, so nothing
        /// references it. This material is what keeps it out of the build stripper.
        /// </summary>
        private static Material EnsureSilhouetteMaterial()
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(SilhouetteShaderPath);
            if (shader == null)
                return null;

            Material material = AssetDatabase.LoadAssetAtPath<Material>(SilhouetteMaterialPath);
            if (material == null)
            {
                material = new Material(shader)
                {
                    name = "ScreenImpactSilhouette"
                };
                AssetDatabase.CreateAsset(material, SilhouetteMaterialPath);
                return material;
            }

            if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
            }

            return material;
        }

        private static ScreenImpactPreset EnsureHitPreset(bool forceDefaults)
        {
            ScreenImpactPreset preset = AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(HitPresetPath);
            bool created = false;
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<ScreenImpactPreset>();
                preset.name = "HitImpact_BWFlash";
                AssetDatabase.CreateAsset(preset, HitPresetPath);
                created = true;
            }

            if (created || forceDefaults)
            {
                SerializedObject so = new SerializedObject(preset);
                so.FindProperty("priority").intValue = 10;
                SerializedProperty flashes = so.FindProperty("flashes");
                flashes.arraySize = 3;
                SetFlash(flashes.GetArrayElementAtIndex(0), Color.black, 0.04f, 1f, false);
                SetFlash(flashes.GetArrayElementAtIndex(1), Color.white, 0.08f, 1f, true);
                SetFlash(flashes.GetArrayElementAtIndex(2), Color.black, 0.04f, 1f, false);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(preset);
            }

            return preset;
        }

        private static ScreenImpactPreset EnsureAnimePunchPreset(bool forceDefaults)
        {
            ScreenImpactPreset preset = AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(AnimePunchPresetPath);
            bool created = false;
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<ScreenImpactPreset>();
                preset.name = "HitImpact_AnimePunch";
                AssetDatabase.CreateAsset(preset, AnimePunchPresetPath);
                created = true;
            }

            if (created || forceDefaults)
            {
                ScreenImpactTintFlash[] steps = ScreenImpactTintFlash.CreateDefaultProceduralImpactSequence();
                SerializedObject so = new SerializedObject(preset);
                so.FindProperty("priority").intValue = 20;
                SerializedProperty flashes = so.FindProperty("flashes");
                flashes.arraySize = steps.Length;
                for (int i = 0; i < steps.Length; i++)
                {
                    SerializedProperty el = flashes.GetArrayElementAtIndex(i);
                    SetFlash(el, steps[i].tint, steps[i].duration, steps[i].strength, screenDistort: false);
                    el.FindPropertyRelative("animeStage").intValue = (int)steps[i].animeStage;
                    el.FindPropertyRelative("animeInkColor").colorValue = steps[i].animeInkColor;
                    el.FindPropertyRelative("animePaperColor").colorValue = steps[i].animePaperColor;
                    el.FindPropertyRelative("animeAccentColor").colorValue = steps[i].animeAccentColor;
                    el.FindPropertyRelative("animeRimColorA").colorValue = steps[i].animeRimColorA;
                    el.FindPropertyRelative("animeRimColorB").colorValue = steps[i].animeRimColorB;
                    el.FindPropertyRelative("animeSphereRadius").floatValue = steps[i].animeSphereRadius;
                    el.FindPropertyRelative("animeSpikeIntensity").floatValue = steps[i].animeSpikeIntensity;
                    el.FindPropertyRelative("animeBlurStrength").floatValue = steps[i].animeBlurStrength;
                    el.FindPropertyRelative("animeSubjectSilhouetteOnly").boolValue = steps[i].animeSubjectSilhouetteOnly;
                    el.FindPropertyRelative("animeProceduralStyle").intValue = (int)steps[i].animeProceduralStyle;
                    el.FindPropertyRelative("animeTargetEmphasis").floatValue = steps[i].animeTargetEmphasis;
                    el.FindPropertyRelative("animeDistortionStrength").floatValue = steps[i].animeDistortionStrength;
                    el.FindPropertyRelative("animeVariationAmount").floatValue = steps[i].animeVariationAmount;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(preset);
            }

            return preset;
        }

        private static void SetFlash(
            SerializedProperty element,
            Color tint,
            float duration,
            float strength,
            bool screenDistort)
        {
            element.FindPropertyRelative("tint").colorValue = tint;
            element.FindPropertyRelative("duration").floatValue = duration;
            element.FindPropertyRelative("strength").floatValue = strength;
            element.FindPropertyRelative("fadeIn").boolValue = false;
            element.FindPropertyRelative("fadeOut").boolValue = false;
            element.FindPropertyRelative("fadeInCurve").animationCurveValue = ScreenImpactTintFlash.DefaultFadeInCurve;
            element.FindPropertyRelative("fadeOutCurve").animationCurveValue = ScreenImpactTintFlash.DefaultFadeOutCurve;
            element.FindPropertyRelative("screenDistort").boolValue = screenDistort;
            element.FindPropertyRelative("distortIntensity").floatValue = 4f;
            element.FindPropertyRelative("distortSize").floatValue = 0.15f;
            element.FindPropertyRelative("distortRadius").floatValue = 4f;
            element.FindPropertyRelative("distortAmount").floatValue = 0.01f;
            element.FindPropertyRelative("distortBoost").floatValue = 2f;
            element.FindPropertyRelative("distortContrast").floatValue = 10f;
            element.FindPropertyRelative("distortDesaturate").floatValue = 1f;
            element.FindPropertyRelative("distortIntensityCurve").animationCurveValue =
                screenDistort ? ScreenImpactTintFlash.DefaultDistortIntensityCurve : ScreenImpactTintFlash.DefaultFlatCurve;
            element.FindPropertyRelative("distortContrastCurve").animationCurveValue =
                screenDistort ? ScreenImpactTintFlash.DefaultDistortContrastCurve : ScreenImpactTintFlash.DefaultFlatCurve;
            element.FindPropertyRelative("distortBoostCurve").animationCurveValue =
                screenDistort ? ScreenImpactTintFlash.DefaultDistortBoostCurve : ScreenImpactTintFlash.DefaultFlatCurve;
            element.FindPropertyRelative("distortDesaturateCurve").animationCurveValue =
                screenDistort ? ScreenImpactTintFlash.DefaultDistortDesaturateCurve : ScreenImpactTintFlash.DefaultFlatCurve;
            element.FindPropertyRelative("distortSizeCurve").animationCurveValue =
                screenDistort ? ScreenImpactTintFlash.DefaultDistortSizeCurve : ScreenImpactTintFlash.DefaultFlatCurve;
            element.FindPropertyRelative("polarityCurve").animationCurveValue = new AnimationCurve();
            element.FindPropertyRelative("silhouetteFloor").boolValue = screenDistort;
            element.FindPropertyRelative("silhouetteMode").enumValueIndex = (int)ScreenImpactFloorMode.Silhouette;
            element.FindPropertyRelative("silhouetteThreshold").floatValue = 0.5f;
            element.FindPropertyRelative("silhouetteEdge").floatValue = 2f;
            element.FindPropertyRelative("lutCore").boolValue = false;
            element.FindPropertyRelative("lutCoreMode").enumValueIndex = (int)ScreenImpactLutCoreMode.VefectsRadius;
            element.FindPropertyRelative("lutCoreAmount").floatValue = 1f;
            element.FindPropertyRelative("lutCoreAmplitude").floatValue = 5f;
            element.FindPropertyRelative("lutCoreDistortAmount").floatValue = 0.05f;
            element.FindPropertyRelative("lutCoreSize").floatValue = 1f;
            element.FindPropertyRelative("lutCorePanCurve").animationCurveValue =
                ScreenImpactTintFlash.DefaultLutCorePanCurve;
            element.FindPropertyRelative("lutCoreSizeCurve").animationCurveValue =
                ScreenImpactTintFlash.DefaultLutCoreSizeCurve;
            element.FindPropertyRelative("animeStage").enumValueIndex = (int)ScreenImpactAnimeStage.Off;
            element.FindPropertyRelative("animeInkColor").colorValue = ScreenImpactTintFlash.DefaultAnimeInk;
            element.FindPropertyRelative("animePaperColor").colorValue = ScreenImpactTintFlash.DefaultAnimePaper;
            element.FindPropertyRelative("animeAccentColor").colorValue = ScreenImpactTintFlash.DefaultAnimeAcidYellow;
            element.FindPropertyRelative("animeRimColorA").colorValue = ScreenImpactTintFlash.DefaultAnimePinkMagenta;
            element.FindPropertyRelative("animeRimColorB").colorValue = ScreenImpactTintFlash.DefaultAnimeCrimson;
            element.FindPropertyRelative("animeSphereRadius").floatValue = 0.25f;
            element.FindPropertyRelative("animeSpikeIntensity").floatValue = 0.65f;
            element.FindPropertyRelative("animeBlurStrength").floatValue = 0.02f;
            element.FindPropertyRelative("animeSubjectSilhouetteOnly").boolValue = true;
        }

        private static void EnsureRendererFeature(string rendererPath, Material material, Material silhouetteMaterial)
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null)
                throw new FileNotFoundException($"Could not find renderer asset at {rendererPath}.");

            for (int i = rendererData.rendererFeatures.Count - 1; i >= 0; i--)
            {
                if (rendererData.rendererFeatures[i] == null)
                    rendererData.rendererFeatures.RemoveAt(i);
            }

            ScreenImpactRendererFeature impactFeature = null;
            for (int i = rendererData.rendererFeatures.Count - 1; i >= 0; i--)
            {
                if (rendererData.rendererFeatures[i] is not ScreenImpactRendererFeature found)
                    continue;

                if (impactFeature == null)
                {
                    impactFeature = found;
                    continue;
                }

                rendererData.rendererFeatures.RemoveAt(i);
                Object.DestroyImmediate(found, true);
            }

            if (impactFeature == null)
            {
                impactFeature = ScriptableObject.CreateInstance<ScreenImpactRendererFeature>();
                impactFeature.name = "Screen Impact Filter";
                AssetDatabase.AddObjectToAsset(impactFeature, rendererData);
                rendererData.rendererFeatures.Add(impactFeature);
            }

            impactFeature.SetMaterial(material);
            impactFeature.SetSilhouetteMaterial(silhouetteMaterial);

            int impactIndex = rendererData.rendererFeatures.IndexOf(impactFeature);
            if (impactIndex >= 0 && impactIndex < rendererData.rendererFeatures.Count - 1)
            {
                rendererData.rendererFeatures.RemoveAt(impactIndex);
                rendererData.rendererFeatures.Add(impactFeature);
            }

            impactFeature.Create();
            EditorUtility.SetDirty(impactFeature);
            EditorUtility.SetDirty(rendererData);
        }
    }
}
