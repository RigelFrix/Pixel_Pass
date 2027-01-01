using System.IO;
using PixelPass.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;

namespace PixelPass.World.Editor
{
    public static class PixelPassWorldProjectSetup
    {
        private const string RootFolder = "Assets/PixelPass/World";
        private const string TextureFolder = RootFolder + "/Textures";
        private const string CloudNoisePath = TextureFolder + "/CloudNoise.asset";
        // Godot NoiseTexture2D default size 512, FastNoiseLite frequency 0.01 → ~5.12 cycles.
        private const int CloudNoiseSize = 512;
        private const float CloudNoiseCycles = 5.12f;
        private const int CloudNoiseSeed = 1;
        private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";
        private const string MobileRendererPath = "Assets/Settings/Mobile_Renderer.asset";
        private const string VolumetricShaderPath = RootFolder + "/Shaders/PixelPassVolumetricLight.shader";
        private const string VolumetricMaterialPath = "Assets/PixelPass/Resources/PixelPass/VolumetricLight.mat";

        [MenuItem("Tools/Pixel Pass/World/Apply Setup")]
        public static void ApplySetup()
        {
            EnsureFolders();
            RebuildNoiseTexture(CloudNoisePath, CloudNoiseSize, CloudNoiseCycles, CloudNoiseSeed);
            Texture2D cloud = ResolveDefaultCloudNoise();

            const string sampleScenePath = "Assets/Scenes/SampleScene.unity";
            Scene sample = default;
            bool openedSample = false;
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene candidate = SceneManager.GetSceneAt(i);
                if (candidate.path == sampleScenePath)
                {
                    sample = candidate;
                    break;
                }
            }

            if (!sample.IsValid() || !sample.isLoaded)
            {
                sample = EditorSceneManager.OpenScene(sampleScenePath, OpenSceneMode.Additive);
                openedSample = true;
            }

            SceneManager.SetActiveScene(sample);
            WireWorldLightingInOpenScenes(cloud);
            EnsureVolumetricLightFeature();
            EditorSceneManager.MarkSceneDirty(sample);
            EditorSceneManager.SaveScene(sample);
            if (openedSample && SceneManager.sceneCount > 1)
                EditorSceneManager.CloseScene(sample, true);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("PixelPass World: cloud noise ready. World Lighting wired into SampleScene.");
        }

