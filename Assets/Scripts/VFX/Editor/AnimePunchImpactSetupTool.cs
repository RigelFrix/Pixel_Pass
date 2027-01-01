using System.Collections.Generic;
using System.IO;
using EtherealStar.DevGym;
using EtherealStar.Locomotion;
using EtherealStar.ScreenImpact;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace EtherealStar.Vfx.Editor
{
    /// <summary>
    /// Enforces deterministic Unity import settings for Anime Punch Impact's Blender 5.2 FBX meshes
    /// and crisp SDF / flow-normal / brush-streak PNG textures (linear, uncompressed, exact wrap modes).
    /// </summary>
    public sealed class AnimePunchImpactAssetPostprocessor : AssetPostprocessor
    {
        private const string MeshesPrefix = "Assets/VFX/AnimePunchImpact/Meshes/";
        private const string TexturesPrefix = "Assets/VFX/AnimePunchImpact/Textures/";

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(MeshesPrefix) || !assetPath.EndsWith(".fbx")) return;

            ModelImporter importer = (ModelImporter)assetImporter;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.isReadable = true;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.preserveHierarchy = false;
            importer.importBlendShapes = false;
            importer.importVisibility = false;
            importer.animationType = ModelImporterAnimationType.None;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(TexturesPrefix) || !assetPath.EndsWith(".png")) return;

            TextureImporter importer = (TextureImporter)assetImporter;
            bool isFlowTile = assetPath.EndsWith("T_AirDistortion_FlowNoise.png");
            bool isSwirlRepeatU = assetPath.EndsWith("T_AirSwirl_BrushStreaks.png");

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            if (isFlowTile)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
            }
            else if (isSwirlRepeatU)
            {
                importer.wrapModeU = TextureWrapMode.Repeat;
                importer.wrapModeV = TextureWrapMode.Clamp;
            }
            else
            {
                importer.wrapMode = TextureWrapMode.Clamp;
            }
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
        }
    }

    /// <summary>
    /// Authoring &amp; wiring tool for <c>VFX_AnimePunch_Impact.prefab</c> (Transparent Wind Screen-Space
    /// Refraction Type A + Translucent 360-deg Air Swirl Type B + Asymmetric Ink-Outlined Radial Shockwave
    /// Rings + Velocity Pierce Needles + Cel-Shaded Ground Dash Wake + Heavy Finisher Spikes).
    /// Wires a standalone preview trigger (<c>[2 / G]</c> Standard, <c>[Shift+2 / Shift+G]</c> Heavy)
    /// into <c>MovementGym.unity</c> without modifying player locomotion or existing combat hit drivers.
    /// </summary>
    [InitializeOnLoad]
    public static class AnimePunchImpactSetupTool
    {
        public const string RootDir = "Assets/VFX/AnimePunchImpact";
        public const string MeshesDir = RootDir + "/Meshes";
        public const string TexturesDir = RootDir + "/Textures";
        public const string ShadersDir = RootDir + "/Shaders";
        public const string MaterialsDir = RootDir + "/Materials";
        public const string PrefabsDir = RootDir + "/Prefabs";

        public const string AirSwirlMeshPath = MeshesDir + "/SM_AnimePunch_AirSwirl.fbx";
        public const string RingDiscMeshPath = MeshesDir + "/SM_AnimePunch_RingDisc.fbx";
        public const string GroundWakeMeshPath = MeshesDir + "/SM_AnimePunch_GroundWakeQuad.fbx";

        public const string FlowNoiseTexPath = TexturesDir + "/T_AirDistortion_FlowNoise.png";
        public const string AirSwirlTexPath = TexturesDir + "/T_AirSwirl_BrushStreaks.png";
        public const string RadialRingTexPath = TexturesDir + "/T_RadialRing_AsymBrush.png";
        public const string PierceNeedleTexPath = TexturesDir + "/T_PierceNeedle_Mask.png";
        public const string GroundWakeTexPath = TexturesDir + "/T_GroundWake_CelSweep.png";

        public const string AirDistortionShaderName = "Stylized/Anime Air Distortion";
        public const string CelRingOutlineShaderName = "Stylized/Anime Cel Ring Outline";
        public const string AirSwirlRibbonShaderName = "Stylized/Anime Air Swirl Ribbon";

        public const string PrefabPath = PrefabsDir + "/VFX_AnimePunch_Impact.prefab";
        public const string RpAssetPath = "Assets/Settings/PC_RPAsset.asset";
        public const string OptionalImpactPresetPath = "Assets/Scripts/ScreenImpact/Presets/HitImpact_AnimePunch.asset";
        public const string MovementGymScenePath = "Assets/Scenes/MovementGym.unity";
        public const string PreviewHostObjectName = "AnimePunchImpactPreview";

        private const string SetupMarkerPath = RootDir + "/.anime-punch-impact-v1";
        private const string SessionKey = "AnimePunchImpactSetupTool.V1b";

        public static readonly string[] RequiredMeshPaths =
        {
            AirSwirlMeshPath,
            RingDiscMeshPath,
            GroundWakeMeshPath,
        };

        public static readonly string[] RequiredTexturePaths =
        {
            FlowNoiseTexPath,
            AirSwirlTexPath,
            RadialRingTexPath,
            PierceNeedleTexPath,
            GroundWakeTexPath,
        };

        public static readonly string[] RequiredShaderNames =
        {
            AirDistortionShaderName,
            CelRingOutlineShaderName,
            AirSwirlRibbonShaderName,
        };

        static AnimePunchImpactSetupTool()
        {
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorApplication.delayCall += TryAutoSetupOnce;
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }
            if (!scene.IsValid() || scene.path != MovementGymScenePath)
            {
                return;
            }
            EditorApplication.delayCall += TryAutoSetupOnce;
        }

        private static void TryAutoSetupOnce()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            bool assetsReady = File.Exists(SetupMarkerPath) && prefab != null;
            if (assetsReady)
            {
                EnsureActiveMovementGymWired(prefab);
                SessionState.SetBool(SessionKey, true);
                return;
            }

            if (SessionState.GetBool(SessionKey, false))
            {
                return;
            }

            SetupAnimePunchImpact(interactive: false);
            SessionState.SetBool(SessionKey, true);
        }

        private static void EnsureActiveMovementGymWired(GameObject prefab)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || activeScene.path != MovementGymScenePath)
            {
                return;
            }

            if (IsMovementGymWired(activeScene))
            {
                return;
            }

            WireMovementGymPreview(prefab, interactive: false);
        }

        private static bool IsMovementGymWired(Scene gymScene)
        {
            bool hasTrigger = false;
            bool hasRunner = false;
            GameObject[] roots = gymScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (!hasTrigger && roots[i].GetComponentInChildren<AnimePunchImpactGymTrigger>(true) != null)
                {
                    hasTrigger = true;
                }
                if (!hasRunner && roots[i].GetComponentInChildren<AnimePunchImpactRunner>(true) != null)
                {
                    hasRunner = true;
                }
                if (hasTrigger && hasRunner)
                {
                    return true;
                }
            }
            return false;
        }

        [MenuItem("Tools/Ethereal Star/VFX/Setup Anime Punch Impact VFX")]
        public static void MenuSetupAnimePunchImpact()
        {
            SetupAnimePunchImpact(interactive: true);
        }

        public static void SetupAnimePunchImpact(bool interactive)
        {
            EnsureFolder(MeshesDir);
            EnsureFolder(TexturesDir);
            EnsureFolder(ShadersDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(PrefabsDir);

            EnsureUrpOpaqueTextureConfigured();
            EnsureAssetImports();
            MaterialSet mats = BuildMaterials();
            MeshSet meshes = LoadMeshes();
            GameObject prefab = BuildPrefab(mats, meshes);

            WireMovementGymPreview(prefab, interactive);

            File.WriteAllText(SetupMarkerPath, "anime-punch-impact-v1\n");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[AnimePunchImpactSetupTool] VFX_AnimePunch_Impact ready (URP full-res Opaque Texture, Type A refraction + thermal haze, Type B 360 swirl, asymmetric ink-outlined radial rings, pierce needles, cel ground wake, MovementGym [2/G] preview wired).");
        }

        private static void EnsureUrpOpaqueTextureConfigured()
        {
            UniversalRenderPipelineAsset rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(RpAssetPath);
            if (rp == null) return;

            SerializedObject so = new(rp);
            SerializedProperty reqOpaque = so.FindProperty("m_RequireOpaqueTexture");
            SerializedProperty downsampling = so.FindProperty("m_OpaqueDownsampling");
            bool changed = false;

            if (reqOpaque != null && reqOpaque.intValue != 1)
            {
                reqOpaque.intValue = 1;
                changed = true;
            }
            if (downsampling != null && downsampling.intValue != 0)
            {
                downsampling.intValue = 0; // Full-res crisp background grid refraction
                changed = true;
            }

            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rp);
            }
        }

        private static void EnsureAssetImports()
        {
            for (int i = 0; i < RequiredTexturePaths.Length; i++)
            {
                if (File.Exists(RequiredTexturePaths[i]))
                {
                    AssetDatabase.ImportAsset(RequiredTexturePaths[i], ImportAssetOptions.ForceUpdate);
                }
            }
            for (int i = 0; i < RequiredMeshPaths.Length; i++)
            {
                if (File.Exists(RequiredMeshPaths[i]))
                {
                    AssetDatabase.ImportAsset(RequiredMeshPaths[i], ImportAssetOptions.ForceUpdate);
                }
            }
        }

        private struct MeshSet
        {
            public Mesh AirSwirl;
            public Mesh RingDisc;
            public Mesh GroundWake;
        }

        private static MeshSet LoadMeshes()
        {
            return new MeshSet
            {
                AirSwirl = LoadFirstMesh(AirSwirlMeshPath),
                RingDisc = LoadFirstMesh(RingDiscMeshPath),
                GroundWake = LoadFirstMesh(GroundWakeMeshPath),
            };
        }

        private static Mesh LoadFirstMesh(string assetPath)
        {
            Mesh direct = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (direct != null) return direct;

            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Mesh m) return m;
            }
            return null;
        }

        private struct MaterialSet
        {
            public Material AirRefraction;
            public Material ThermalHaze;
            public Material AirSwirl;
            public Material RadialRing;
            public Material PierceNeedles;
            public Material AirPressureStreaks;
            public Material HeavySpikes;
            public Material GroundCelWake;
        }

        private static MaterialSet BuildMaterials()
        {
            Shader distortionShader = Shader.Find(AirDistortionShaderName);
            Shader celRingShader = Shader.Find(CelRingOutlineShaderName);
            Shader airSwirlShader = Shader.Find(AirSwirlRibbonShaderName);

            Texture2D flowTex = AssetDatabase.LoadAssetAtPath<Texture2D>(FlowNoiseTexPath);
            Texture2D swirlTex = AssetDatabase.LoadAssetAtPath<Texture2D>(AirSwirlTexPath);
            Texture2D ringTex = AssetDatabase.LoadAssetAtPath<Texture2D>(RadialRingTexPath);
            Texture2D needleTex = AssetDatabase.LoadAssetAtPath<Texture2D>(PierceNeedleTexPath);
            Texture2D wakeTex = AssetDatabase.LoadAssetAtPath<Texture2D>(GroundWakeTexPath);

            MaterialSet set = default;

            // 1. Type A Radial Screen-Space Refraction Shockwave (Queue = Transparent+10)
            set.AirRefraction = CreateOrUpdateMaterial(MaterialsDir + "/M_AnimePunch_AirRefraction.mat", distortionShader, 3010);
            if (set.AirRefraction != null)
            {
                set.AirRefraction.SetTexture("_FlowTex", flowTex);
                set.AirRefraction.SetFloat("_Mode", 0f);
                set.AirRefraction.SetFloat("_DistortionStrength", 0.056f);
                set.AirRefraction.SetFloat("_DefaultRadius", 0.55f);
                set.AirRefraction.SetFloat("_DefaultThickness", 0.16f);
                set.AirRefraction.SetColor("_AirRimColor", new Color(0.96f, 0.99f, 1.0f, 1f));
                set.AirRefraction.SetFloat("_AirRimIntensity", 0.06f);
                set.AirRefraction.SetFloat("_MistAlpha", 0f);
                set.AirRefraction.SetVector("_TileUV", new Vector4(1.4f, 1.4f, 0f, 0f));
                set.AirRefraction.SetVector("_ScrollSpeed", new Vector4(0.08f, -0.6f, 0f, 0f));
                set.AirRefraction.SetFloat("_ChromaticSplit", 0.14f);
            }

            // 2. Type A Rising Thermal Air Haze (Queue = Transparent+12)
            set.ThermalHaze = CreateOrUpdateMaterial(MaterialsDir + "/M_AnimePunch_ThermalHaze.mat", distortionShader, 3012);
            if (set.ThermalHaze != null)
            {
                set.ThermalHaze.SetTexture("_FlowTex", flowTex);
                set.ThermalHaze.SetFloat("_Mode", 1f);
                set.ThermalHaze.SetFloat("_DistortionStrength", 0.026f);
                set.ThermalHaze.SetColor("_AirRimColor", new Color(0.95f, 0.97f, 1.0f, 1f));
                set.ThermalHaze.SetFloat("_AirRimIntensity", 0f);
                set.ThermalHaze.SetFloat("_MistAlpha", 0.095f);
                set.ThermalHaze.SetVector("_TileUV", new Vector4(1.7f, 1.9f, 0f, 0f));
                set.ThermalHaze.SetVector("_ScrollSpeed", new Vector4(0.14f, -1.95f, 0f, 0f));
                set.ThermalHaze.SetFloat("_ChromaticSplit", 0.05f);
            }

            // 3. Type B Translucent 360-deg Sweeping Air Swirl (Queue = Transparent+45 — sits crisp over Type A warp!)
            set.AirSwirl = CreateOrUpdateMaterial(MaterialsDir + "/M_AnimePunch_AirSwirl.mat", airSwirlShader, 3045);
            if (set.AirSwirl != null)
            {
                set.AirSwirl.SetTexture("_MainTex", swirlTex);
                set.AirSwirl.SetFloat("_Mode", 0f);
                set.AirSwirl.SetColor("_CoreColor", new Color(1.0f, 1.0f, 1.0f, 1f));
                set.AirSwirl.SetColor("_EdgeColor", new Color(0.84f, 0.88f, 0.94f, 1f));
                set.AirSwirl.SetFloat("_Opacity", 0.30f);
                set.AirSwirl.SetFloat("_InkOutlineBlend", 0f);
                set.AirSwirl.SetVector("_TileUV", new Vector4(3.5f, 1.0f, 0f, 0f));
                set.AirSwirl.SetFloat("_ScrollSpeed", 3.4f);
                set.AirSwirl.SetFloat("_FresnelPower", 0.85f);
                set.AirSwirl.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                set.AirSwirl.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            }

            // 4. Outlined Asymmetric Radial Shockwave Rings (Queue = Transparent+50)
            set.RadialRing = CreateOrUpdateMaterial(MaterialsDir + "/M_AnimePunch_RadialRing.mat", celRingShader, 3050);
            if (set.RadialRing != null)
            {
                set.RadialRing.SetTexture("_MainTex", ringTex);
                set.RadialRing.SetFloat("_Mode", 0f);
                set.RadialRing.SetColor("_CoreColor", new Color(1.0f, 1.0f, 1.0f, 1f));
                set.RadialRing.SetColor("_OutlineColor", new Color(0.03f, 0.035f, 0.05f, 1f));
                set.RadialRing.SetFloat("_OutlineWidth", 0.135f);
                set.RadialRing.SetFloat("_MinPixelOutline", 1.75f);
                set.RadialRing.SetFloat("_InnerAccentStrength", 0.62f);
            }

            // 5. Punch Pierce Needles (Crisp cel white core with subtle black ink contour, Queue = Transparent+52)
            set.PierceNeedles = CreateOrUpdateMaterial(MaterialsDir + "/M_AnimePunch_PierceNeedles.mat", airSwirlShader, 3052);
            if (set.PierceNeedles != null)
            {
                set.PierceNeedles.SetTexture("_MainTex", needleTex);
                set.PierceNeedles.SetFloat("_Mode", 1f);
                set.PierceNeedles.SetColor("_CoreColor", new Color(1.15f, 1.15f, 1.15f, 1f));
                set.PierceNeedles.SetColor("_EdgeColor", new Color(0.05f, 0.055f, 0.075f, 1f));
                set.PierceNeedles.SetFloat("_Opacity", 0.88f);
                set.PierceNeedles.SetFloat("_InkOutlineBlend", 0.65f);
                set.PierceNeedles.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                set.PierceNeedles.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            }

            // 6. Translucent Radial Air-Pressure Streaks (alpha ~0.35 per spec, Queue = Transparent+48)
            set.AirPressureStreaks = CreateOrUpdateMaterial(MaterialsDir + "/M_AnimePunch_AirPressureStreaks.mat", airSwirlShader, 3048);
            if (set.AirPressureStreaks != null)
            {
                set.AirPressureStreaks.SetTexture("_MainTex", needleTex);
                set.AirPressureStreaks.SetFloat("_Mode", 1f);
                set.AirPressureStreaks.SetColor("_CoreColor", new Color(0.96f, 0.98f, 1.0f, 1f));
                set.AirPressureStreaks.SetColor("_EdgeColor", new Color(0.85f, 0.90f, 0.96f, 1f));
                set.AirPressureStreaks.SetFloat("_Opacity", 0.36f);
                set.AirPressureStreaks.SetFloat("_InkOutlineBlend", 0f);
                set.AirPressureStreaks.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                set.AirPressureStreaks.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            }

            // 7. Heavy Finisher Black-Ink & HDR Orange-White Impact Spikes (Queue = Transparent+55)
            set.HeavySpikes = CreateOrUpdateMaterial(MaterialsDir + "/M_AnimePunch_HeavySpikes.mat", airSwirlShader, 3055);
            if (set.HeavySpikes != null)
            {
                set.HeavySpikes.SetTexture("_MainTex", needleTex);
                set.HeavySpikes.SetFloat("_Mode", 1f);
                set.HeavySpikes.SetColor("_CoreColor", new Color(2.45f, 1.38f, 0.62f, 1f));
                set.HeavySpikes.SetColor("_EdgeColor", new Color(0.03f, 0.03f, 0.04f, 1f));
                set.HeavySpikes.SetFloat("_Opacity", 0.95f);
                set.HeavySpikes.SetFloat("_InkOutlineBlend", 0.88f);
                set.HeavySpikes.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                set.HeavySpikes.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            }

            // 8. Ground-Aligned Cel-Shaded Dash Wake (Flat pure white fill + 2px black contour, Queue = Transparent+42)
            set.GroundCelWake = CreateOrUpdateMaterial(MaterialsDir + "/M_AnimePunch_GroundCelWake.mat", celRingShader, 3042);
            if (set.GroundCelWake != null)
            {
                set.GroundCelWake.SetTexture("_MainTex", wakeTex);
                set.GroundCelWake.SetFloat("_Mode", 1f);
                set.GroundCelWake.SetColor("_CoreColor", new Color(1.0f, 1.0f, 1.0f, 1f));
                set.GroundCelWake.SetColor("_OutlineColor", new Color(0.03f, 0.035f, 0.05f, 1f));
                set.GroundCelWake.SetFloat("_OutlineWidth", 0.095f);
                set.GroundCelWake.SetFloat("_MinPixelOutline", 2.0f);
            }

            return set;
        }

        private static Material CreateOrUpdateMaterial(string assetPath, Shader shader, int renderQueue)
        {
            if (shader == null) return null;
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            mat.renderQueue = renderQueue;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildPrefab(MaterialSet mats, MeshSet meshes)
        {
            GameObject root = new("VFX_AnimePunch_Impact");
            try
            {
                BuildShockwaveRefractionLayer(root.transform, mats.AirRefraction);
                BuildThermalHazeLayer(root.transform, mats.ThermalHaze);
                BuildAirSwirlLayer(root.transform, mats.AirSwirl, meshes.AirSwirl);
                BuildRadialRingsLayer(root.transform, mats.RadialRing, meshes.RingDisc);
                BuildPierceNeedlesLayer(root.transform, mats.PierceNeedles);
                BuildAirPressureStreaksLayer(root.transform, mats.AirPressureStreaks);
                BuildHeavySpikesLayer(root.transform, mats.HeavySpikes);
                BuildGroundCelWakeLayer(root.transform, mats.GroundCelWake, meshes.GroundWake);

                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // Layer 1: Type A Radial Screen-Space Refraction Shockwave (4m -> 12m EaseOutExpo over 0.24s)
        private static void BuildShockwaveRefractionLayer(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateWorldPs(parent, AnimePunchImpactRunner.NodeShockwaveRefraction, out ParticleSystemRenderer psr);
            var main = ps.main;
            main.duration = 0.28f;
            main.startLifetime = 0.24f;
            main.startSpeed = 0f;
            main.startSize = 12.0f;
            main.startColor = Color.white;
            main.maxParticles = 4;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 1) });

            var shape = ps.shape;
            shape.enabled = false;

            // EaseOutExpo scale 4m -> 12m (0.33 -> 1.0 of startSize=12m)
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, EaseOutExpoCurve(0.34f, 1.0f));

            // Custom1.x = radial wave progress 0.05 -> 0.96, Custom1.y = thickness 0.24 -> 0.06, Custom1.z = amp 1.0 -> 0.0
            ConfigureCustom1(
                ps,
                xCurve: EaseOutExpoCurve(0.05f, 0.96f),
                yCurve: MakeCurve((0f, 0.24f), (0.35f, 0.16f), (1f, 0.06f)),
                zCurve: MakeCurve((0f, 1.0f), (0.18f, 0.92f), (0.65f, 0.38f), (1f, 0.0f)));

            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.sortingFudge = 4f; // Draw slightly behind rings/swirl
            SetStandardCustom1Streams(psr);
        }

        // Layer 2: Type A Rising Thermal Air Haze (t = +0.03s..0.48s)
        private static void BuildThermalHazeLayer(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateWorldPs(parent, AnimePunchImpactRunner.NodeThermalHaze, out ParticleSystemRenderer psr);
            var main = ps.main;
            main.duration = 0.55f;
            main.startDelay = 0.03f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.38f, 0.48f);
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(1.6f, 2.2f);
            main.startSizeY = new ParticleSystem.MinMaxCurve(2.6f, 3.6f);
            main.startSizeZ = 1f;
            main.startColor = Color.white;
            main.maxParticles = 6;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.00f, 1),
                new ParticleSystem.Burst(0.06f, 1),
            });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.28f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0f);
            vel.y = new ParticleSystem.MinMaxCurve(1.75f);
            vel.z = new ParticleSystem.MinMaxCurve(0f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0f, 0.65f), (0.4f, 1.0f), (1f, 1.25f)));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeInHoldOutGradient(0.12f, 0.55f);

            ConfigureCustom1(
                ps,
                xCurve: MakeCurve((0f, 0.5f), (1f, 0.5f)),
                yCurve: MakeCurve((0f, 0.2f), (1f, 0.2f)),
                zCurve: MakeCurve((0f, 0.85f), (0.5f, 0.72f), (1f, 0.0f)));

            psr.renderMode = ParticleSystemRenderMode.VerticalBillboard;
            psr.sharedMaterial = mat;
            psr.sortingFudge = 2f;
            SetStandardCustom1Streams(psr);
        }

        // Layer 3: Type B Translucent 360-deg Sweeping Air Swirl (Plate 1 00:05.51-00:05.67)
        private static void BuildAirSwirlLayer(Transform parent, Material mat, Mesh swirlMesh)
        {
            ParticleSystem ps = CreateWorldPs(parent, AnimePunchImpactRunner.NodeAirSwirl, out ParticleSystemRenderer psr);
            var main = ps.main;
            main.duration = 0.45f;
            main.startDelay = 0.02f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.34f, 0.42f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(1.85f, 2.35f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(-0.14f, 0.14f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
            main.startColor = Color.white;
            main.maxParticles = 6;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.00f, 1),
                new ParticleSystem.Burst(0.045f, 1),
            });

            var shape = ps.shape;
            shape.enabled = false;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, EaseOutExpoCurve(0.42f, 1.25f));

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.separateAxes = true;
            rot.x = new ParticleSystem.MinMaxCurve(0f);
            rot.y = new ParticleSystem.MinMaxCurve(4.8f); // Fast 360-deg air sweep around character
            rot.z = new ParticleSystem.MinMaxCurve(0f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeInHoldOutGradient(0.08f, 0.62f);

            ConfigureCustom1(
                ps,
                xCurve: MakeCurve((0f, 1f), (1f, 1f)),
                yCurve: MakeCurve((0f, 0.04f), (0.35f, 0.22f), (0.72f, 0.64f), (1f, 0.98f)),
                zCurve: MakeCurve((0f, 1f), (1f, 1f)));

            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = swirlMesh;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.sharedMaterial = mat;
            SetNormalCustom1Streams(psr);
        }

        // Layer 4: Staggered Concentric Ink-Outlined Asymmetric Radial Shockwave Rings (Plate 2)
        private static void BuildRadialRingsLayer(Transform parent, Material mat, Mesh ringMesh)
        {
            ParticleSystem ps = CreateWorldPs(parent, AnimePunchImpactRunner.NodeRadialRings, out ParticleSystemRenderer psr);
            var main = ps.main;
            main.duration = 0.40f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.24f, 0.34f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.2f); // Slight forward drift along punch +Z
            main.startSize = new ParticleSystem.MinMaxCurve(3.15f, 3.95f);
            main.startRotation3D = true;
            // Exact +-8 deg random pitch/yaw jitter from Plate 2 so rapid flurries never stack into a stiff tube!
            float jitterRad = 8f * Mathf.Deg2Rad;
            main.startRotationX = new ParticleSystem.MinMaxCurve(-jitterRad, jitterRad);
            main.startRotationY = new ParticleSystem.MinMaxCurve(-jitterRad, jitterRad);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.maxParticles = 8;

            var em = ps.emission;
            em.rateOverTime = 0f;
            // 3 tightly staggered concentric rings (t = 0.00s, +0.03s, +0.06s) per Plate 2 & 3!
            em.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.00f, 1),
                new ParticleSystem.Burst(0.03f, 1),
                new ParticleSystem.Burst(0.06f, 1),
            });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 3f;
            shape.radius = 0.05f;

            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = new ParticleSystem.MinMaxCurve(5.5f);

            // EaseOutExpo snap expansion 0.45m -> 3.8m
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, EaseOutExpoCurve(0.14f, 1.0f));

            // Custom1.y erodes thick white bands down to hair-thin broken ink arcs (Plate 2 14.85s -> 15.18s)
            ConfigureCustom1(
                ps,
                xCurve: MakeCurve((0f, 1f), (1f, 1f)),
                yCurve: MakeCurve((0f, 0.02f), (0.22f, 0.14f), (0.62f, 0.56f), (0.88f, 0.86f), (1f, 1.0f)),
                zCurve: MakeCurve((0f, 1.15f), (0.5f, 1.0f), (1f, 0.72f)));

            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = ringMesh;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.sharedMaterial = mat;
            SetStandardCustom1Streams(psr);
        }

        // Layer 5A: Crisp Cel-White / Ink Punch Pierce Needles firing along punch +Z (Plate 2 [B])
        private static void BuildPierceNeedlesLayer(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateWorldPs(parent, AnimePunchImpactRunner.NodePierceNeedles, out ParticleSystemRenderer psr);
            var main = ps.main;
            main.duration = 0.22f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.19f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(18.0f, 30.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
            main.startColor = Color.white;
            main.maxParticles = 24;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 10) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 26f;
            shape.radius = 0.22f;

            // Heavy linear drag (6.2) so needles snap outward during hit-stop and brake cleanly!
            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = new ParticleSystem.MinMaxCurve(6.2f);
            lim.multiplyDragByParticleVelocity = false;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeInHoldOutGradient(0.04f, 0.55f);

            ConfigureCustom1(
                ps,
                xCurve: MakeCurve((0f, 1f), (1f, 1f)),
                yCurve: MakeCurve((0f, 0.0f), (0.45f, 0.25f), (1f, 0.96f)),
                zCurve: MakeCurve((0f, 1f), (1f, 1f)));

            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.09f;
            psr.lengthScale = 3.6f;
            psr.sharedMaterial = mat;
            SetNormalCustom1Streams(psr);
        }

        // Layer 5B: Translucent Radial Air-Pressure Lines (alpha ~0.35, perpendicular hemisphere)
        private static void BuildAirPressureStreaksLayer(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateWorldPs(parent, AnimePunchImpactRunner.NodeAirPressureLines, out ParticleSystemRenderer psr);
            var main = ps.main;
            main.duration = 0.26f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.15f, 0.24f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(12.0f, 22.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.30f);
            main.startColor = Color.white;
            main.maxParticles = 24;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 14) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.28f;

            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = new ParticleSystem.MinMaxCurve(5.8f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeInHoldOutGradient(0.05f, 0.45f);

            ConfigureCustom1(
                ps,
                xCurve: MakeCurve((0f, 1f), (1f, 1f)),
                yCurve: MakeCurve((0f, 0.0f), (0.5f, 0.35f), (1f, 0.98f)),
                zCurve: MakeCurve((0f, 1f), (1f, 1f)));

            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.08f;
            psr.lengthScale = 3.2f;
            psr.sharedMaterial = mat;
            SetNormalCustom1Streams(psr);
        }

        // Layer 6: Heavy Finisher Explosive Black-Ink & HDR Orange-White 360-deg Impact Spikes (00:09-00:14)
        private static void BuildHeavySpikesLayer(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateWorldPs(parent, AnimePunchImpactRunner.NodeHeavySpikes, out ParticleSystemRenderer psr);
            var main = ps.main;
            main.duration = 0.30f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, 0.26f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(16.0f, 32.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.44f);
            main.startColor = Color.white;
            main.maxParticles = 30;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 18) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.16f;

            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.drag = new ParticleSystem.MinMaxCurve(6.6f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = FadeInHoldOutGradient(0.03f, 0.52f);

            ConfigureCustom1(
                ps,
                xCurve: MakeCurve((0f, 1f), (1f, 1f)),
                yCurve: MakeCurve((0f, 0.0f), (0.38f, 0.22f), (1f, 0.98f)),
                zCurve: MakeCurve((0f, 1f), (1f, 1f)));

            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.velocityScale = 0.10f;
            psr.lengthScale = 4.4f;
            psr.sharedMaterial = mat;
            SetNormalCustom1Streams(psr);
        }

        // Layer 7: Ground-Aligned Cel-Shaded Dash Wake (Flat pure white fill + crisp black ink contour, 0.35s-0.46s)
        private static void BuildGroundCelWakeLayer(Transform parent, Material mat, Mesh wakeMesh)
        {
            ParticleSystem ps = CreateWorldPs(parent, AnimePunchImpactRunner.NodeGroundCelWake, out ParticleSystemRenderer psr);
            var main = ps.main;
            main.duration = 0.48f;
            main.startLifetime = 0.44f;
            main.startSpeed = 0f;
            main.startSize = 1.0f;
            main.startColor = Color.white;
            main.maxParticles = 4;

            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 1) });

            var shape = ps.shape;
            shape.enabled = false;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, EaseOutExpoCurve(0.84f, 1.06f));

            // Custom1.x = fast forward unzip 0.25 -> 1.0 in first 0.08s;
            // Custom1.y = holds crisp through impact frames (0.00..0.34), then tail-to-tip stepped cel dissolve!
            ConfigureCustom1(
                ps,
                xCurve: MakeCurve((0f, 0.25f), (0.16f, 1.0f), (1f, 1.0f)),
                yCurve: MakeCurve((0f, 0.0f), (0.34f, 0.02f), (0.68f, 0.48f), (1f, 1.02f)),
                zCurve: MakeCurve((0f, 1.0f), (1f, 1.0f)));

            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = wakeMesh;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.sharedMaterial = mat;
            SetStandardCustom1Streams(psr);
        }

        private static ParticleSystem CreateWorldPs(Transform parent, string name, out ParticleSystemRenderer psr)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            psr = go.GetComponent<ParticleSystemRenderer>();

            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.stopAction = ParticleSystemStopAction.None;

            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.allowRoll = true;
            return ps;
        }

        private static void ConfigureCustom1(
            ParticleSystem ps,
            AnimationCurve xCurve,
            AnimationCurve yCurve,
            AnimationCurve zCurve)
        {
            var custom = ps.customData;
            custom.enabled = true;
            custom.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
            custom.SetVectorComponentCount(ParticleSystemCustomData.Custom1, 4);
            custom.SetVector(ParticleSystemCustomData.Custom1, 0, new ParticleSystem.MinMaxCurve(1f, xCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 1, new ParticleSystem.MinMaxCurve(1f, yCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 2, new ParticleSystem.MinMaxCurve(1f, zCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 3, new ParticleSystem.MinMaxCurve(0f, 1f));
        }

        private static void SetStandardCustom1Streams(ParticleSystemRenderer psr)
        {
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.Custom1XYZW,
            });
        }

        private static void SetNormalCustom1Streams(ParticleSystemRenderer psr)
        {
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.Custom1XYZW,
            });
        }

        private static AnimationCurve EaseOutExpoCurve(float startVal, float endVal)
        {
            const int samples = 8;
            Keyframe[] keys = new Keyframe[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)(samples - 1);
                float ease = i == samples - 1 ? 1f : (1f - Mathf.Pow(2f, -8.5f * t));
                keys[i] = new Keyframe(t, Mathf.Lerp(startVal, endVal, ease));
            }
            AnimationCurve curve = new(keys);
            for (int i = 0; i < keys.Length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Auto);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Auto);
            }
            return curve;
        }

        private static AnimationCurve MakeCurve(params (float t, float v)[] pts)
        {
            Keyframe[] keys = new Keyframe[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                keys[i] = new Keyframe(pts[i].t, pts[i].v);
            }
            AnimationCurve curve = new(keys);
            for (int i = 0; i < keys.Length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
            }
            return curve;
        }

        private static Gradient FadeInHoldOutGradient(float fadeInEnd, float fadeOutStart)
        {
            Gradient g = new();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, Mathf.Clamp(fadeInEnd, 0.01f, 0.35f)),
                    new GradientAlphaKey(1f, Mathf.Clamp(fadeOutStart, 0.40f, 0.90f)),
                    new GradientAlphaKey(0f, 1f),
                });
            return g;
        }

        private static void WireMovementGymPreview(GameObject prefab, bool interactive)
        {
            if (prefab == null || !File.Exists(MovementGymScenePath)) return;

            Scene active = SceneManager.GetActiveScene();
            bool alreadyOpen = active.IsValid() && active.path == MovementGymScenePath;

            if (!alreadyOpen && active.isDirty && !interactive)
            {
                Debug.LogWarning("[AnimePunchImpactSetupTool] Active scene has unsaved edits; run Tools -> Ethereal Star -> VFX -> Setup Anime Punch Impact VFX manually to wire MovementGym.");
                return;
            }
            if (!alreadyOpen && active.isDirty && interactive && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            string prevScenePath = active.IsValid() ? active.path : null;
            Scene scene = alreadyOpen
                ? active
                : EditorSceneManager.OpenScene(MovementGymScenePath, OpenSceneMode.Single);

            try
            {
                GameObject host = FindRootOrChild(scene, PreviewHostObjectName);
                if (host == null)
                {
                    host = new GameObject(PreviewHostObjectName);
                    SceneManager.MoveGameObjectToScene(host, scene);
                }

                ScreenImpactPreset impactPreset = AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(OptionalImpactPresetPath);
                AnimePunchImpactRunner runner = host.GetComponent<AnimePunchImpactRunner>() ?? host.AddComponent<AnimePunchImpactRunner>();
                runner.Configure(prefab, impactPreset);

                CharacterLocomotionController loco = FindPlayerLocomotion(scene);
                AnimePunchImpactGymTrigger trigger = host.GetComponent<AnimePunchImpactGymTrigger>() ?? host.AddComponent<AnimePunchImpactGymTrigger>();
                trigger.Configure(runner, loco);

                EditorUtility.SetDirty(runner);
                EditorUtility.SetDirty(trigger);
                EditorUtility.SetDirty(host);
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
            finally
            {
                if (!alreadyOpen && !string.IsNullOrEmpty(prevScenePath) && prevScenePath != MovementGymScenePath && File.Exists(prevScenePath))
                {
                    EditorSceneManager.OpenScene(prevScenePath, OpenSceneMode.Single);
                }
            }
        }

        private static GameObject FindRootOrChild(Scene scene, string objectName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == objectName) return roots[i];
                Transform t = roots[i].transform.Find(objectName);
                if (t != null) return t.gameObject;
            }
            return null;
        }

        private static CharacterLocomotionController FindPlayerLocomotion(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                CharacterLocomotionController loco = roots[i].GetComponentInChildren<CharacterLocomotionController>(true);
                if (loco != null) return loco;
            }
            return null;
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
