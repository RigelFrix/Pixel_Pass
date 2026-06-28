using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PixelPass.Editor
{
    public static class OutlinedPixelateProjectSetup
    {
        private const string RootFolder = "Assets/PixelPass";
        private const string ResourcesFolder = "Assets/PixelPass/Resources";
        private const string PixelResourcesFolder = "Assets/PixelPass/Resources/PixelPass";
        private const string TextureFolder = "Assets/PixelPass/Textures";
        private const string MaterialFolder = "Assets/PixelPass/Materials";
        private const string MeshFolder = "Assets/PixelPass/Meshes";

        private const string EffectShaderPath = "Assets/PixelPass/Shaders/OutlinedPixelate.shader";
        private const string StylizedToonShaderPath = "Assets/PixelPass/Shaders/StylizedToonLit.shader";
        private const string CelCharacterShaderPath = "Assets/PixelPass/Shaders/CelCharacterLit.shader";
        private const string CharacterMaterialPath = "Assets/PixelPass/Materials/PixelPass_Character.mat";
        private const string EffectMaterialPath = "Assets/PixelPass/Resources/PixelPass/OutlinedPixelate.mat";
        private const string CheckerTexturePath = "Assets/PixelPass/Textures/Checker.asset";
        private const string BoxMaterialPath = "Assets/PixelPass/Materials/PixelPass_Box.mat";
        private const string GroundMaterialPath = "Assets/PixelPass/Materials/PixelPass_Ground.mat";
        private const string CrystalMaterialPath = "Assets/PixelPass/Materials/PixelPass_Crystal.mat";
        private const string OctahedronMeshPath = "Assets/PixelPass/Meshes/Octahedron.asset";

        private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";
        private const string MobileRendererPath = "Assets/Settings/Mobile_Renderer.asset";
        private const string SceneProfilePath = "Assets/Settings/SampleSceneProfile.asset";
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";

        [MenuItem("Tools/Pixel Pass/Apply Package Setup")]
        public static void ApplyToProject()
        {
            EnsureFolders();

            Shader effectShader = AssetDatabase.LoadAssetAtPath<Shader>(EffectShaderPath);
            if (effectShader == null)
                throw new FileNotFoundException($"Could not find outlined pixel shader at {EffectShaderPath}.");

            Material effectMaterial = EnsureEffectMaterial(effectShader);

            EnsureRendererFeature(PcRendererPath, effectMaterial);
            EnsureRendererFeature(MobileRendererPath, effectMaterial);
            EnsureVolumeOverride(SceneProfilePath);

            Shader celShader = AssetDatabase.LoadAssetAtPath<Shader>(CelCharacterShaderPath);
            if (celShader != null)
                EnsureCharacterMaterial(celShader);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("PixelPass: package setup applied successfully.");
        }

        [MenuItem("Tools/Pixel Pass/Create Character Cel Material")]
        public static void CreateCharacterCelMaterial()
        {
            EnsureFolders();

            Shader celShader = AssetDatabase.LoadAssetAtPath<Shader>(CelCharacterShaderPath);
            if (celShader == null)
                celShader = Shader.Find("PixelPass/Cel Character Lit");

            if (celShader == null)
                throw new MissingReferenceException($"Could not find cel character shader at {CelCharacterShaderPath}.");

            Material characterMaterial = EnsureCharacterMaterial(celShader);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = characterMaterial;
            EditorGUIUtility.PingObject(characterMaterial);

            Debug.Log($"PixelPass: character cel material ready at {CharacterMaterialPath}.");
        }

        [MenuItem("Tools/Pixel Pass/Use Cel Visual Mode (Outlines Only)")]
        public static void ApplyCelVisualMode()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(SceneProfilePath);
            if (profile == null)
                throw new FileNotFoundException($"Could not find volume profile at {SceneProfilePath}.");

            if (!profile.TryGet(out OutlinedPixelateVolume volume))
                throw new MissingReferenceException("Volume profile is missing OutlinedPixelateVolume.");

            volume.pixelSize.overrideState = true;
            volume.pixelSize.value = 1;

            volume.depthEdgeStrength.overrideState = true;
            volume.depthEdgeStrength.value = 1.12f;

            volume.normalEdgeStrength.overrideState = true;
            volume.normalEdgeStrength.value = 1.32f;

            EditorUtility.SetDirty(volume);
            EditorUtility.SetDirty(profile);

            AssetDatabase.SaveAssets();
            Debug.Log("PixelPass: cel visual mode enabled (screen outlines on, pixelation off).");
        }

        [MenuItem("Tools/Pixel Pass/Rebuild Sample Scene")]
        public static void RebuildSampleScene()
        {
            EnsureSampleScene();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("PixelPass: sample scene rebuilt successfully.");
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets", "PixelPass");
            EnsureFolder(RootFolder, "Resources");
            EnsureFolder(ResourcesFolder, "PixelPass");
            EnsureFolder(RootFolder, "Textures");
            EnsureFolder(RootFolder, "Materials");
            EnsureFolder(RootFolder, "Meshes");
        }

        private static void EnsureFolder(string parent, string folderName)
        {
            string fullPath = Path.Combine(parent, folderName).Replace("\\", "/");
            if (!AssetDatabase.IsValidFolder(fullPath))
                AssetDatabase.CreateFolder(parent, folderName);
        }

        private static Material EnsureEffectMaterial(Shader shader)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(EffectMaterialPath);
            if (material == null)
            {
                material = new Material(shader)
                {
                    name = "OutlinedPixelate"
                };

                AssetDatabase.CreateAsset(material, EffectMaterialPath);
            }

            material.shader = shader;
            EditorUtility.SetDirty(material);

            return material;
        }

        private static void EnsureRendererFeature(string rendererPath, Material effectMaterial)
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null)
                throw new FileNotFoundException($"Could not find renderer asset at {rendererPath}.");

            if (!rendererData.TryGetRendererFeature(out OutlinedPixelateRendererFeature feature))
            {
                feature = ScriptableObject.CreateInstance<OutlinedPixelateRendererFeature>();
                feature.name = "Outlined Pixelate";
                feature.SetMaterial(effectMaterial);

                AssetDatabase.AddObjectToAsset(feature, rendererData);
                rendererData.rendererFeatures.Add(feature);
            }
            else
            {
                feature.SetMaterial(effectMaterial);
            }

            feature.Create();

            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(rendererData);
        }

        private static void EnsureVolumeOverride(string profilePath)
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (profile == null)
                throw new FileNotFoundException($"Could not find volume profile at {profilePath}.");

            profile.components.RemoveAll(component => component == null);

            OutlinedPixelateVolume volume;
            if (!profile.TryGet(out volume))
            {
                volume = ScriptableObject.CreateInstance<OutlinedPixelateVolume>();
                volume.name = nameof(OutlinedPixelateVolume);
                volume.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                volume.SetAllOverridesTo(true);

                AssetDatabase.AddObjectToAsset(volume, profile);
                profile.components.Add(volume);
            }

            volume.active = true;

            volume.pixelSize.overrideState = true;
            volume.pixelSize.value = 6;

            volume.normalEdgeStrength.overrideState = true;
            volume.normalEdgeStrength.value = 0.3f;

            volume.depthEdgeStrength.overrideState = true;
            volume.depthEdgeStrength.value = 0.4f;

            volume.fixedPixelGrid.overrideState = true;
            volume.fixedPixelGrid.value = true;

            volume.referenceVerticalResolution.overrideState = true;
            volume.referenceVerticalResolution.value = 1080;

            volume.affectedLayers.overrideState = true;
            volume.affectedLayers.value = ~0;

            volume.outlineOnlyLayers.overrideState = true;
            volume.outlineOnlyLayers.value = 0;

            EditorUtility.SetDirty(volume);
            EditorUtility.SetDirty(profile);
            profile.Reset();
        }

        private static void EnsureSampleScene()
        {
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            ConfigureCamera();
            ConfigureDirectionalLight();
            ConfigureRenderSettings();
            ConfigureGlobalVolume();
            ConfigurePackageObjects();
            ConfigureSpotLight();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void ConfigureCamera()
        {
            Camera camera = Camera.main;
            if (camera == null)
                camera = Object.FindFirstObjectByType<Camera>();

            if (camera == null)
                throw new MissingReferenceException("SampleScene is missing a camera.");

            camera.orthographic = true;
            camera.orthographicSize = 1f;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 10f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color32(0x15, 0x17, 0x29, 0xFF);
            camera.allowHDR = true;

            camera.transform.position = new Vector3(0f, 1.1547005f, 2f);
            camera.transform.rotation = Quaternion.Euler(30f, 180f, 0f);
        }

        private static void ConfigureDirectionalLight()
        {
            GameObject lightObject = GameObject.Find("Directional Light");
            Light light = lightObject != null ? lightObject.GetComponent<Light>() : Object.FindFirstObjectByType<Light>();
            if (light == null)
                throw new MissingReferenceException("SampleScene is missing a directional light.");

            light.type = LightType.Directional;
            light.color = new Color32(0xFF, 0xFC, 0x9C, 0xFF);
            light.intensity = 0.5f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(45f, -45f, 0f);
        }

        private static void ConfigureRenderSettings()
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientSkyColor = new Color32(0x2D, 0x36, 0x45, 0xFF);
            RenderSettings.ambientEquatorColor = new Color32(0x2D, 0x36, 0x45, 0xFF);
            RenderSettings.ambientGroundColor = new Color32(0x2D, 0x36, 0x45, 0xFF);
            RenderSettings.ambientIntensity = 1.5f;

            GameObject lightObject = GameObject.Find("Directional Light");
            Light directional = lightObject != null ? lightObject.GetComponent<Light>() : null;
            RenderSettings.sun = directional;
        }

        private static void ConfigureGlobalVolume()
        {
            Volume volume = Object.FindFirstObjectByType<Volume>();
            if (volume == null)
                throw new MissingReferenceException("SampleScene is missing the global volume.");

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(SceneProfilePath);
            volume.sharedProfile = profile;
            volume.isGlobal = true;
            volume.priority = 0f;
            volume.weight = 1f;
        }

        private static void ConfigurePackageObjects()
        {
            Shader stylizedShader = AssetDatabase.LoadAssetAtPath<Shader>(StylizedToonShaderPath);
            if (stylizedShader == null)
                stylizedShader = Shader.Find("PixelPass/Stylized Toon Lit");

            if (stylizedShader == null)
                throw new MissingReferenceException($"Could not find the stylized toon shader at {StylizedToonShaderPath}.");

            Texture2D checker = EnsureCheckerTexture();
            Mesh octahedron = EnsureOctahedronMesh();

            Material boxMaterial = EnsureStylizedMaterial(
                BoxMaterialPath,
                stylizedShader,
                Color.white,
                checker,
                new Vector2(1.5f, 1.5f),
                0.1f,
                0f,
                Color.black);

            Material groundMaterial = EnsureStylizedMaterial(
                GroundMaterialPath,
                stylizedShader,
                Color.white,
                checker,
                new Vector2(3f, 3f),
                0f,
                0f,
                Color.black);

            Material crystalMaterial = EnsureStylizedMaterial(
                CrystalMaterialPath,
                stylizedShader,
                new Color32(0x23, 0x79, 0xCF, 0xFF),
                null,
                Vector2.one,
                0.85f,
                0f,
                new Color32(0x14, 0x35, 0x42, 0xFF));

            GameObject root = FindOrCreateRoot("PixelPass Objects");

            GameObject ground = FindOrCreatePrimitive(root.transform, "Ground", PrimitiveType.Plane);
            ground.transform.localPosition = Vector3.zero;
            ground.transform.localRotation = Quaternion.identity;
            ground.transform.localScale = new Vector3(0.2f, 1f, 0.2f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = groundMaterial;

            GameObject largeBox = FindOrCreatePrimitive(root.transform, "Large Box", PrimitiveType.Cube);
            largeBox.transform.localPosition = new Vector3(0f, 0.2001f, 0f);
            largeBox.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            largeBox.transform.localScale = new Vector3(0.4f, 0.4f, 0.4f);
            largeBox.GetComponent<MeshRenderer>().sharedMaterial = boxMaterial;

            GameObject smallBox = FindOrCreatePrimitive(root.transform, "Small Box", PrimitiveType.Cube);
            smallBox.transform.localPosition = new Vector3(-0.4f, 0.1001f, -0.15f);
            smallBox.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            smallBox.transform.localScale = new Vector3(0.2f, 0.2f, 0.2f);
            smallBox.GetComponent<MeshRenderer>().sharedMaterial = boxMaterial;

            GameObject crystal = FindOrCreateObject(root.transform, "Crystal");
            crystal.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            crystal.transform.localRotation = Quaternion.identity;
            crystal.transform.localScale = Vector3.one * 0.2f;

            MeshFilter meshFilter = crystal.GetComponent<MeshFilter>();
            if (meshFilter == null)
                meshFilter = crystal.AddComponent<MeshFilter>();
            meshFilter.sharedMesh = octahedron;

            MeshRenderer meshRenderer = crystal.GetComponent<MeshRenderer>();
            if (meshRenderer == null)
                meshRenderer = crystal.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = crystalMaterial;

            OutlinedPixelateCrystalAnimator animator = crystal.GetComponent<OutlinedPixelateCrystalAnimator>();
            if (animator == null)
                crystal.AddComponent<OutlinedPixelateCrystalAnimator>();
        }

        private static void ConfigureSpotLight()
        {
            GameObject root = FindOrCreateRoot("PixelPass Objects");
            GameObject lightObject = FindOrCreateObject(root.transform, "Warm Spotlight");

            lightObject.transform.localPosition = new Vector3(2f, 2f, 0f);
            lightObject.transform.LookAt(Vector3.zero);

            Light spot = lightObject.GetComponent<Light>();
            if (spot != null)
                spot.enabled = false;

            PixelPassCustomLight customLight = lightObject.GetComponent<PixelPassCustomLight>();
            if (customLight == null)
                customLight = lightObject.AddComponent<PixelPassCustomLight>();

            customLight.LightEnabled = true;
            customLight.LightType = PixelPassCustomLight.GeneratedLightType.Spot;
            customLight.LightColor = new Color32(0xFF, 0x88, 0x00, 0xFF);
            customLight.Intensity = 1f;
            customLight.Range = 10f;
            customLight.SpotAngle = 22.5f;
            customLight.InnerSpotAngle = 21f;
            customLight.ShadeSteps = 4;
            customLight.BandSoftness = 0.08f;
            customLight.DisableAttachedUnityLight = true;

            EditorUtility.SetDirty(customLight);
        }

        private static Texture2D EnsureCheckerTexture()
        {
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(CheckerTexturePath);
            if (texture != null)
                return texture;

            texture = new Texture2D(8, 8, TextureFormat.RGBA32, false, true)
            {
                name = "Checker",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };

            Color light = new Color32(0x8A, 0x93, 0x8D, 0xFF);
            Color dark = new Color32(0x5B, 0x63, 0x60, 0xFF);

            for (int y = 0; y < texture.height; y++)
            {
                for (int x = 0; x < texture.width; x++)
                {
                    bool useLight = ((x / 2) + (y / 2)) % 2 == 0;
                    texture.SetPixel(x, y, useLight ? light : dark);
                }
            }

            texture.Apply(false, false);

            AssetDatabase.CreateAsset(texture, CheckerTexturePath);
            EditorUtility.SetDirty(texture);

            return texture;
        }

        private static Mesh EnsureOctahedronMesh()
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(OctahedronMeshPath);
            if (mesh != null)
                return mesh;

            mesh = new Mesh
            {
                name = "Octahedron"
            };

            Vector3[] vertices =
            {
                Vector3.up,
                Vector3.down,
                Vector3.left,
                Vector3.right,
                Vector3.forward,
                Vector3.back
            };

            int[] triangles =
            {
                0, 4, 3,
                0, 2, 4,
                0, 5, 2,
                0, 3, 5,
                1, 3, 4,
                1, 4, 2,
                1, 2, 5,
                1, 5, 3
            };

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            AssetDatabase.CreateAsset(mesh, OctahedronMeshPath);
            EditorUtility.SetDirty(mesh);

            return mesh;
        }

        private static Material EnsureCharacterMaterial(Shader shader)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(CharacterMaterialPath);
            if (material == null)
            {
                material = new Material(shader)
                {
                    name = "PixelPass_Character"
                };

                AssetDatabase.CreateAsset(material, CharacterMaterialPath);
            }

            material.shader = shader;
            material.SetColor("_BaseColor", new Color(0.82f, 0.78f, 0.72f, 1f));
            material.SetColor("_HighlightColor", new Color(1f, 0.98f, 0.94f, 1f));
            material.SetColor("_ShadowColor", new Color(0.42f, 0.48f, 0.62f, 1f));
            material.SetColor("_RimColor", new Color(0.75f, 0.85f, 1f, 1f));
            material.SetColor("_SpecularColor", Color.white);
            material.SetFloat("_ShadeSteps", 3f);
            material.SetFloat("_AmbientStrength", 0.4f);
            material.SetFloat("_BandSoftness", 0.12f);
            material.SetFloat("_Smoothness", 0.35f);
            material.SetFloat("_SpecularThreshold", 0.82f);
            material.SetFloat("_SpecularStrength", 0.22f);
            material.SetFloat("_RimPower", 3.5f);
            material.SetFloat("_RimStrength", 0.35f);

            EditorUtility.SetDirty(material);

            return material;
        }

        private static Material EnsureStylizedMaterial(
            string path,
            Shader shader,
            Color baseColor,
            Texture texture,
            Vector2 tiling,
            float smoothness,
            float metallic,
            Color emissionColor)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader)
                {
                    name = Path.GetFileNameWithoutExtension(path)
                };

                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            material.SetColor("_BaseColor", baseColor);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_ShadeSteps", 4f);
            material.SetColor("_ShadowTint", new Color(0.15f, 0.18f, 0.24f, 1f));
            material.SetFloat("_AmbientStrength", 0.35f);
            material.SetFloat("_BandSoftness", 0.08f);
            material.SetFloat("_SpecularThreshold", Mathf.Lerp(0.9f, 0.65f, smoothness));
            material.SetFloat("_SpecularStrength", Mathf.Lerp(0.05f, 0.35f, smoothness));

            if (texture != null)
            {
                material.SetTexture("_BaseMap", texture);
                material.SetTextureScale("_BaseMap", tiling);
            }
            else
            {
                material.SetTexture("_BaseMap", null);
            }

            if (emissionColor.maxColorComponent > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emissionColor);
            }
            else
            {
                material.DisableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(material);

            return material;
        }

        private static GameObject FindOrCreateRoot(string name)
        {
            GameObject root = GameObject.Find(name);
            if (root == null)
                root = new GameObject(name);

            return root;
        }

        private static GameObject FindOrCreatePrimitive(Transform parent, string name, PrimitiveType primitiveType)
        {
            GameObject go = FindOrCreateObject(parent, name);

            if (go.GetComponent<MeshFilter>() == null || go.GetComponent<MeshRenderer>() == null)
            {
                Object.DestroyImmediate(go);
                go = GameObject.CreatePrimitive(primitiveType);
                go.name = name;
                go.transform.SetParent(parent, false);
            }

            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
                Object.DestroyImmediate(collider);

            return go;
        }

        private static GameObject FindOrCreateObject(Transform parent, string name)
        {
            Transform child = parent.Find(name);
            if (child != null)
                return child.gameObject;

            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }
    }
}