        /// <summary>Batch-mode entry for CI / agents without an open editor session.</summary>
        public static void ApplySetupBatch()
        {
            try
            {
                ApplySetup();
                EditorApplication.Exit(0);
            }
            catch (System.Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Full phase-1 authoring: world cloud + SampleScene World Lighting.
        /// Unity -batchmode -executeMethod PixelPass.World.Editor.PixelPassWorldProjectSetup.ApplyVisualModuleSetupBatch
        /// </summary>
        public static void ApplyVisualModuleSetupBatch()
        {
            try
            {
                ApplySetup();
                AssetDatabase.SaveAssets();
                EditorApplication.Exit(0);
            }
            catch (System.Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("Tools/Pixel Pass/World/Rebuild Cloud Noise")]
        public static void RebuildCloudNoiseMenu()
        {
            EnsureFolders();
            Texture2D cloud = RebuildNoiseTexture(CloudNoisePath, CloudNoiseSize, CloudNoiseCycles, CloudNoiseSeed);
            Selection.activeObject = cloud;
            EditorGUIUtility.PingObject(cloud);
        }

        [MenuItem("Tools/Pixel Pass/World/Use Vefects Perlin For Clouds")]
        public static void UseVefectsPerlinForCloudsMenu()
        {
            Texture2D perlin = AssetDatabase.LoadAssetAtPath<Texture2D>(
                PixelPassWorldLighting.DefaultVefectsPerlinPath);
            if (perlin == null)
            {
                Debug.LogError("Missing Vefects Perlin at " + PixelPassWorldLighting.DefaultVefectsPerlinPath);
                return;
            }

            WireWorldLightingInOpenScenes(perlin);
            Debug.Log("PixelPass World: assigned Vefects Perlin to World Lighting in open scenes.");
        }

        [MenuItem("Tools/Pixel Pass/World/Add World Lighting To Scene")]
        public static void AddWorldLightingToScene()
        {
            EnsureFolders();
            Texture2D cloud = ResolveDefaultCloudNoise();
            GameObject go = EnsureWorldLightingObject(cloud);
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
        }

        private static Texture2D ResolveDefaultCloudNoise()
        {
            Texture2D perlin = AssetDatabase.LoadAssetAtPath<Texture2D>(
                PixelPassWorldLighting.DefaultVefectsPerlinPath);
            if (perlin != null)
                return perlin;

            return AssetDatabase.LoadAssetAtPath<Texture2D>(CloudNoisePath);
        }

        /// <summary>
        /// Low-frequency wrap noise. Size 512 / 5.12 cycles matches Godot FastNoiseLite
        /// frequency 0.01 on a 512 NoiseTexture2D. Five octaves mimic default FBm.
        /// </summary>
        public static Texture2D RebuildNoiseTexture(string assetPath, int size, float cyclesPerTexture, int seed)
        {
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (texture == null)
            {
                texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
                {
                    name = Path.GetFileNameWithoutExtension(assetPath),
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear
                };
                AssetDatabase.CreateAsset(texture, assetPath);
            }
            else if (texture.width != size || texture.height != size)
            {
                texture.Reinitialize(size, size);
            }

            FillLowFrequencyNoise(texture, size, cyclesPerTexture, seed);
            EditorUtility.SetDirty(texture);
            AssetDatabase.SaveAssets();
            return texture;
        }

        /// <summary>
        /// Godot NoiseTexture2D with seamless FastNoiseLite (Albedo2/3/Wind in Dylearn demo).
        /// frequency * textureSize = cyclesPerTexture (e.g. 0.0046 * 512 = 2.3552).
        /// </summary>
        public static Texture2D RebuildSeamlessNoiseTexture(string assetPath, int size, float cyclesPerTexture, int seed)
        {
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (texture == null)
            {
                texture = new Texture2D(size, size, TextureFormat.RGBA32, false, true)
                {
                    name = Path.GetFileNameWithoutExtension(assetPath),
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Point
                };
                AssetDatabase.CreateAsset(texture, assetPath);
            }
            else if (texture.width != size || texture.height != size)
            {
                texture.Reinitialize(size, size);
            }

            FillSeamlessLowFrequencyNoise(texture, size, cyclesPerTexture, seed);
            EditorUtility.SetDirty(texture);
            AssetDatabase.SaveAssets();
            return texture;
        }

        public static void FillSeamlessLowFrequencyNoise(Texture2D texture, int size, float cyclesPerTexture, int seed)
        {
            float offset = seed * 17.13f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size * cyclesPerTexture + offset;
                    float v = y / (float)size * cyclesPerTexture + offset * 0.73f;
                    float n = 0f;
                    float amplitude = 1f;
                    float frequency = 1f;
                    float amplitudeSum = 0f;
                    for (int octave = 0; octave < 5; octave++)
                    {
                        n += SampleSeamlessPerlin(
                            u * frequency,
                            v * frequency,
                            cyclesPerTexture * frequency,
                            seed + octave * 31) * amplitude;
                        amplitudeSum += amplitude;
                        amplitude *= 0.5f;
                        frequency *= 2f;
                    }

                    n /= amplitudeSum;
                    texture.SetPixel(x, y, new Color(n, n, n, 1f));
                }
            }

            texture.Apply(false, false);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Point;
        }

        private static float SampleSeamlessPerlin(float u, float v, float period, int seed)
        {
            if (period < 1e-5f)
                period = 1e-5f;

            float phaseOffset = seed * 0.171f;
            float twoPi = Mathf.PI * 2f;
            float su = Mathf.Cos(u / period * twoPi);
            float sv = Mathf.Cos(v / period * twoPi);
            float tu = Mathf.Sin(u / period * twoPi);
            float tv = Mathf.Sin(v / period * twoPi);
            float n1 = Mathf.PerlinNoise(su + phaseOffset, sv + phaseOffset);
            float n2 = Mathf.PerlinNoise(tu + phaseOffset, tv + phaseOffset);
            return (n1 + n2) * 0.5f;
        }

        public static void FillLowFrequencyNoise(Texture2D texture, int size, float cyclesPerTexture, int seed)
        {
            float offset = seed * 17.13f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size * cyclesPerTexture + offset;
                    float v = y / (float)size * cyclesPerTexture + offset * 0.73f;
                    float n = 0f;
                    float amplitude = 1f;
                    float frequency = 1f;
                    float amplitudeSum = 0f;
                    for (int octave = 0; octave < 5; octave++)
                    {
                        n += Mathf.PerlinNoise(u * frequency, v * frequency) * amplitude;
                        amplitudeSum += amplitude;
                        amplitude *= 0.5f;
                        frequency *= 2f;
                    }

                    n /= amplitudeSum;
                    texture.SetPixel(x, y, new Color(n, n, n, 1f));
                }
            }

