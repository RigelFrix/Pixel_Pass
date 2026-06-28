#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PixelPass.Editor
{
    public static class HitImpactProjectSetup
    {
        private const string ShaderPath = "Assets/PixelPass/ImpactFrame/Shaders/ImpactFrame.shader";
        private const string MaterialPath = "Assets/PixelPass/ImpactFrame/Resources/PixelPass/ImpactFrame.mat";
        private const string ProfilesFolder = "Assets/PixelPass/ImpactFrame/Profiles";
        private const string StepPath = "Assets/PixelPass/ImpactFrame/Profiles/HitImpact_Step_BlackWhite.asset";
        private const string LightPresetPath = "Assets/PixelPass/ImpactFrame/Profiles/HitImpact_Preset_Light.asset";
        private const string HeavyPresetPath = "Assets/PixelPass/ImpactFrame/Profiles/HitImpact_Preset_Heavy.asset";
        private const string LibraryPath = "Assets/PixelPass/ImpactFrame/Profiles/HitImpact_Library.asset";
        private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";
        private const string MobileRendererPath = "Assets/Settings/Mobile_Renderer.asset";

        [MenuItem("Tools/Pixel Pass/Hit Impact/Apply Project Setup")]
        public static void ApplyProjectSetup()
        {
            EnsureFolders();

            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
            if (shader == null)
            {
                EditorUtility.DisplayDialog("Hit Impact", $"Shader not found at {ShaderPath}", "OK");
                return;
            }

            Material material = EnsureMaterial(shader);
            EnsureRendererFeature(PcRendererPath, material);
            EnsureRendererFeature(MobileRendererPath, material);

            HitImpactStep step = EnsureStep();
            HitImpactPreset lightPreset = EnsurePreset(LightPresetPath, "HitImpact_Preset_Light", step);
            HitImpactPreset heavyPreset = EnsurePreset(HeavyPresetPath, "HitImpact_Preset_Heavy", step);
            HitImpactLibrary library = EnsureLibrary(lightPreset, heavyPreset);

            EnsureSceneObjects();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = library;
            EditorGUIUtility.PingObject(library);
            Debug.Log("PixelPass: Hit Impact setup applied.");
        }

        private static void EnsureFolders()
        {
            Directory.CreateDirectory("Assets/PixelPass/ImpactFrame/Resources/PixelPass");
            Directory.CreateDirectory(ProfilesFolder);
            AssetDatabase.Refresh();
        }

        private static Material EnsureMaterial(Shader shader)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, MaterialPath);
            }

            material.shader = shader;
            material.name = "ImpactFrame";
            EditorUtility.SetDirty(material);
            return material;
        }

        private static HitImpactStep EnsureStep()
        {
            HitImpactStep step = AssetDatabase.LoadAssetAtPath<HitImpactStep>(StepPath);
            if (step == null)
            {
                step = ScriptableObject.CreateInstance<HitImpactStep>();
                step.name = "HitImpact_Step_BlackWhite";
                AssetDatabase.CreateAsset(step, StepPath);
            }

            HitImpactStepDefaults.ApplyBlackWhite(step);
            EditorUtility.SetDirty(step);
            return step;
        }

        private static HitImpactPreset EnsurePreset(string path, string name, HitImpactStep step)
        {
            HitImpactPreset preset = AssetDatabase.LoadAssetAtPath<HitImpactPreset>(path);
            bool isHeavy = path == HeavyPresetPath;
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<HitImpactPreset>();
                preset.name = name;
                AssetDatabase.CreateAsset(preset, path);
            }

            SerializedObject serializedPreset = new SerializedObject(preset);
            SerializedProperty stepsProperty = serializedPreset.FindProperty("steps");
            if (stepsProperty.arraySize == 0)
            {
                stepsProperty.arraySize = isHeavy ? 2 : 1;
                for (int i = 0; i < stepsProperty.arraySize; i++)
                {
                    SerializedProperty element = stepsProperty.GetArrayElementAtIndex(i);
                    element.FindPropertyRelative("label").stringValue = isHeavy ? (i == 0 ? "Snap" : "Hold") : "Impact";
                    element.FindPropertyRelative("step").objectReferenceValue = step;
                }
            }

            if (isHeavy)
            {
                SerializedProperty scalingProperty = serializedPreset.FindProperty("scaling");
                scalingProperty.FindPropertyRelative("intensityFromDamage").animationCurveValue =
                    AnimationCurve.Linear(0f, 0.85f, 1f, 1.35f);
                scalingProperty.FindPropertyRelative("durationFromDamage").animationCurveValue =
                    AnimationCurve.Linear(0f, 1f, 1f, 1.25f);
            }

            serializedPreset.ApplyModifiedProperties();

            preset.useTargetLayerFromContext = true;
            preset.fallbackTargetLayers = LayerMask.GetMask("Player");
            EditorUtility.SetDirty(preset);
            return preset;
        }

        private static HitImpactLibrary EnsureLibrary(HitImpactPreset light, HitImpactPreset heavy)
        {
            HitImpactLibrary library = AssetDatabase.LoadAssetAtPath<HitImpactLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<HitImpactLibrary>();
                library.name = "HitImpact_Library";
                AssetDatabase.CreateAsset(library, LibraryPath);
            }

            library.defaultPreset = light;
            library.lightHit = light;
            library.mediumHit = light;
            library.heavyHit = heavy;
            library.critHit = heavy;
            library.finisherHit = heavy;
            library.mediumDamageThreshold = 25f;
            library.heavyDamageThreshold = 55f;
            EditorUtility.SetDirty(library);
            return library;
        }

        private static void EnsureRendererFeature(string rendererPath, Material material)
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null)
            {
                return;
            }

            if (!rendererData.TryGetRendererFeature(out ImpactFrameRendererFeature feature))
            {
                feature = ScriptableObject.CreateInstance<ImpactFrameRendererFeature>();
                feature.name = "Impact Frame";
                feature.SetMaterial(material);
                AssetDatabase.AddObjectToAsset(feature, rendererData);
                rendererData.rendererFeatures.Add(feature);
            }
            else
            {
                feature.SetMaterial(material);
            }

            feature.Create();
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(rendererData);
        }

        private static void EnsureSceneObjects()
        {
            HitImpactDriver driver = Object.FindFirstObjectByType<HitImpactDriver>();
            if (driver == null)
            {
                GameObject driverObject = new GameObject("HitImpactDriver");
                driverObject.AddComponent<HitImpactDriver>();
                EditorSceneManager.MarkSceneDirty(driverObject.scene);
            }

            HitImpactPlayer player = Object.FindFirstObjectByType<HitImpactPlayer>();
            if (player != null)
            {
                HitImpactLibrary library = AssetDatabase.LoadAssetAtPath<HitImpactLibrary>(LibraryPath);
                SerializedObject serializedPlayer = new SerializedObject(player);
                serializedPlayer.FindProperty("library").objectReferenceValue = library;
                serializedPlayer.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(player);
            }
        }
    }
}
#endif