            texture.Apply(false, false);
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.filterMode = FilterMode.Bilinear;
        }

        private static void WireWorldLightingInOpenScenes(Texture2D cloud)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (!scene.isLoaded)
                    continue;

                PixelPassWorldLighting existing = Object.FindFirstObjectByType<PixelPassWorldLighting>(
                    FindObjectsInactive.Include);
                if (existing != null)
                {
                    SerializedObject so = new(existing);
                    so.FindProperty("cloudNoise").objectReferenceValue = cloud;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    existing.ApplyDylearnCloudDefaults();
                    existing.ApplyDaylightSun();
                    existing.Publish();
                    EditorUtility.SetDirty(existing);
                    continue;
                }

                EnsureWorldLightingObject(cloud);
            }
        }

        private static GameObject EnsureWorldLightingObject(Texture2D cloud)
        {
            PixelPassWorldLighting existing = Object.FindFirstObjectByType<PixelPassWorldLighting>(
                FindObjectsInactive.Include);
            if (existing != null)
            {
                SerializedObject so = new(existing);
                so.FindProperty("cloudNoise").objectReferenceValue = cloud;
                so.ApplyModifiedPropertiesWithoutUndo();
                existing.ApplyDaylightSun();
                existing.Publish();
                EditorUtility.SetDirty(existing);
                return existing.gameObject;
            }

            Light sun = FindDirectionalLight();
            GameObject go = sun != null
                ? sun.gameObject
                : new GameObject("PixelPass World Lighting");
            if (sun == null)
                Undo.RegisterCreatedObjectUndo(go, "Create PixelPass World Lighting");

            var lighting = go.GetComponent<PixelPassWorldLighting>();
            if (lighting == null)
                lighting = Undo.AddComponent<PixelPassWorldLighting>(go);

            SerializedObject lightingSo = new(lighting);
            lightingSo.FindProperty("cloudNoise").objectReferenceValue = cloud;
            if (sun != null)
                lightingSo.FindProperty("directionalLight").objectReferenceValue = sun;
            lightingSo.ApplyModifiedPropertiesWithoutUndo();
            lighting.ApplyDylearnCloudDefaults();
            lighting.ApplyDaylightSun();
            lighting.Publish();
            EditorSceneManager.MarkSceneDirty(go.scene);
            return go;
        }

        private static void EnsureVolumetricLightFeature()
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(VolumetricShaderPath);
            if (shader == null)
                shader = Shader.Find("Hidden/PixelPass/VolumetricLight");
            if (shader == null)
            {
                Debug.LogWarning("PixelPass World: volumetric light shader missing; skipping renderer feature.");
                return;
            }

            Material material = AssetDatabase.LoadAssetAtPath<Material>(VolumetricMaterialPath);
            if (material == null)
            {
                EnsureFolder("Assets/PixelPass/Resources/PixelPass");
                material = new Material(shader) { name = "VolumetricLight" };
                AssetDatabase.CreateAsset(material, VolumetricMaterialPath);
            }
            else
            {
                material.shader = shader;
            }

            EnsureVolumetricRendererFeature(PcRendererPath, material);
            EnsureVolumetricRendererFeature(MobileRendererPath, material);
            AssetDatabase.SaveAssets();
        }

        private static void EnsureVolumetricRendererFeature(string rendererPath, Material material)
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null)
                return;

            PixelPassVolumetricLightRendererFeature feature = null;
            for (int i = rendererData.rendererFeatures.Count - 1; i >= 0; i--)
            {
                if (rendererData.rendererFeatures[i] is not PixelPassVolumetricLightRendererFeature found)
                    continue;

                if (feature == null)
                {
                    feature = found;
                    continue;
                }

                rendererData.rendererFeatures.RemoveAt(i);
                Object.DestroyImmediate(found, true);
            }

            if (feature == null)
            {
                feature = ScriptableObject.CreateInstance<PixelPassVolumetricLightRendererFeature>();
                feature.name = "PixelPass Volumetric Light";
                AssetDatabase.AddObjectToAsset(feature, rendererData);
                rendererData.rendererFeatures.Add(feature);
            }

            feature.SetMaterial(material);
            feature.Create();
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(rendererData);
        }

        private static Light FindDirectionalLight()
        {
            Light[] lights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].type == LightType.Directional)
                    return lights[i];
            }

            return null;
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/PixelPass");
            EnsureFolder(RootFolder);
            EnsureFolder(RootFolder + "/Runtime");
            EnsureFolder(RootFolder + "/ShaderLibrary");
            EnsureFolder(RootFolder + "/Editor");
            EnsureFolder(TextureFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);

            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
