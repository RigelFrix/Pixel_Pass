using System.Collections.Generic;
using System.IO;
using EtherealStar.DevGym;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace EtherealStar.Vfx.Editor
{
    /// <summary>
    /// Enforces deterministic Unity import settings for Move 1 Blender 5.2 FBXs and
    /// 1024x1024 authored 2D flipbook / streak / fracture PNGs.
    /// </summary>
    public sealed class WindMove1AssetPostprocessor : AssetPostprocessor
    {
        private const string MeshesPrefix = "Assets/VFX/WindMove1/Meshes/";
        private const string TexturesPrefix = "Assets/VFX/WindMove1/Textures/";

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
            bool isTileXY = assetPath.EndsWith("T_WindStream_Tile.png");
            bool isRibbonU = assetPath.EndsWith("T_WindStreak_Ribbon.png");
            bool isDustOrMist = assetPath.EndsWith("T_DustPuff_Flipbook_4x4.png") ||
                                assetPath.EndsWith("T_LingeringMist_8x8.png");

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = isDustOrMist;
            if (isRibbonU)
            {
                importer.wrapModeU = TextureWrapMode.Repeat;
                importer.wrapModeV = TextureWrapMode.Clamp;
            }
            else
            {
                importer.wrapMode = isTileXY ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            }
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
        }
    }

    /// <summary>
    /// Authoring &amp; wiring tool for Move 1 (v8 — Coherent Multi-Track Volumetric White / Grey-White Wind Attack):
    ///   - Clean stylized White / Grey-White palette with live URP directional volumetric light scattering
    ///     (sunlit crisp white crests + cool translucent silver-grey shadowed bellies — reads unmistakably as wind on bright floors).
    ///   - Coherent 3-track 3D path-following ribbons (BroadGust volumetric cushion + Whitecap sunlit crest +
    ///     phase-offset Slipstream with 2Hz organic wobble) + ground-skimming foot SurfaceGust + soft CondensationMist wisps.
    ///   - Zero straight spark needles (curving world-space ParticleSystem.trails only), zero plasma orb, zero laser rod.
    ///   - Preserves flush Voronoi ground fracture web, 8 flush plates, velocity-stretched sheared ground dust, and Beat 4 aftermath.
    /// </summary>
    [InitializeOnLoad]
    public static class WindMove1SetupTool
    {
        public const uint GroundDecalRenderingLayerBit = 1u << 2; // TagManager m_RenderingLayers[2] = "Ground Decal"

        public const string RootDir = "Assets/VFX/WindMove1";
        public const string MeshesDir = RootDir + "/Meshes";
        public const string TexturesDir = RootDir + "/Textures";
        public const string ShadersDir = RootDir + "/Shaders";
        public const string MaterialsDir = RootDir + "/Materials";
        public const string PaletteVariantsDir = MaterialsDir + "/PaletteVariants";
        public const string PrefabsDir = RootDir + "/Prefabs";

        public const string Move1PrefabPath = PrefabsDir + "/VFX_WindMove1_Pierce.prefab";
        public const string ShockCollarPrefabPath = PrefabsDir + "/VFX_WindMove1_ShockCollar.prefab";
        public const string GroundFracturePrefabPath = PrefabsDir + "/VFX_WindMove1_GroundFracture.prefab";
        public const string RendererAssetPath = "Assets/Settings/PC_Renderer.asset";
        public const string MovementGymScenePath = "Assets/Scenes/MovementGym.unity";
        private const string GymFloorMatPath = "Assets/DevGym/Materials/Gym_Floor.mat";
        private const string SetupMarkerPath = RootDir + "/.move1-pierce-v10";
        private const string SessionKey = "WindMove1SetupTool.Move1Pierce.V10";

        private static bool pendingAutoSetup;
        private static bool isRunning;

        public static readonly string[] RequiredMeshPaths =
        {
            MeshesDir + "/SM_WindCard_XY.fbx",
            MeshesDir + "/SM_WindSlash_Core.fbx",
            MeshesDir + "/SM_WindImpact_AirSlug.fbx",
            MeshesDir + "/SM_WindGust_Cone.fbx",
            MeshesDir + "/SM_WindPath_BroadGust.fbx",
            MeshesDir + "/SM_WindPath_Whitecap.fbx",
            MeshesDir + "/SM_WindPath_Slipstream.fbx",
            MeshesDir + "/SM_VoronoiPlate_01.fbx",
            MeshesDir + "/SM_VoronoiPlate_02.fbx",
            MeshesDir + "/SM_VoronoiPlate_03.fbx",
            MeshesDir + "/SM_VoronoiPlate_04.fbx",
            MeshesDir + "/SM_Debris_RockA.fbx",
            MeshesDir + "/SM_Debris_RockB.fbx",
            MeshesDir + "/SM_Debris_Chip.fbx",
        };

        public static readonly string[] RequiredTexturePaths =
        {
            TexturesDir + "/T_WindShockRing_Flipbook_4x4.png",
            TexturesDir + "/T_WindSlashArch_Flipbook_4x4.png",
            TexturesDir + "/T_WindStreak_Ribbon.png",
            TexturesDir + "/T_LingeringMist_8x8.png",
            TexturesDir + "/T_DustPuff_Flipbook_4x4.png",
            TexturesDir + "/T_WindSlash_Mask.png",
            TexturesDir + "/T_WindStream_Tile.png",
            TexturesDir + "/T_GroundCrack_VoronoiCorridor.png",
            TexturesDir + "/T_ImpactStar_Cross.png",
        };

        public static readonly string[] RequiredShaderNames =
        {
            "Stylized/Wind 2D Flipbook",
            "Stylized/Wind Particle Mesh",
            "Stylized/Matte Dust Flipbook",
            "Stylized/Ground Crack Decal",
        };

        public static readonly string[] LimeRefMaterialPaths =
        {
            PaletteVariantsDir + "/M_WindMove1_TorsoRibbon_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_SurfaceGust_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_StrikeCompression2D_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_OriginArch2D_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_PathBroadGust_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_PathWhitecap_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_PathSlipstream_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_ShockRing2D_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_PressureGustCone_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_AirSlug_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_CurvingRibbon_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_WindTrail_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_WakeWisp2D_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_CondensationMist_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_FloatingMotes_LimeRef.mat",
            PaletteVariantsDir + "/M_WindMove1_LingeringMist_LimeRef.mat",
        };

        static WindMove1SetupTool()
        {
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            ScheduleAutoSetup();
        }

        public static void ScheduleAutoSetup()
        {
            if (pendingAutoSetup || isRunning) return;
            pendingAutoSetup = true;
            EditorApplication.update -= PollAutoSetup;
            EditorApplication.update += PollAutoSetup;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                ScheduleAutoSetup();
            }
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (!scene.IsValid() || scene.path != MovementGymScenePath)
            {
                return;
            }
            ScheduleAutoSetup();
        }

        public static bool IsSetupUpToDate()
        {
            if (!File.Exists(SetupMarkerPath)) return false;
            GameObject move1Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Move1PrefabPath);
            GameObject shockCollarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShockCollarPrefabPath);
            GameObject groundFracturePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GroundFracturePrefabPath);
            if (move1Prefab == null || shockCollarPrefab == null || groundFracturePrefab == null) return false;
            if (!HasConfiguredDecalFeature()) return false;

            Material surfaceMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsDir + "/M_WindMove1_SurfaceGust.mat");
            if (surfaceMat == null || surfaceMat.GetColor("_OuterColor").r < 0.70f) return false;
            return true;
        }

        private static void PollAutoSetup()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            EditorApplication.update -= PollAutoSetup;
            pendingAutoSetup = false;

            if (IsSetupUpToDate())
            {
                GameObject move1Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Move1PrefabPath);
                GameObject shockCollarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShockCollarPrefabPath);
                GameObject groundFracturePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GroundFracturePrefabPath);
                EnsureActiveMovementGymWired(move1Prefab, shockCollarPrefab, groundFracturePrefab);
                SessionState.SetBool(SessionKey, true);
                return;
            }

            SetupMove1Pierce(interactive: false, useLimeReferencePalette: false);
            SessionState.SetBool(SessionKey, true);
        }

        private static void EnsureActiveMovementGymWired(
            GameObject move1Prefab,
            GameObject shockCollarPrefab,
            GameObject groundFracturePrefab)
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

            WireMovementGymScene(move1Prefab, shockCollarPrefab, groundFracturePrefab, interactive: false);
        }

        private static bool IsMovementGymWired(Scene gymScene)
        {
            bool hasTrigger = false;
            bool hasRunnerWithPrefabs = false;
            bool hasFloorMesh = false;
            bool allFloorsTagged = true;

            GameObject[] roots = gymScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null) continue;

                if (!hasTrigger && root.GetComponentInChildren<WindMove1GymTrigger>(true) != null)
                {
                    hasTrigger = true;
                }

                if (!hasRunnerWithPrefabs)
                {
                    WindMove1Runner runner = root.GetComponentInChildren<WindMove1Runner>(true);
                    if (runner != null &&
                        runner.Move1Prefab != null &&
                        runner.ShockCollarPrefab != null &&
                        runner.GroundFracturePrefab != null)
                    {
                        hasRunnerWithPrefabs = true;
                    }
                }

                if (root.name == "GymEnvironment")
                {
                    MeshRenderer[] envRenderers = root.GetComponentsInChildren<MeshRenderer>(true);
                    for (int r = 0; r < envRenderers.Length; r++)
                    {
                        hasFloorMesh = true;
                        if ((envRenderers[r].renderingLayerMask & GroundDecalRenderingLayerBit) == 0u)
                        {
                            allFloorsTagged = false;
                            break;
                        }
                    }
                }
            }

            return hasTrigger && hasRunnerWithPrefabs && (!hasFloorMesh || allFloorsTagged);
        }

        [MenuItem("Tools/Ethereal Star/VFX/Setup Wind Move 1 (Piercing Thrust)")]
        public static void MenuSetupMove1Pierce()
        {
            SetupMove1Pierce(interactive: true, useLimeReferencePalette: false);
        }

        [MenuItem("Tools/Ethereal Star/VFX/Wind Move 1 Palette/Apply Volumetric White Grey-White (Game Default)")]
        public static void MenuApplyVolumetricWhitePalette()
        {
            SetupMove1Pierce(interactive: true, useLimeReferencePalette: false);
        }

        [MenuItem("Tools/Ethereal Star/VFX/Wind Move 1 Palette/Apply Lime-Green (Reference Video)")]
        public static void MenuApplyLimeGreenReferencePalette()
        {
            SetupMove1Pierce(interactive: true, useLimeReferencePalette: true);
        }

        public static void SetupMove1Pierce(bool interactive, bool useLimeReferencePalette = false)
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
                EnsureFolder(MaterialsDir);
                EnsureFolder(PaletteVariantsDir);
                EnsureFolder(PrefabsDir);

                CleanupObsoleteArtifacts();
                EnsureImportSettings();
                ConfigureDecalRendererFeature();

                MaterialSet defaultMats = BuildMaterials(out MaterialSet limeRefMats);
                MaterialSet activeMats = useLimeReferencePalette ? limeRefMats : defaultMats;

                GameObject piercePrefab = BuildMove1PiercePrefab(activeMats);
                GameObject collarPrefab = BuildShockCollarPrefab(activeMats);
                GameObject fracturePrefab = BuildGroundFracturePrefab(activeMats);

                WireMovementGymScene(piercePrefab, collarPrefab, fracturePrefab, interactive);

                File.WriteAllText(SetupMarkerPath, useLimeReferencePalette ? "move1-pierce-v10-limeref\n" : "move1-pierce-v10-purewhite-unified\n");
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                string paletteLabel = useLimeReferencePalette ? "Lime-Green Reference" : "Unified Pure Anime White / Neutral Silver";
                Debug.Log($"[WindMove1SetupTool] Move 1 v10 ready ({paletteLabel}): UV2-aligned Custom1.xyzw, inward Beat 1 intake, vertical aligned compression/shock rings, neutral white palette (zero dark blue), Voronoi fracture + subtle flying floor chunks + restrained skid scuffs.");
            }
            finally
            {
                isRunning = false;
            }
        }

        private static void CleanupObsoleteArtifacts()
        {
            string[] legacyFiles =
            {
                RootDir + "/.move1-pierce-v9",
                RootDir + "/.move1-pierce-v8",
                RootDir + "/.move1-pierce-v7",
                RootDir + "/.move1-pierce-v6",
                RootDir + "/.move1-pierce-v5",
                RootDir + "/.move1-pierce-v4",
                RootDir + "/.move1-pierce-v3",
                RootDir + "/.move1-pierce-v2",
                RootDir + "/.checkpoint-ab-v1",
            };
            for (int i = 0; i < legacyFiles.Length; i++)
                if (File.Exists(legacyFiles[i])) File.Delete(legacyFiles[i]);

            string[] obsoleteAssets =
            {
                PrefabsDir + "/VFX_WindMove1_GroundNode.prefab",
                PrefabsDir + "/VFX_WindMove1_ShockRing.prefab",
                MeshesDir + "/SM_GroundSlab_A.fbx",
                MeshesDir + "/SM_GroundSlab_B.fbx",
                MeshesDir + "/SM_WindPierce_Spiral.fbx",
                MeshesDir + "/SM_WindPierce_OuterVeil.fbx",
                MeshesDir + "/SM_WindPierce_Lance.fbx",
                MeshesDir + "/SM_WindPierce_Ring.fbx",
                MeshesDir + "/SM_WindImpact_OuterArch.fbx",
                MeshesDir + "/SM_WindImpact_ThickRing.fbx",
                MeshesDir + "/SM_WindImpact_JaggedBlades.fbx",
                MeshesDir + "/SM_WindImpact_CentralNeedle.fbx",
                TexturesDir + "/T_AnimeWindBlades.png",
                MaterialsDir + "/M_WindMove1_GroundSlab.mat",
                MaterialsDir + "/M_WindMove1_WindupSwirl.mat",
                MaterialsDir + "/M_WindMove1_WindupCoil.mat",
                MaterialsDir + "/M_WindMove1_OriginFlash.mat",
                MaterialsDir + "/M_WindMove1_PinpointGlint.mat",
                MaterialsDir + "/M_WindMove1_BurstCore2D.mat",
                MaterialsDir + "/M_WindMove1_ShockRingLipAdd.mat",
                MaterialsDir + "/M_WindMove1_PierceSpear.mat",
                MaterialsDir + "/M_WindMove1_WindStreak.mat",
                MaterialsDir + "/M_WindMove1_Sparks.mat",
                MaterialsDir + "/M_WindMove1_PierceRing.mat",
                MaterialsDir + "/M_WindMove1_OuterVeil.mat",
                MaterialsDir + "/M_WindMove1_PierceLance.mat",
                MaterialsDir + "/M_WindMove1_ShockCollar.mat",
                MaterialsDir + "/M_WindMove1_OuterArch.mat",
                MaterialsDir + "/M_WindMove1_ThickRing.mat",
                MaterialsDir + "/M_WindMove1_CentralNeedle.mat",
                MaterialsDir + "/M_WindMove1_JaggedBlades.mat",
                PaletteVariantsDir + "/M_WindMove1_WindupSwirl_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_WindupCoil_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_OriginFlash_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_PinpointGlint_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_BurstCore2D_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_ShockRingLipAdd_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_PierceSpear_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_WindStreak_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_Sparks_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_PierceRing_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_OuterVeil_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_PierceLance_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_ShockCollar_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_OuterArch_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_ThickRing_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_CentralNeedle_LimeRef.mat",
                PaletteVariantsDir + "/M_WindMove1_JaggedBlades_LimeRef.mat",
            };
            for (int i = 0; i < obsoleteAssets.Length; i++)
                if (AssetDatabase.LoadAssetAtPath<Object>(obsoleteAssets[i]) != null)
                    AssetDatabase.DeleteAsset(obsoleteAssets[i]);
        }

        #region 1. Importers

        public static void EnsureImportSettings()
        {
            for (int i = 0; i < RequiredMeshPaths.Length; i++)
            {
                string path = RequiredMeshPaths[i];
                if (!File.Exists(path)) continue;
                AssetImporter ai = AssetImporter.GetAtPath(path);
                if (ai is ModelImporter mi)
                {
                    bool dirty = mi.materialImportMode != ModelImporterMaterialImportMode.None ||
                                 mi.importAnimation || !mi.isReadable ||
                                 mi.meshCompression != ModelImporterMeshCompression.Off ||
                                 mi.animationType != ModelImporterAnimationType.None;
                    if (dirty)
                    {
                        mi.materialImportMode = ModelImporterMaterialImportMode.None;
                        mi.importAnimation = false;
                        mi.importCameras = false;
                        mi.importLights = false;
                        mi.isReadable = true;
                        mi.meshCompression = ModelImporterMeshCompression.Off;
                        mi.preserveHierarchy = false;
                        mi.importBlendShapes = false;
                        mi.importVisibility = false;
                        mi.animationType = ModelImporterAnimationType.None;
                        mi.SaveAndReimport();
                    }
                }
            }

            for (int i = 0; i < RequiredTexturePaths.Length; i++)
            {
                string path = RequiredTexturePaths[i];
                if (!File.Exists(path)) continue;
                AssetImporter ai = AssetImporter.GetAtPath(path);
                if (ai is TextureImporter ti)
                {
                    bool isTileXY = path.EndsWith("T_WindStream_Tile.png");
                    bool isRibbonU = path.EndsWith("T_WindStreak_Ribbon.png");
                    bool isDustOrMist = path.EndsWith("T_DustPuff_Flipbook_4x4.png") ||
                                        path.EndsWith("T_LingeringMist_8x8.png");

                    TextureWrapMode wantU = (isTileXY || isRibbonU) ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
                    TextureWrapMode wantV = isTileXY ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;

                    bool dirty = ti.sRGBTexture ||
                                 ti.alphaIsTransparency != isDustOrMist ||
                                 ti.wrapModeU != wantU ||
                                 ti.wrapModeV != wantV ||
                                 ti.textureCompression != TextureImporterCompression.Uncompressed;
                    if (dirty)
                    {
                        ti.textureType = TextureImporterType.Default;
                        ti.sRGBTexture = false;
                        ti.alphaSource = TextureImporterAlphaSource.FromInput;
                        ti.alphaIsTransparency = isDustOrMist;
                        ti.wrapModeU = wantU;
                        ti.wrapModeV = wantV;
                        ti.filterMode = FilterMode.Bilinear;
                        ti.mipmapEnabled = true;
                        ti.textureCompression = TextureImporterCompression.Uncompressed;
                        ti.npotScale = TextureImporterNPOTScale.None;
                        ti.SaveAndReimport();
                    }
                }
            }
        }

        #endregion

        #region 2. URP Decal Renderer Feature & Rendering Layer Isolation

        public static bool HasConfiguredDecalFeature()
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
            if (rendererData == null) return false;

            foreach (ScriptableRendererFeature feature in rendererData.rendererFeatures)
            {
                if (feature is DecalRendererFeature decalFeature && decalFeature.isActive)
                {
                    SerializedObject so = new SerializedObject(decalFeature);
                    SerializedProperty layersProp = so.FindProperty("m_Settings.decalLayers");
                    SerializedProperty techProp = so.FindProperty("m_Settings.technique");
                    return layersProp != null && layersProp.boolValue &&
                           techProp != null && techProp.enumValueIndex == 2; // ScreenSpace
                }
            }
            return false;
        }

        public static DecalRendererFeature ConfigureDecalRendererFeature()
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererAssetPath);
            if (rendererData == null)
            {
                Debug.LogError($"[WindMove1SetupTool] Could not load {RendererAssetPath}");
                return null;
            }

            DecalRendererFeature decalFeature = null;
            foreach (ScriptableRendererFeature existing in rendererData.rendererFeatures)
            {
                if (existing is DecalRendererFeature df)
                {
                    decalFeature = df;
                    break;
                }
            }

            if (decalFeature == null)
            {
                decalFeature = ScriptableObject.CreateInstance<DecalRendererFeature>();
                decalFeature.name = "DecalRendererFeature";
                AssetDatabase.AddObjectToAsset(decalFeature, rendererData);

                SerializedObject rendererSo = new SerializedObject(rendererData);
                SerializedProperty featuresProp = rendererSo.FindProperty("m_RendererFeatures");
                int newIdx = featuresProp.arraySize;
                featuresProp.InsertArrayElementAtIndex(newIdx);
                featuresProp.GetArrayElementAtIndex(newIdx).objectReferenceValue = decalFeature;
                rendererSo.ApplyModifiedPropertiesWithoutUndo();
            }

            decalFeature.SetActive(true);
            SerializedObject decalSo = new SerializedObject(decalFeature);
            SerializedProperty techProp = decalSo.FindProperty("m_Settings.technique");
            if (techProp != null) techProp.enumValueIndex = 2; // ScreenSpace
            SerializedProperty layersProp = decalSo.FindProperty("m_Settings.decalLayers");
            if (layersProp != null) layersProp.boolValue = true; // Ground Decal isolation
            SerializedProperty distProp = decalSo.FindProperty("m_Settings.maxDrawDistance");
            if (distProp != null) distProp.floatValue = 150f;
            SerializedProperty normalBlendProp = decalSo.FindProperty("m_Settings.screenSpaceSettings.normalBlend");
            if (normalBlendProp != null) normalBlendProp.enumValueIndex = 0; // Low
            decalSo.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(decalFeature);
            EditorUtility.SetDirty(rendererData);
            rendererData.SetDirty();
            return decalFeature;
        }

        #endregion

        #region 3. Stylized Volumetric White / Grey-White Materials (+ Optional LimeRef)

        private struct MaterialSet
        {
            public Material TorsoRibbon;
            public Material SurfaceGust;
            public Material StrikeCompression2D;
            public Material OriginArch2D;
            public Material PathBroadGust;
            public Material PathWhitecap;
            public Material PathSlipstream;
            public Material ShockRing2D;
            public Material PressureGustCone;
            public Material AirSlug;
            public Material CurvingRibbon;
            public Material WindTrail;
            public Material WakeWisp2D;
            public Material CondensationMist;
            public Material FloatingMotes;
            public Material MatteDust;
            public Material LingeringMist;
            public Material CrackDecal;
            public Material VoronoiPlate;
            public Material DebrisRock;
            public Material GroundSkid;
        }

        private static Shader ResolveShader(string assetPath, string shaderName)
        {
            Shader s = !string.IsNullOrEmpty(assetPath) ? AssetDatabase.LoadAssetAtPath<Shader>(assetPath) : null;
            if (s == null) s = Shader.Find(shaderName);
            if (s == null) Debug.LogError($"[WindMove1SetupTool] Failed to resolve shader '{shaderName}' ({assetPath}).");
            else if (ShaderUtil.ShaderHasError(s)) Debug.LogError($"[WindMove1SetupTool] Shader '{shaderName}' has compile errors ({assetPath}).");
            return s;
        }

        private static MaterialSet BuildMaterials(out MaterialSet limeRef)
        {
            Shader flipbookShader = ResolveShader(ShadersDir + "/StylizedWind2DFlipbook.shader", "Stylized/Wind 2D Flipbook");
            Shader windMeshShader = ResolveShader(ShadersDir + "/StylizedWindParticleMesh.shader", "Stylized/Wind Particle Mesh");
            Shader matteDustShader = ResolveShader(ShadersDir + "/StylizedMatteDustFlipbook.shader", "Stylized/Matte Dust Flipbook");
            Shader crackDecalShader = ResolveShader(ShadersDir + "/StylizedGroundCrackDecal.shader", "Stylized/Ground Crack Decal");
            Shader geoRockShader = ResolveShader("Assets/Shaders/Stylized/StylizedGeoRockLit.shader", "Stylized/Geo Rock Lit");
            Shader groundSkidShader = ResolveShader("Assets/Shaders/Stylized/StylizedGroundSkidMark.shader", "Stylized/Ground Skid Mark");

            Texture2D texShockRing = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_WindShockRing_Flipbook_4x4.png");
            Texture2D texSlashArch = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_WindSlashArch_Flipbook_4x4.png");
            Texture2D texStreakRibbon = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_WindStreak_Ribbon.png");
            Texture2D texLingeringMist = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_LingeringMist_8x8.png");
            Texture2D texDustFlipbook = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_DustPuff_Flipbook_4x4.png");
            Texture2D texSlashMask = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_WindSlash_Mask.png");
            Texture2D texStreamTile = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_WindStream_Tile.png");
            Texture2D texVoronoiCorridor = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_GroundCrack_VoronoiCorridor.png");
            Texture2D texStarCross = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_ImpactStar_Cross.png");

            // Unified Pure Anime White / Neutral Silver Default Palette (zero dark-blue cast in Linear + SplitToning!)
            Color gwCore = new Color(1.00f, 1.00f, 0.99f, 1f);
            Color gwBody = new Color(0.95f, 0.95f, 0.94f, 1f);
            Color gwShadow = new Color(0.76f, 0.76f, 0.76f, 1f);

            // Optional Lime-Green Reference Palette (1-click toggle preserved)
            Color lgCore = new Color(0.96f, 1.00f, 0.94f, 1f);
            Color lgBody = new Color(0.56f, 0.94f, 0.50f, 1f);
            Color lgShadow = new Color(0.20f, 0.50f, 0.34f, 1f);

            MaterialSet set = new MaterialSet();

            // Beat 1: Mid-torso wispy intake ribbon & inward-contracting foot SurfaceGust ring (pure airy white!)
            set.TorsoRibbon = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_TorsoRibbon.mat", windMeshShader);
            ConfigureWindMeshMat(set.TorsoRibbon, texSlashMask, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, cull: 0f, mode: 1f, hdr: 1.45f, opacity: 0.36f, volLight: 0.80f, wobble: 0.0f, tapStart: 0.35f, tapEnd: 0.65f, scroll: 5.5f, stretch: 4.5f, fresnel: 1.0f);

            set.SurfaceGust = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_SurfaceGust.mat", windMeshShader);
            ConfigureWindMeshMat(set.SurfaceGust, texSlashMask, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, cull: 0f, mode: 1f, hdr: 1.50f, opacity: 0.34f, volLight: 0.82f, wobble: 0.0f, tapStart: 0.35f, tapEnd: 0.65f, scroll: 6.2f, stretch: 5.0f, fresnel: 1.0f);

            // Beat 2A: Vertically aligned forward air-compression crescents (zero plasma orb, zero tilted dark-blue discs!)
            set.StrikeCompression2D = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_StrikeCompression2D.mat", flipbookShader);
            ConfigureFlipbookMat(set.StrikeCompression2D, texSlashArch, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, mode: 0f, opacity: 0.42f, hdr: 1.50f, volLight: 0.78f, scroll: 4.5f, tileU: 1.4f, tileV: 2.2f, noiseStr: 0.22f, depthFade: 0.08f);

            set.OriginArch2D = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_OriginArch2D.mat", flipbookShader);
            ConfigureFlipbookMat(set.OriginArch2D, texSlashArch, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, mode: 0f, opacity: 0.34f, hdr: 1.38f, volLight: 0.75f, scroll: 3.5f, tileU: 1.5f, tileV: 2.5f, noiseStr: 0.26f, depthFade: 0.08f);

            // Beat 2B HERO — Coherent 3-Track Volumetric Path Strokes (ParticleFX BroadGust + Whitecap + Slipstream in true 3D!)
            set.PathBroadGust = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_PathBroadGust.mat", windMeshShader);
            ConfigureWindMeshMat(set.PathBroadGust, texSlashMask, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, cull: 0f, mode: 5f, hdr: 1.45f, opacity: 0.38f, volLight: 0.88f, wobble: 0.065f, tapStart: 0.32f, tapEnd: 0.68f, scroll: 6.5f, stretch: 4.5f, fresnel: 1.2f);

            set.PathWhitecap = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_PathWhitecap.mat", windMeshShader);
            ConfigureWindMeshMat(set.PathWhitecap, texSlashMask, texStreamTile, gwCore, new Color(0.98f, 0.98f, 0.97f, 1f), new Color(0.84f, 0.84f, 0.84f, 1f),
                additive: false, cull: 0f, mode: 5f, hdr: 1.85f, opacity: 0.78f, volLight: 0.90f, wobble: 0.055f, tapStart: 0.38f, tapEnd: 0.72f, scroll: 7.4f, stretch: 5.0f, fresnel: 1.0f);

            set.PathSlipstream = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_PathSlipstream.mat", windMeshShader);
            ConfigureWindMeshMat(set.PathSlipstream, texSlashMask, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, cull: 0f, mode: 5f, hdr: 1.60f, opacity: 0.44f, volLight: 0.84f, wobble: 0.085f, tapStart: 0.44f, tapEnd: 0.56f, scroll: 7.0f, stretch: 5.0f, fresnel: 1.1f);

            // Beat 2B Supporting Volumetric Cushion: Billowing Pressure Gust Cone + Sheared AirSlug
            set.PressureGustCone = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_PressureGustCone.mat", windMeshShader);
            ConfigureWindMeshMat(set.PressureGustCone, texSlashMask, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, cull: 0f, mode: 3f, hdr: 1.48f, opacity: 0.24f, volLight: 0.90f, wobble: 0.0f, tapStart: 0.35f, tapEnd: 0.65f, scroll: 7.8f, stretch: 5.5f, fresnel: 1.45f);

            set.AirSlug = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_AirSlug.mat", windMeshShader);
            ConfigureWindMeshMat(set.AirSlug, texSlashMask, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, cull: 2f, mode: 3f, hdr: 1.55f, opacity: 0.26f, volLight: 0.88f, wobble: 0.0f, tapStart: 0.35f, tapEnd: 0.65f, scroll: 7.4f, stretch: 6.0f, fresnel: 1.40f);

            // Beat 2C: Traveling Airy 2D Vortex Rings
            set.ShockRing2D = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_ShockRing2D.mat", flipbookShader);
            ConfigureFlipbookMat(set.ShockRing2D, texShockRing, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, mode: 0f, opacity: 0.34f, hdr: 1.38f, volLight: 0.76f, scroll: 4.2f, tileU: 1.4f, tileV: 2.2f, noiseStr: 0.28f, depthFade: 0.08f);

            // Beat 2D: Curving World-Space Racing Air / Trace Filaments (ParticleSystem.trails, white/grey-white, zero straight needles!)
            set.CurvingRibbon = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_CurvingRibbon.mat", flipbookShader);
            ConfigureFlipbookMat(set.CurvingRibbon, texStreakRibbon, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, mode: 2f, opacity: 0.56f, hdr: 1.42f, volLight: 0.75f, scroll: 5.4f, tileU: 1.6f, tileV: 1.8f, noiseStr: 0.42f, depthFade: 0.06f);

            set.WindTrail = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_WindTrail.mat", flipbookShader);
            ConfigureFlipbookMat(set.WindTrail, texStreakRibbon, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, mode: 2f, opacity: 0.28f, hdr: 1.32f, volLight: 0.72f, scroll: 6.5f, tileU: 2.2f, tileV: 2.0f, noiseStr: 0.45f, depthFade: 0.06f);

            set.WakeWisp2D = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_WakeWisp2D.mat", flipbookShader);
            ConfigureFlipbookMat(set.WakeWisp2D, texSlashArch, texStreamTile, gwCore, gwBody, gwShadow,
                additive: false, mode: 0f, opacity: 0.20f, hdr: 1.24f, volLight: 0.70f, scroll: 3.0f, tileU: 1.2f, tileV: 2.0f, noiseStr: 0.35f, depthFade: 0.14f);

            // Beat 2D: Soft Volumetric Sunlit Condensation Mist wrapping the crisp wind strokes (neutral pure white/silver!)
            set.CondensationMist = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_CondensationMist.mat", matteDustShader);
            set.CondensationMist.SetTexture("_MainTex", texLingeringMist);
            set.CondensationMist.SetColor("_HighlightColor", new Color(1.00f, 1.00f, 0.99f, 1f));
            set.CondensationMist.SetColor("_MidColor", new Color(0.92f, 0.92f, 0.91f, 1f));
            set.CondensationMist.SetColor("_ShadowColor", new Color(0.78f, 0.78f, 0.78f, 1f));
            set.CondensationMist.SetFloat("_Opacity", 0.18f);
            set.CondensationMist.SetFloat("_AlphaCutoff", 0.14f);
            set.CondensationMist.SetFloat("_EdgeSoftness", 0.76f);
            set.CondensationMist.SetFloat("_AtlasGrid", 8.0f);
            set.CondensationMist.SetFloat("_RadialFeather", 0.35f);
            set.CondensationMist.SetFloat("_DepthFade", 0.32f);
            EditorUtility.SetDirty(set.CondensationMist);

            // Beat 4 (PRESERVED): Floating Luminous White Airborne Motes
            set.FloatingMotes = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_FloatingMotes.mat", windMeshShader);
            ConfigureWindMeshMat(set.FloatingMotes, texStarCross, texStreamTile, Color.white, gwBody, gwShadow,
                additive: true, cull: 0f, mode: 6f, hdr: 2.25f, opacity: 0.90f, volLight: 0.0f, wobble: 0.0f, tapStart: 0.35f, tapEnd: 0.65f, scroll: 1.0f, stretch: 1.0f, fresnel: 1.0f);

            // Beat 3 (PRESERVED Sheared Ground Dust)
            set.MatteDust = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_MatteDust.mat", matteDustShader);
            set.MatteDust.SetTexture("_MainTex", texDustFlipbook);
            set.MatteDust.SetColor("_HighlightColor", new Color(0.68f, 0.66f, 0.62f, 1f));
            set.MatteDust.SetColor("_MidColor", new Color(0.50f, 0.49f, 0.46f, 1f));
            set.MatteDust.SetColor("_ShadowColor", new Color(0.32f, 0.32f, 0.31f, 1f));
            set.MatteDust.SetFloat("_Opacity", 0.36f);
            set.MatteDust.SetFloat("_AlphaCutoff", 0.16f);
            set.MatteDust.SetFloat("_EdgeSoftness", 0.78f);
            set.MatteDust.SetFloat("_AtlasGrid", 4.0f);
            set.MatteDust.SetFloat("_RadialFeather", 0.68f);
            set.MatteDust.SetFloat("_DepthFade", 0.34f);
            EditorUtility.SetDirty(set.MatteDust);

            // Beat 4 (PRESERVED 8x8 Sunlit Silver-White Rising Vapor — neutral non-blue silver!)
            set.LingeringMist = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_LingeringMist.mat", matteDustShader);
            set.LingeringMist.SetTexture("_MainTex", texLingeringMist);
            set.LingeringMist.SetColor("_HighlightColor", new Color(0.98f, 0.98f, 0.97f, 1f));
            set.LingeringMist.SetColor("_MidColor", new Color(0.88f, 0.88f, 0.88f, 1f));
            set.LingeringMist.SetColor("_ShadowColor", new Color(0.76f, 0.76f, 0.76f, 1f));
            set.LingeringMist.SetFloat("_Opacity", 0.15f);
            set.LingeringMist.SetFloat("_AlphaCutoff", 0.16f);
            set.LingeringMist.SetFloat("_EdgeSoftness", 0.68f);
            set.LingeringMist.SetFloat("_AtlasGrid", 8.0f);
            set.LingeringMist.SetFloat("_RadialFeather", 0.25f);
            set.LingeringMist.SetFloat("_DepthFade", 0.42f);
            EditorUtility.SetDirty(set.LingeringMist);

            // Beat 3 (PRESERVED Continuous Voronoi Fracture Decal, Queue=2000!)
            set.CrackDecal = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_CrackDecal.mat", crackDecalShader);
            set.CrackDecal.SetTexture("_CrackMap", texVoronoiCorridor);
            set.CrackDecal.SetColor("_ChasmColor", new Color(0.055f, 0.062f, 0.075f, 0.94f));
            set.CrackDecal.SetColor("_RimColor", new Color(0.28f, 0.29f, 0.31f, 0.56f));
            set.CrackDecal.SetColor("_FrontGlintColor", new Color(1.05f, 1.08f, 1.12f, 1f));
            set.CrackDecal.SetFloat("_Reveal", 1.10f);
            set.CrackDecal.SetFloat("_FrontGlint", 0.0f);
            set.CrackDecal.SetFloat("_Opacity", 0.94f);
            set.CrackDecal.SetFloat("_ChasmThreshold", 0.24f);
            set.CrackDecal.enableInstancing = true;
            set.CrackDecal.renderQueue = 2000;
            EditorUtility.SetDirty(set.CrackDecal);

            Material gymFloor = AssetDatabase.LoadAssetAtPath<Material>(GymFloorMatPath);
            Shader plateShader = gymFloor != null ? gymFloor.shader : Shader.Find("Universal Render Pipeline/Lit");
            set.VoronoiPlate = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_VoronoiPlate.mat", plateShader);
            if (gymFloor != null)
            {
                set.VoronoiPlate.CopyPropertiesFromMaterial(gymFloor);
                set.VoronoiPlate.SetTextureScale("_BaseMap", Vector2.one);
                set.VoronoiPlate.SetTextureOffset("_BaseMap", Vector2.zero);
                set.VoronoiPlate.SetColor("_BaseColor", new Color(0.95f, 0.95f, 0.96f, 1f));
            }
            else
            {
                set.VoronoiPlate.SetColor("_BaseColor", new Color(0.72f, 0.74f, 0.77f, 1f));
            }
            EditorUtility.SetDirty(set.VoronoiPlate);

            set.DebrisRock = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_DebrisRock.mat", geoRockShader);
            set.DebrisRock.SetColor("_BaseColor", new Color(0.32f, 0.34f, 0.37f, 1f));
            set.DebrisRock.SetColor("_ShadowTint", new Color(0.14f, 0.16f, 0.20f, 1f));
            set.DebrisRock.SetColor("_EdgeHighlightColor", new Color(0.64f, 0.65f, 0.66f, 1f));
            set.DebrisRock.SetFloat("_EdgeHighlightStrength", 0.42f);
            set.DebrisRock.SetFloat("_RimStrength", 0.06f);
            set.DebrisRock.SetFloat("_BaseDustStrength", 0.12f);
            set.DebrisRock.SetFloat("_CrackGlow", 0.0f);
            set.DebrisRock.SetFloat("_AscendFlash", 0.0f);
            EditorUtility.SetDirty(set.DebrisRock);

            set.GroundSkid = LoadOrCreateMaterial(MaterialsDir + "/M_WindMove1_GroundSkid.mat", groundSkidShader);
            set.GroundSkid.SetColor("_CoreColor", new Color(0.16f, 0.155f, 0.155f, 0.54f));
            set.GroundSkid.SetColor("_EdgeColor", new Color(0.31f, 0.30f, 0.29f, 0.26f));
            set.GroundSkid.SetFloat("_Opacity", 0.42f);
            set.GroundSkid.SetFloat("_Fade", 1.0f);
            set.GroundSkid.SetFloat("_Seed", 1.0f);
            set.GroundSkid.renderQueue = 3002;
            EditorUtility.SetDirty(set.GroundSkid);

            // Optional Lime-Green Reference Palette Variants
            limeRef = set;
            limeRef.TorsoRibbon = CreateMeshLimeVariant(PaletteVariantsDir + "/M_WindMove1_TorsoRibbon_LimeRef.mat", set.TorsoRibbon, lgCore, lgBody, lgShadow);
            limeRef.SurfaceGust = CreateMeshLimeVariant(PaletteVariantsDir + "/M_WindMove1_SurfaceGust_LimeRef.mat", set.SurfaceGust, lgCore, lgBody, lgShadow);
            limeRef.StrikeCompression2D = CreateFlipbookLimeVariant(PaletteVariantsDir + "/M_WindMove1_StrikeCompression2D_LimeRef.mat", set.StrikeCompression2D, lgCore, lgBody, lgShadow);
            limeRef.OriginArch2D = CreateFlipbookLimeVariant(PaletteVariantsDir + "/M_WindMove1_OriginArch2D_LimeRef.mat", set.OriginArch2D, lgCore, lgBody, lgShadow);
            limeRef.PathBroadGust = CreateMeshLimeVariant(PaletteVariantsDir + "/M_WindMove1_PathBroadGust_LimeRef.mat", set.PathBroadGust, lgCore, lgBody, lgShadow);
            limeRef.PathWhitecap = CreateMeshLimeVariant(PaletteVariantsDir + "/M_WindMove1_PathWhitecap_LimeRef.mat", set.PathWhitecap, lgCore, new Color(0.76f, 1.0f, 0.68f, 1f), lgShadow);
            limeRef.PathSlipstream = CreateMeshLimeVariant(PaletteVariantsDir + "/M_WindMove1_PathSlipstream_LimeRef.mat", set.PathSlipstream, lgCore, lgBody, lgShadow);
            limeRef.ShockRing2D = CreateFlipbookLimeVariant(PaletteVariantsDir + "/M_WindMove1_ShockRing2D_LimeRef.mat", set.ShockRing2D, lgCore, lgBody, lgShadow);
            limeRef.PressureGustCone = CreateMeshLimeVariant(PaletteVariantsDir + "/M_WindMove1_PressureGustCone_LimeRef.mat", set.PressureGustCone, lgCore, lgBody, lgShadow);
            limeRef.AirSlug = CreateMeshLimeVariant(PaletteVariantsDir + "/M_WindMove1_AirSlug_LimeRef.mat", set.AirSlug, lgCore, lgBody, lgShadow);
            limeRef.CurvingRibbon = CreateFlipbookLimeVariant(PaletteVariantsDir + "/M_WindMove1_CurvingRibbon_LimeRef.mat", set.CurvingRibbon, lgCore, lgBody, lgShadow);
            limeRef.WindTrail = CreateFlipbookLimeVariant(PaletteVariantsDir + "/M_WindMove1_WindTrail_LimeRef.mat", set.WindTrail, lgCore, lgBody, lgShadow);
            limeRef.WakeWisp2D = CreateFlipbookLimeVariant(PaletteVariantsDir + "/M_WindMove1_WakeWisp2D_LimeRef.mat", set.WakeWisp2D, lgCore, lgBody, lgShadow);
            limeRef.FloatingMotes = CreateMeshLimeVariant(PaletteVariantsDir + "/M_WindMove1_FloatingMotes_LimeRef.mat", set.FloatingMotes, Color.white, new Color(0.76f, 1.0f, 0.54f, 1f), lgShadow);

            limeRef.CondensationMist = LoadOrCreateMaterial(PaletteVariantsDir + "/M_WindMove1_CondensationMist_LimeRef.mat", matteDustShader);
            limeRef.CondensationMist.CopyPropertiesFromMaterial(set.CondensationMist);
            limeRef.CondensationMist.SetColor("_HighlightColor", new Color(0.84f, 0.96f, 0.82f, 1f));
            limeRef.CondensationMist.SetColor("_MidColor", new Color(0.58f, 0.78f, 0.60f, 1f));
            limeRef.CondensationMist.SetColor("_ShadowColor", new Color(0.32f, 0.50f, 0.38f, 1f));
            EditorUtility.SetDirty(limeRef.CondensationMist);

            limeRef.LingeringMist = LoadOrCreateMaterial(PaletteVariantsDir + "/M_WindMove1_LingeringMist_LimeRef.mat", matteDustShader);
            limeRef.LingeringMist.CopyPropertiesFromMaterial(set.LingeringMist);
            limeRef.LingeringMist.SetColor("_HighlightColor", new Color(0.76f, 0.88f, 0.72f, 1f));
            limeRef.LingeringMist.SetColor("_MidColor", new Color(0.56f, 0.68f, 0.54f, 1f));
            limeRef.LingeringMist.SetColor("_ShadowColor", new Color(0.38f, 0.48f, 0.38f, 1f));
            EditorUtility.SetDirty(limeRef.LingeringMist);

            return set;
        }

        private static void ConfigureFlipbookMat(
            Material mat,
            Texture2D mainTex,
            Texture2D streamTex,
            Color core,
            Color body,
            Color shadow,
            bool additive,
            float mode,
            float opacity,
            float hdr,
            float volLight,
            float scroll,
            float tileU,
            float tileV,
            float noiseStr,
            float depthFade)
        {
            mat.SetTexture("_MainTex", mainTex);
            mat.SetTexture("_StreamTex", streamTex);
            mat.SetColor("_CoreColor", core);
            mat.SetColor("_BodyColor", body);
            mat.SetColor("_ShadowColor", shadow);
            mat.SetFloat("_SrcBlend", additive ? (float)BlendMode.One : (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_Additive", additive ? 1f : 0f);
            mat.SetFloat("_Mode", mode);
            mat.SetFloat("_Opacity", opacity);
            mat.SetFloat("_HDRIntensity", hdr);
            mat.SetFloat("_VolumetricLight", volLight);
            mat.SetFloat("_ScrollSpeed", scroll);
            mat.SetFloat("_NoiseTilingU", tileU);
            mat.SetFloat("_NoiseTilingV", tileV);
            mat.SetFloat("_NoiseStrength", noiseStr);
            mat.SetFloat("_DepthFade", depthFade);
            EditorUtility.SetDirty(mat);
        }

        private static void ConfigureWindMeshMat(
            Material mat,
            Texture2D mainTex,
            Texture2D streamTex,
            Color core,
            Color accent,
            Color outer,
            bool additive,
            float cull,
            float mode,
            float hdr,
            float opacity,
            float volLight,
            float wobble,
            float tapStart,
            float tapEnd,
            float scroll,
            float stretch,
            float fresnel)
        {
            mat.SetTexture("_MainTex", mainTex);
            mat.SetTexture("_StreamTex", streamTex);
            mat.SetColor("_CoreColor", core);
            mat.SetColor("_AccentColor", accent);
            mat.SetColor("_OuterColor", outer);
            mat.SetFloat("_SrcBlend", additive ? (float)BlendMode.One : (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_Cull", cull);
            mat.SetFloat("_Additive", additive ? 1f : 0f);
            mat.SetFloat("_Mode", mode);
            mat.SetFloat("_HDRIntensity", hdr);
            mat.SetFloat("_Opacity", opacity);
            mat.SetFloat("_VolumetricLight", volLight);
            mat.SetFloat("_WobbleAmp", wobble);
            mat.SetFloat("_TaperStart", tapStart);
            mat.SetFloat("_TaperEnd", tapEnd);
            mat.SetFloat("_ScrollSpeed", scroll);
            mat.SetFloat("_NoiseStretch", stretch);
            mat.SetFloat("_FresnelPower", fresnel);
            mat.SetFloat("_PreviewSweep", 0.88f);
            mat.SetFloat("_PreviewErosion", 0.12f);
            EditorUtility.SetDirty(mat);
        }

        private static Material CreateFlipbookLimeVariant(string path, Material source, Color core, Color body, Color shadow)
        {
            Material mat = LoadOrCreateMaterial(path, source.shader);
            mat.CopyPropertiesFromMaterial(source);
            mat.SetColor("_CoreColor", core);
            mat.SetColor("_BodyColor", body);
            mat.SetColor("_ShadowColor", shadow);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateMeshLimeVariant(string path, Material source, Color core, Color accent, Color outer)
        {
            Material mat = LoadOrCreateMaterial(path, source.shader);
            mat.CopyPropertiesFromMaterial(source);
            mat.SetColor("_CoreColor", core);
            mat.SetColor("_AccentColor", accent);
            mat.SetColor("_OuterColor", outer);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material LoadOrCreateMaterial(string path, Shader shader)
        {
            if (shader == null)
                throw new System.InvalidOperationException($"[WindMove1SetupTool] Cannot create material '{path}' because its shader failed to load.");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        #endregion

        #region 4. Three Modular Prefabs (v8 Coherent Volumetric White Wind + Preserved Voronoi Fracture)

        private static GameObject BuildMove1PiercePrefab(MaterialSet mats)
        {
            Mesh meshCardXY = LoadMeshFromFbx(MeshesDir + "/SM_WindCard_XY.fbx");
            Mesh meshCoil = LoadMeshFromFbx(MeshesDir + "/SM_WindSlash_Core.fbx");
            Mesh meshAirSlug = LoadMeshFromFbx(MeshesDir + "/SM_WindImpact_AirSlug.fbx");
            Mesh meshGustCone = LoadMeshFromFbx(MeshesDir + "/SM_WindGust_Cone.fbx");
            Mesh meshBroadGust = LoadMeshFromFbx(MeshesDir + "/SM_WindPath_BroadGust.fbx");
            Mesh meshWhitecap = LoadMeshFromFbx(MeshesDir + "/SM_WindPath_Whitecap.fbx");
            Mesh meshSlipstream = LoadMeshFromFbx(MeshesDir + "/SM_WindPath_Slipstream.fbx");

            GameObject root = new GameObject("VFX_WindMove1_Pierce");
            try
            {
                // BEAT 1 (0.00s - 0.12s): Ground-skimming SurfaceGust at feet + horizontal TorsoRibbon + 5 curving spiral intake threads
                BuildBeat1TorsoRibbon(root.transform, meshCoil, mats.TorsoRibbon);
                BuildBeat1SurfaceGust(root.transform, meshCoil, mats.SurfaceGust);
                BuildBeat1CurvingIntakeThreads(root.transform, mats.CurvingRibbon);

                // BEAT 2A (0.092s - 0.36s): Asymmetric directional air-compression crescents (zero plasma orb!)
                BuildBeat2StrikeCompression2D(root.transform, meshCardXY, mats.StrikeCompression2D);
                BuildBeat2OriginArch2D(root.transform, meshCardXY, mats.OriginArch2D);

                // BEAT 2B HERO (0.092s - 0.48s): Coherent 3-track volumetric path strokes riding the EXACT same 3D splines!
                BuildBeat2CoherentPathStroke(root.transform, WindMove1Runner.PathBroadGustChildName, meshBroadGust, mats.PathBroadGust, delay: 0.092f, lifetime: 0.34f);
                BuildBeat2CoherentPathStroke(root.transform, WindMove1Runner.PathWhitecapChildName, meshWhitecap, mats.PathWhitecap, delay: 0.092f, lifetime: 0.33f);
                BuildBeat2CoherentPathStroke(root.transform, WindMove1Runner.PathSlipstreamChildName, meshSlipstream, mats.PathSlipstream, delay: 0.132f, lifetime: 0.34f);

                // BEAT 2B Cushion: Volumetric billowing Pressure Gust Cone + sheared AirSlug (zero thin laser rod!)
                BuildBeat2PressureGustCone(root.transform, meshGustCone, mats.PressureGustCone);
                BuildBeat2AirSlugCarrier(root.transform, meshAirSlug, mats.AirSlug);

                // BEAT 2D: 18 Curving World-Space Racing Air / Trace Ribbons (ParticleSystem.trails, zero straight needles!)
                //   + Volumetric CondensationMist wisps + 2 Asymmetric Lingering Wake Ribbons + Rolling Wake Wisps
                BuildBeat2CurvingWindRibbons(root.transform, mats.CurvingRibbon);
                BuildBeat2CondensationMist(root.transform, mats.CondensationMist);
                BuildBeat2TrailRibbon(root.transform, WindMove1Runner.TrailAChildName, mats.WindTrail, maxWidth: 0.48f, trailTime: 0.34f);
                BuildBeat2TrailRibbon(root.transform, WindMove1Runner.TrailBChildName, mats.WindTrail, maxWidth: 0.36f, trailTime: 0.30f);
                BuildBeat2TurbulentWakeWisps(root.transform, mats.WakeWisp2D);

                return PrefabUtility.SaveAsPrefabAsset(root, Move1PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildShockCollarPrefab(MaterialSet mats)
        {
            Mesh meshCardXY = LoadMeshFromFbx(MeshesDir + "/SM_WindCard_XY.fbx");
            GameObject root = new GameObject("VFX_WindMove1_ShockCollar");
            try
            {
                ParticleSystem ps = CreateChildParticleSystem(root.transform, "PS_ShockRing2D_Airy", Vector3.zero, Quaternion.identity);
                ParticleSystem.MainModule main = ps.main;
                main.duration = 0.36f;
                main.loop = false;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.startDelay = 0.0f;
                main.startLifetime = 0.28f;
                main.startSpeed = 23.0f;
                main.startSize = 3.6f;
                main.startRotation3D = true;
                // Strictly vertical perpendicular to +Z blitz trajectory (matches hero RadialWindWave Mach cone!)
                main.startRotationX = 0f;
                main.startRotationY = 0f;
                main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.startColor = Color.white;
                main.maxParticles = 2;

                ParticleSystem.EmissionModule emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 1) });

                ParticleSystem.ShapeModule shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 0f;
                shape.radius = 0.001f;

                ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
                lim.enabled = true;
                lim.dampen = 0f;
                lim.limit = 999f;
                lim.drag = new ParticleSystem.MinMaxCurve(5.4f);
                lim.multiplyDragByParticleSize = false;
                lim.multiplyDragByParticleVelocity = false;

                ParticleSystem.TextureSheetAnimationModule tsa = ps.textureSheetAnimation;
                tsa.enabled = true;
                tsa.mode = ParticleSystemAnimationMode.Grid;
                tsa.numTilesX = 4;
                tsa.numTilesY = 4;
                tsa.animation = ParticleSystemAnimationType.WholeSheet;
                tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
                tsa.cycleCount = 1;
                tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.06f), (0.35f, 0.46f), (1.00f, 0.99f)));

                ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.30f), (0.22f, 0.80f), (0.65f, 0.98f), (1.00f, 1.10f)));

                ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
                col.enabled = true;
                col.color = MakeAlphaGradient((0.00f, 0.15f), (0.18f, 0.88f), (0.68f, 0.50f), (1.00f, 0.0f));

                ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
                psr.renderMode = ParticleSystemRenderMode.Mesh;
                psr.mesh = meshCardXY;
                psr.sharedMaterial = mats.ShockRing2D;
                psr.alignment = ParticleSystemRenderSpace.Local;
                psr.shadowCastingMode = ShadowCastingMode.Off;
                psr.receiveShadows = false;

                return PrefabUtility.SaveAsPrefabAsset(root, ShockCollarPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // --- GROUND FRACTURE & AFTERMATH PREFAB (Voronoi web + plates + sheared dust + aftermath PRESERVED!) ---

        private static GameObject BuildGroundFracturePrefab(MaterialSet mats)
        {
            Mesh[] plateMeshes =
            {
                LoadMeshFromFbx(MeshesDir + "/SM_VoronoiPlate_01.fbx"),
                LoadMeshFromFbx(MeshesDir + "/SM_VoronoiPlate_02.fbx"),
                LoadMeshFromFbx(MeshesDir + "/SM_VoronoiPlate_03.fbx"),
                LoadMeshFromFbx(MeshesDir + "/SM_VoronoiPlate_04.fbx"),
            };
            Mesh rockA = LoadMeshFromFbx(MeshesDir + "/SM_Debris_RockA.fbx");
            Mesh rockB = LoadMeshFromFbx(MeshesDir + "/SM_Debris_RockB.fbx");
            Mesh rockChip = LoadMeshFromFbx(MeshesDir + "/SM_Debris_Chip.fbx");

            GameObject root = new GameObject("VFX_WindMove1_GroundFracture");
            try
            {
                WindMove1VoronoiFracture fracture = root.AddComponent<WindMove1VoronoiFracture>();

                GameObject decalGo = new GameObject("Decal_VoronoiCorridor");
                decalGo.transform.SetParent(root.transform, false);
                decalGo.transform.localPosition = Vector3.zero;
                decalGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

                DecalProjector proj = decalGo.AddComponent<DecalProjector>();
                proj.material = mats.CrackDecal;
                proj.size = new Vector3(4.6f, 9.2f, 1.8f);
                proj.pivot = Vector3.zero;
                proj.scaleMode = DecalScaleMode.ScaleInvariant;
                proj.drawDistance = 140f;
                proj.fadeScale = 0.9f;
                proj.startAngleFade = 180f;
                proj.endAngleFade = 180f;
                proj.fadeFactor = 1f;
                proj.renderingLayerMask = (RenderingLayerMask)GroundDecalRenderingLayerBit;
                WindMove1DecalDriver decalDriver = decalGo.AddComponent<WindMove1DecalDriver>();

                Transform[] plates = new Transform[8];
                for (int i = 0; i < plates.Length; i++)
                {
                    GameObject pGo = new GameObject($"VoronoiPlate_{i + 1:D2}");
                    pGo.transform.SetParent(root.transform, false);
                    MeshFilter mf = pGo.AddComponent<MeshFilter>();
                    mf.sharedMesh = plateMeshes[i % plateMeshes.Length];
                    MeshRenderer mr = pGo.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = mats.VoronoiPlate;
                    mr.shadowCastingMode = ShadowCastingMode.On;
                    mr.receiveShadows = true;
                    mr.renderingLayerMask = 1u;
                    plates[i] = pGo.transform;
                }

                MeshRenderer[] skidRenderers = new MeshRenderer[2];
                string[] skidNames = { "GroundSkid_Left", "GroundSkid_Right" };
                for (int i = 0; i < skidRenderers.Length; i++)
                {
                    GameObject skidGo = new GameObject(skidNames[i]);
                    skidGo.transform.SetParent(root.transform, false);
                    skidGo.transform.localPosition = Vector3.zero;
                    skidGo.transform.localRotation = Quaternion.identity;
                    skidGo.transform.localScale = Vector3.one;
                    skidGo.AddComponent<MeshFilter>();
                    MeshRenderer smr = skidGo.AddComponent<MeshRenderer>();
                    smr.sharedMaterial = mats.GroundSkid;
                    smr.shadowCastingMode = ShadowCastingMode.Off;
                    smr.receiveShadows = false;
                    smr.renderingLayerMask = 1u;
                    smr.enabled = false;
                    skidRenderers[i] = smr;
                }

                ParticleSystem shearDust = BuildBeat3ContinuousShearDust(root.transform, mats.MatteDust);
                ParticleSystem flyingChunks = BuildBeat3FlyingGroundChunks(
                    root.transform,
                    new[] { plateMeshes[0], plateMeshes[1], plateMeshes[2], plateMeshes[3], rockA, rockB },
                    mats.VoronoiPlate);
                ParticleSystem gravelChips = BuildBeat3GravelChips(root.transform, new[] { rockA, rockB, rockChip }, mats.DebrisRock);
                ParticleSystem lingeringMist = BuildBeat4LingeringMist(root.transform, mats.LingeringMist);
                ParticleSystem floatingMotes = BuildBeat4FloatingMotes(root.transform, mats.FloatingMotes);

                fracture.ConfigureReferences(
                    decalDriver,
                    plates,
                    new[] { shearDust, flyingChunks, gravelChips, lingeringMist, floatingMotes },
                    skidRenderers);

                return PrefabUtility.SaveAsPrefabAsset(root, GroundFracturePrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        // --- BEAT 1: Torso Ribbon + Ground-Skimming Foot SurfaceGust + 5 Curving Spiral Intake Ribbons ---

        private static void BuildBeat1TorsoRibbon(Transform parent, Mesh mesh, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, "PS_Beat1_TorsoRibbon", new Vector3(0f, 0.0f, 0.08f), Quaternion.Euler(6f, -35f, 8f));
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.15f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.00f;
            main.startLifetime = 0.12f;
            main.startSpeed = 0f;
            main.startSize = 1.38f;
            main.startRotation3D = true;
            main.startRotationX = 0f;
            main.startRotationY = 0f;
            main.startRotationZ = 0f;
            main.startColor = Color.white;
            main.maxParticles = 2;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 1) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 1.24f), (0.50f, 1.04f), (1.00f, 0.72f)));

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.separateAxes = true;
            rol.x = 0f;
            rol.y = 430f * Mathf.Deg2Rad;
            rol.z = 0f;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.35f), (0.30f, 0.95f), (0.78f, 0.85f), (1.00f, 0.0f));

            ConfigureCustom1(
                ps,
                sweepCurve: MakeCurve((0.00f, 0.15f), (0.45f, 0.96f), (1.00f, 1.18f)),
                erosionCurve: MakeCurve((0.00f, 0.00f), (0.52f, 0.08f), (1.00f, 1.04f)),
                hdrCurve: MakeCurve((0.00f, 1.05f), (0.65f, 1.45f), (1.00f, 0.55f)));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = mesh;
            psr.sharedMaterial = mat;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ApplyVolumetricVertexStreams(psr);
        }

        private static void BuildBeat1SurfaceGust(Transform parent, Mesh mesh, Material mat)
        {
            // Inspired by ParticleFX 'Lift at the feet / Surface gust': crisp ground-skimming wind ring anchoring the attack at boot level!
            ParticleSystem ps = CreateChildParticleSystem(parent, WindMove1Runner.SurfaceGustChildName, new Vector3(0f, -0.92f, 0.15f), Quaternion.Euler(0f, 145f, 0f));
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.22f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.02f;
            main.startLifetime = 0.18f;
            main.startSpeed = 0f;
            main.startSize = 1.32f;
            main.startRotation3D = true;
            main.startRotationX = 0f;
            main.startRotationY = 0f;
            main.startRotationZ = 0f;
            main.startColor = Color.white;
            main.maxParticles = 2;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 1) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            // Beat 1 Inhale: contracts INWARD toward the crouching dummy so all Beat 1 elements visually pull air in!
            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 1.35f), (0.45f, 0.96f), (1.00f, 0.58f)));

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.separateAxes = true;
            rol.x = 0f;
            rol.y = -480f * Mathf.Deg2Rad;
            rol.z = 0f;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.25f), (0.28f, 0.95f), (0.76f, 0.65f), (1.00f, 0.0f));

            ConfigureCustom1(
                ps,
                sweepCurve: MakeCurve((0.00f, 0.14f), (0.42f, 0.98f), (1.00f, 1.20f)),
                erosionCurve: MakeCurve((0.00f, 0.00f), (0.48f, 0.08f), (1.00f, 1.05f)),
                hdrCurve: MakeCurve((0.00f, 1.15f), (0.50f, 1.45f), (1.00f, 0.55f)));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = mesh;
            psr.sharedMaterial = mat;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ApplyVolumetricVertexStreams(psr);
        }

        private static void BuildBeat1CurvingIntakeThreads(Transform parent, Material trailMat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, "PS_Beat1_IntakeThreads", new Vector3(0f, 0.02f, 0.32f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.14f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.00f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.095f, 0.125f);
            main.startSpeed = 0f;
            main.startSize = 0.08f;
            main.startColor = new Color(1f, 1f, 1f, 0.65f);
            main.maxParticles = 8;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 5) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 1.65f;
            shape.radiusThickness = 0.16f;
            shape.rotation = new Vector3(90f, 0f, 0f);

            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.Local;
            vol.x = ZeroCurve();
            vol.y = ZeroCurve();
            vol.z = ZeroCurve();
            vol.orbitalX = ZeroCurve();
            vol.orbitalY = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.0f, 6.2f), (1.0f, 9.5f)));
            vol.orbitalZ = ZeroCurve();
            vol.radial = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.0f, -11.0f), (1.0f, -16.0f)));

            ParticleSystem.TrailModule trails = ps.trails;
            trails.enabled = true;
            trails.mode = ParticleSystemTrailMode.PerParticle;
            trails.ratio = 1.0f;
            trails.lifetime = new ParticleSystem.MinMaxCurve(0.08f, 0.11f);
            trails.minVertexDistance = 0.07f;
            trails.worldSpace = true;
            trails.dieWithParticles = false;
            trails.textureMode = ParticleSystemTrailTextureMode.Stretch;
            trails.sizeAffectsWidth = false;
            trails.sizeAffectsLifetime = false;
            trails.inheritParticleColor = true;
            trails.widthOverTrail = new ParticleSystem.MinMaxCurve(0.085f, MakeCurve((0.00f, 0.00f), (0.20f, 1.00f), (0.65f, 0.65f), (1.00f, 0.00f)));
            trails.colorOverTrail = MakeAlphaGradient((0.00f, 0.85f), (0.55f, 0.55f), (1.00f, 0.00f));
            trails.colorOverLifetime = MakeAlphaGradient((0.00f, 0.0f), (0.25f, 0.90f), (0.85f, 0.70f), (1.00f, 0.0f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.None;
            psr.trailMaterial = trailMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        // --- BEAT 2A: Asymmetric Directional Air-Compression Crescents ---

        private static void BuildBeat2StrikeCompression2D(Transform parent, Mesh meshCardXY, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, WindMove1Runner.StrikeCompression2DChildName, new Vector3(0f, 0.04f, 0.58f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.28f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.092f;
            main.startLifetime = 0.185f;
            main.startSpeed = 7.5f;
            main.startSize = 3.10f;
            main.startRotation3D = true;
            // Aligned vertically perpendicular to +Z launch axis (no flat 64-deg tilted puddle!)
            main.startRotationX = 0f;
            main.startRotationY = 0f;
            main.startRotationZ = 10f * Mathf.Deg2Rad;
            main.startColor = Color.white;
            main.maxParticles = 2;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 1) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0f;
            shape.radius = 0.001f;

            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(6.2f);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            ParticleSystem.TextureSheetAnimationModule tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 4;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            tsa.cycleCount = 1;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.00f), (0.35f, 0.45f), (1.00f, 0.99f)));

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.24f), (0.24f, 0.85f), (1.00f, 1.10f)));

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.65f), (0.22f, 1.00f), (0.72f, 0.55f), (1.00f, 0.0f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = meshCardXY;
            psr.sharedMaterial = mat;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        private static void BuildBeat2OriginArch2D(Transform parent, Mesh meshCardXY, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, WindMove1Runner.OriginArch2DChildName, new Vector3(0f, 0.05f, 1.00f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.40f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.100f;
            main.startLifetime = 0.255f;
            main.startSpeed = 4.6f;
            main.startSize = 3.90f;
            main.startRotation3D = true;
            // Aligned vertically perpendicular to +Z launch axis (no flat 72-deg tilted floor overlay!)
            main.startRotationX = 0f;
            main.startRotationY = 0f;
            main.startRotationZ = -8f * Mathf.Deg2Rad;
            main.startColor = Color.white;
            main.maxParticles = 2;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 1) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0f;
            shape.radius = 0.001f;

            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(5.6f);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            ParticleSystem.TextureSheetAnimationModule tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 4;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            tsa.cycleCount = 1;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.00f), (0.30f, 0.42f), (1.00f, 0.99f)));

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.28f), (0.20f, 0.84f), (0.65f, 0.98f), (1.00f, 1.08f)));

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.72f), (0.26f, 1.00f), (0.76f, 0.52f), (1.00f, 0.0f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = meshCardXY;
            psr.sharedMaterial = mat;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        // --- BEAT 2B HERO: Coherent 3-Track Volumetric Path Strokes (BroadGust + Whitecap + Slipstream) ---

        private static void BuildBeat2CoherentPathStroke(
            Transform parent,
            string name,
            Mesh mesh,
            Material mat,
            float delay,
            float lifetime)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, name, Vector3.zero, Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = delay + lifetime + 0.06f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = delay;
            main.startLifetime = lifetime;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = 1.00f;
            main.startSizeY = 1.00f;
            main.startSizeZ = 1.00f;
            main.startRotation3D = true;
            main.startRotationX = 0f;
            main.startRotationY = 0f;
            main.startRotationZ = 0f;
            main.startColor = Color.white;
            main.maxParticles = 2;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 1) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            // Gentle radial expansion as the coherent helical wind current sweeps downrange
            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.separateAxes = true;
            AnimationCurve flareXY = MakeCurve((0.00f, 0.88f), (0.35f, 1.02f), (1.00f, 1.18f));
            sol.x = new ParticleSystem.MinMaxCurve(1f, flareXY);
            sol.y = new ParticleSystem.MinMaxCurve(1f, flareXY);
            sol.z = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.96f), (1.00f, 1.04f)));

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.20f), (0.14f, 1.00f), (0.76f, 0.82f), (1.00f, 0.0f));

            // Traveling ParticleFX stroke window: head (Custom1.x) surges 0 -> 1.24 EaseOutExpo; tail (Custom1.y) chases behind!
            ConfigureCustom1(
                ps,
                sweepCurve: MakeCurve((0.00f, 0.08f), (0.26f, 0.78f), (0.62f, 1.06f), (1.00f, 1.24f)),
                erosionCurve: MakeCurve((0.00f, -0.06f), (0.22f, 0.02f), (0.64f, 0.56f), (1.00f, 1.18f)),
                hdrCurve: MakeCurve((0.00f, 1.15f), (0.35f, 1.05f), (1.00f, 0.75f)));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = mesh;
            psr.sharedMaterial = mat;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ApplyVolumetricVertexStreams(psr);
        }

        private static void BuildBeat2PressureGustCone(Transform parent, Mesh mesh, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, WindMove1Runner.PressureGustConeChildName, new Vector3(0f, 0.02f, 0.52f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.36f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.098f;
            main.startLifetime = 0.265f;
            main.startSpeed = 3.2f;
            main.startSize3D = true;
            main.startSizeX = 1.02f;
            main.startSizeY = 1.02f;
            main.startSizeZ = 1.26f;
            main.startRotation3D = true;
            main.startRotationX = 0f;
            main.startRotationY = 0f;
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.maxParticles = 2;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 1) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0f;
            shape.radius = 0.001f;

            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(4.8f);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.separateAxes = true;
            AnimationCurve billowXY = MakeCurve((0.00f, 0.50f), (0.24f, 1.04f), (0.68f, 1.24f), (1.00f, 1.40f));
            sol.x = new ParticleSystem.MinMaxCurve(1f, billowXY);
            sol.y = new ParticleSystem.MinMaxCurve(1f, billowXY);
            sol.z = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.22f), (0.22f, 0.94f), (0.58f, 1.08f), (1.00f, 1.15f)));

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.separateAxes = true;
            rol.x = 0f;
            rol.y = 0f;
            rol.z = 165f * Mathf.Deg2Rad;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.35f), (0.18f, 1.00f), (0.68f, 0.60f), (1.00f, 0.0f));

            ConfigureCustom1(
                ps,
                sweepCurve: MakeCurve((0.00f, 0.16f), (0.22f, 1.02f), (0.65f, 1.16f), (1.00f, 1.28f)),
                erosionCurve: MakeCurve((0.00f, 0.02f), (0.34f, 0.12f), (0.72f, 0.58f), (1.00f, 1.08f)),
                hdrCurve: MakeCurve((0.00f, 1.25f), (0.35f, 1.08f), (1.00f, 0.60f)));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = mesh;
            psr.sharedMaterial = mat;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ApplyVolumetricVertexStreams(psr);
        }

        private static void BuildBeat2AirSlugCarrier(Transform parent, Mesh mesh, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, WindMove1Runner.AirSlugChildName, new Vector3(0f, 0.02f, 0.85f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.30f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.100f;
            main.startLifetime = 0.195f;
            main.startSpeed = 30.0f;
            main.startSize3D = true;
            main.startSizeX = 1.38f;
            main.startSizeY = 1.38f;
            main.startSizeZ = 1.08f;
            main.startRotation3D = true;
            main.startRotationX = 0f;
            main.startRotationY = 0f;
            main.startRotationZ = 0f;
            main.startColor = Color.white;
            main.maxParticles = 2;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, 1) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0f;
            shape.radius = 0.001f;

            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(4.8f);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.separateAxes = true;
            AnimationCurve slugRadial = MakeCurve((0.00f, 0.72f), (0.30f, 1.18f), (1.00f, 0.65f));
            sol.x = new ParticleSystem.MinMaxCurve(1f, slugRadial);
            sol.y = new ParticleSystem.MinMaxCurve(1f, slugRadial);
            sol.z = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.75f), (0.35f, 1.78f), (1.00f, 2.35f)));

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.55f), (0.28f, 1.00f), (0.76f, 0.45f), (1.00f, 0.0f));

            ConfigureCustom1(
                ps,
                sweepCurve: MakeCurve((0.00f, 0.35f), (0.25f, 1.05f), (1.00f, 1.35f)),
                erosionCurve: MakeCurve((0.00f, 0.04f), (0.34f, 0.24f), (0.72f, 0.70f), (1.00f, 1.08f)),
                hdrCurve: MakeCurve((0.00f, 1.30f), (0.35f, 1.08f), (1.00f, 0.60f)));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = mesh;
            psr.sharedMaterial = mat;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ApplyVolumetricVertexStreams(psr);
        }

        // --- BEAT 2D: Racing Air / Trace Curving Ribbons + Volumetric Condensation Mist + Wake Wisps ---

        private static void BuildBeat2CurvingWindRibbons(Transform parent, Material trailMat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, WindMove1Runner.CurvingRibbonsChildName, new Vector3(0f, 0.14f, -0.15f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.24f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.095f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(24.0f, 38.0f);
            main.startSize = 0.11f;
            main.startColor = Color.white;
            main.maxParticles = 24;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.00f, 11),
                new ParticleSystem.Burst(0.045f, 7),
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.10f, 1.15f, 2.40f);

            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.Local;
            vol.x = ZeroCurve();
            vol.y = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.00f), (0.45f, 1.25f), (1.00f, 0.65f)));
            vol.z = ZeroCurve();
            vol.orbitalX = ZeroCurve();
            vol.orbitalY = ZeroCurve();
            vol.orbitalZ = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 1.50f), (0.50f, 2.30f), (1.00f, 0.85f)));
            vol.radial = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.45f), (0.38f, 2.45f), (1.00f, 0.65f)));

            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(4.2f);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.separateAxes = true;
            noise.strengthX = 5.6f;
            noise.strengthY = 2.8f;
            noise.strengthZ = 1.6f;
            noise.frequency = 0.44f;
            noise.scrollSpeed = 0.85f;
            noise.damping = false;
            noise.octaveCount = 2;
            noise.quality = ParticleSystemNoiseQuality.Medium;

            ParticleSystem.TrailModule trails = ps.trails;
            trails.enabled = true;
            trails.mode = ParticleSystemTrailMode.PerParticle;
            trails.ratio = 1.0f;
            trails.lifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.34f);
            trails.minVertexDistance = 0.12f;
            trails.worldSpace = true;
            trails.dieWithParticles = false;
            trails.textureMode = ParticleSystemTrailTextureMode.Stretch;
            trails.sizeAffectsWidth = false;
            trails.sizeAffectsLifetime = false;
            trails.inheritParticleColor = true;
            trails.widthOverTrail = new ParticleSystem.MinMaxCurve(0.115f, MakeCurve((0.00f, 0.00f), (0.18f, 1.00f), (0.62f, 0.72f), (1.00f, 0.00f)));
            trails.colorOverTrail = MakeAlphaGradient((0.00f, 0.92f), (0.55f, 0.68f), (1.00f, 0.00f));
            trails.colorOverLifetime = MakeAlphaGradient((0.00f, 0.00f), (0.12f, 1.00f), (0.62f, 0.75f), (1.00f, 0.00f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.None;
            psr.trailMaterial = trailMat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        private static void BuildBeat2CondensationMist(Transform parent, Material mat)
        {
            // Inspired by ParticleFX 'Condensation': soft sunlit white/grey-white volumetric vapor wrapping the crisp ribbons!
            ParticleSystem ps = CreateChildParticleSystem(parent, WindMove1Runner.CondensationMistChildName, new Vector3(0f, 0.16f, 4.40f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.24f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.105f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.32f, 0.56f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 8.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.80f, 3.10f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.maxParticles = 20;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.00f, 9),
                new ParticleSystem.Burst(0.055f, 7),
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.40f, 1.30f, 8.20f);

            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(4.6f);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            ParticleSystem.TextureSheetAnimationModule tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 8;
            tsa.numTilesY = 8;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            tsa.cycleCount = 1;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.08f), (1.00f, 0.99f)));

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.55f), (0.35f, 1.05f), (1.00f, 1.35f)));

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(-55f * Mathf.Deg2Rad, 55f * Mathf.Deg2Rad);

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.0f), (0.16f, 0.95f), (0.66f, 0.58f), (1.00f, 0.0f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.sortingFudge = 1.5f;
        }

        private static void BuildBeat2TurbulentWakeWisps(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, WindMove1Runner.WakeWispsChildName, new Vector3(0f, 0.15f, 4.90f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.24f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.125f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.44f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.5f, 9.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.65f, 2.75f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.maxParticles = 14;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.00f, 5),
                new ParticleSystem.Burst(0.06f, 4),
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.40f, 1.20f, 7.80f);

            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(4.2f);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            ParticleSystem.TextureSheetAnimationModule tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 4;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            tsa.cycleCount = 1;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.15f), (1.00f, 0.99f)));

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.55f), (0.35f, 1.05f), (1.00f, 1.32f)));

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(-160f * Mathf.Deg2Rad, 160f * Mathf.Deg2Rad);

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.0f), (0.18f, 0.92f), (0.68f, 0.55f), (1.00f, 0.0f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        private static void BuildBeat2TrailRibbon(Transform parent, string name, Material mat, float maxWidth, float trailTime)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;

            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.sharedMaterial = mat;
            tr.time = trailTime;
            tr.minVertexDistance = 0.08f;
            tr.emitting = false;
            tr.autodestruct = false;
            tr.alignment = LineAlignment.View;
            tr.textureMode = LineTextureMode.Stretch;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.numCornerVertices = 2;
            tr.numCapVertices = 2;
            tr.widthCurve = MakeCurve((0.00f, 0.06f), (0.16f, maxWidth), (0.55f, maxWidth * 0.56f), (1.00f, 0.0f));

            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.82f, 0.45f), new GradientAlphaKey(0.0f, 1.0f) });
            tr.colorGradient = g;
        }

        // --- BEAT 3 & BEAT 4 (PRESERVED Sheared Ground Dust, Gravel, 8x8 Mist, 34 Floating Motes) ---

        private static ParticleSystem BuildBeat3ContinuousShearDust(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, "PS_Beat3_GroundShearDust", new Vector3(0f, 0.20f, 0f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.24f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.0f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.68f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 4.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.45f, 2.35f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.maxParticles = 34;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.00f, 9),
                new ParticleSystem.Burst(0.05f, 8),
                new ParticleSystem.Burst(0.11f, 7),
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.05f, 0.20f, 7.60f);

            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.Local;
            vol.x = ZeroCurve();
            vol.y = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.26f), (0.45f, 0.78f), (1.00f, 0.36f)));
            vol.z = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 7.20f), (0.30f, 2.80f), (1.00f, 0.45f)));
            vol.orbitalX = ZeroCurve();
            vol.orbitalY = ZeroCurve();
            vol.orbitalZ = ZeroCurve();
            vol.radial = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 1.80f), (0.45f, 0.90f), (1.00f, 0.20f)));

            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(4.4f);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            ParticleSystem.TextureSheetAnimationModule tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 4;
            tsa.numTilesY = 4;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            tsa.cycleCount = 1;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.00f), (0.25f, 0.36f), (0.68f, 0.74f), (1.00f, 0.99f)));

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.52f), (0.22f, 1.02f), (0.72f, 1.32f), (1.00f, 1.54f)));

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.0f), (0.12f, 1.0f), (0.58f, 0.78f), (1.00f, 0.0f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = 1.48f;
            psr.velocityScale = 0.11f;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.sortingFudge = 1.0f;
            return ps;
        }

        private static ParticleSystem BuildBeat3FlyingGroundChunks(Transform parent, Mesh[] chunkMeshes, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, "PS_Beat3_FlyingGroundChunks", new Vector3(0f, 0.08f, 0f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.28f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.01f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.78f, 1.24f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 2.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.19f, 0.34f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 2.15f;
            main.startColor = Color.white;
            main.maxParticles = 16;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.000f, 5),
                new ParticleSystem.Burst(0.045f, 5),
                new ParticleSystem.Burst(0.095f, 3),
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.85f, 0.08f, 6.80f);

            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.Local;
            vol.x = ZeroCurve();
            vol.y = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 3.40f), (0.28f, 1.15f), (1.00f, 0.00f)));
            vol.z = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 5.80f), (0.30f, 2.40f), (1.00f, 0.20f)));
            vol.orbitalX = ZeroCurve();
            vol.orbitalY = ZeroCurve();
            vol.orbitalZ = ZeroCurve();
            vol.radial = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 2.35f), (0.35f, 1.10f), (1.00f, 0.15f)));

            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(1.85f);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.separateAxes = true;
            rol.x = new ParticleSystem.MinMaxCurve(-280f * Mathf.Deg2Rad, 280f * Mathf.Deg2Rad);
            rol.y = new ParticleSystem.MinMaxCurve(-240f * Mathf.Deg2Rad, 240f * Mathf.Deg2Rad);
            rol.z = new ParticleSystem.MinMaxCurve(-280f * Mathf.Deg2Rad, 280f * Mathf.Deg2Rad);

            ParticleSystem.CollisionModule collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.bounce = 0.26f;
            collision.dampen = 0.50f;
            collision.radiusScale = 0.65f;
            collision.collidesWith = (1 << 0) | (1 << 3);

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.68f), (0.10f, 1.00f), (0.76f, 0.96f), (1.00f, 0.00f)));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            List<Mesh> validMeshes = new List<Mesh>(6);
            for (int i = 0; i < chunkMeshes.Length; i++)
                if (chunkMeshes[i] != null) validMeshes.Add(chunkMeshes[i]);
            if (validMeshes.Count > 0) psr.SetMeshes(validMeshes.ToArray());
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.On;
            psr.receiveShadows = true;
            psr.renderingLayerMask = 1u;
            return ps;
        }

        private static ParticleSystem BuildBeat3GravelChips(Transform parent, Mesh[] rockMeshes, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, "PS_Beat3_GravelChips", new Vector3(0f, 0.06f, 0f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.32f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.015f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.62f, 1.02f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.8f, 3.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = 2.35f;
            main.startColor = Color.white;
            main.maxParticles = 16;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.000f, 5),
                new ParticleSystem.Burst(0.045f, 5),
                new ParticleSystem.Burst(0.095f, 3),
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(1.85f, 0.08f, 6.40f);

            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.Local;
            vol.x = ZeroCurve();
            vol.y = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 2.85f), (0.30f, 0.90f), (1.00f, 0.00f)));
            vol.z = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 6.40f), (0.32f, 2.60f), (1.00f, 0.30f)));
            vol.orbitalX = ZeroCurve();
            vol.orbitalY = ZeroCurve();
            vol.orbitalZ = ZeroCurve();
            vol.radial = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 2.05f), (0.35f, 0.90f), (1.00f, 0.15f)));

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.separateAxes = true;
            rol.x = new ParticleSystem.MinMaxCurve(-420f * Mathf.Deg2Rad, 420f * Mathf.Deg2Rad);
            rol.y = new ParticleSystem.MinMaxCurve(-420f * Mathf.Deg2Rad, 420f * Mathf.Deg2Rad);
            rol.z = new ParticleSystem.MinMaxCurve(-420f * Mathf.Deg2Rad, 420f * Mathf.Deg2Rad);

            ParticleSystem.CollisionModule collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.bounce = 0.34f;
            collision.dampen = 0.46f;
            collision.radiusScale = 0.65f;
            collision.collidesWith = (1 << 0) | (1 << 3);

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.85f), (0.12f, 1.00f), (0.76f, 1.00f), (1.00f, 0.00f)));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            List<Mesh> validMeshes = new List<Mesh>(3);
            for (int i = 0; i < rockMeshes.Length; i++)
                if (rockMeshes[i] != null) validMeshes.Add(rockMeshes[i]);
            if (validMeshes.Count > 0) psr.SetMeshes(validMeshes.ToArray());
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.On;
            psr.receiveShadows = true;
            psr.renderingLayerMask = 1u;
            return ps;
        }

        private static ParticleSystem BuildBeat4LingeringMist(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, "PS_Beat4_LingeringMist", new Vector3(0f, 0.48f, 0f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.45f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.12f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.85f, 2.50f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);
            main.startSize = new ParticleSystem.MinMaxCurve(2.30f, 3.80f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.maxParticles = 14;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.00f, 5),
                new ParticleSystem.Burst(0.14f, 4),
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(2.80f, 0.55f, 7.80f);

            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.World;
            vol.x = ZeroCurve();
            vol.y = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.42f), (0.50f, 0.35f), (1.00f, 0.18f)));
            vol.z = ZeroCurve();
            vol.orbitalX = ZeroCurve();
            vol.orbitalY = ZeroCurve();
            vol.orbitalZ = ZeroCurve();
            vol.radial = ZeroCurve();

            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.38f;
            noise.scrollSpeed = 0.25f;
            noise.quality = ParticleSystemNoiseQuality.Medium;

            ParticleSystem.TextureSheetAnimationModule tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 8;
            tsa.numTilesY = 8;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            tsa.cycleCount = 1;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.00f), (1.00f, 0.99f)));

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.68f), (0.35f, 1.05f), (1.00f, 1.38f)));

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(-18f * Mathf.Deg2Rad, 18f * Mathf.Deg2Rad);

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.0f), (0.16f, 1.0f), (0.65f, 0.85f), (1.00f, 0.0f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.sortingFudge = 2.0f;
            return ps;
        }

        private static ParticleSystem BuildBeat4FloatingMotes(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateChildParticleSystem(parent, "PS_Beat4_FloatingMotes", new Vector3(0f, 0.85f, 0f), Quaternion.identity);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.35f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.08f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.65f, 2.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.042f, 0.095f);
            main.startColor = Color.white;
            main.maxParticles = 48;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[]
            {
                new ParticleSystem.Burst(0.00f, 20),
                new ParticleSystem.Burst(0.08f, 14),
            });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(3.20f, 1.60f, 8.20f);

            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(5.5f);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;

            ParticleSystem.VelocityOverLifetimeModule vol = ps.velocityOverLifetime;
            vol.enabled = true;
            vol.space = ParticleSystemSimulationSpace.World;
            vol.x = ZeroCurve();
            vol.y = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.18f), (0.60f, 0.15f), (1.00f, 0.12f)));
            vol.z = ZeroCurve();
            vol.orbitalX = ZeroCurve();
            vol.orbitalY = ZeroCurve();
            vol.orbitalZ = ZeroCurve();
            vol.radial = ZeroCurve();

            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.42f;
            noise.frequency = 0.55f;
            noise.scrollSpeed = 0.35f;
            noise.damping = true;
            noise.octaveCount = 2;
            noise.quality = ParticleSystemNoiseQuality.Medium;

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.35f), (0.14f, 1.05f), (0.72f, 0.88f), (1.00f, 0.00f)));

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.0f), (0.10f, 1.0f), (0.72f, 0.88f), (1.00f, 0.0f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            ApplyVolumetricVertexStreams(psr);
            return ps;
        }

        private static ParticleSystem CreateChildParticleSystem(Transform parent, string name, Vector3 localPos, Quaternion localRot)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            return go.AddComponent<ParticleSystem>();
        }

        private static void ConfigureCustom1(
            ParticleSystem ps,
            AnimationCurve sweepCurve,
            AnimationCurve erosionCurve,
            AnimationCurve hdrCurve)
        {
            ParticleSystem.CustomDataModule custom = ps.customData;
            custom.enabled = true;
            custom.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
            custom.SetVectorComponentCount(ParticleSystemCustomData.Custom1, 4);
            custom.SetVector(ParticleSystemCustomData.Custom1, 0, new ParticleSystem.MinMaxCurve(1f, sweepCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 1, new ParticleSystem.MinMaxCurve(1f, erosionCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 2, new ParticleSystem.MinMaxCurve(1f, hdrCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 3, new ParticleSystem.MinMaxCurve(0f, 1f));
        }

        private static void ApplyVolumetricVertexStreams(ParticleSystemRenderer psr)
        {
            // UV2 fills TEXCOORD0.zw (4/4) so Custom1XYZW ALWAYS aligns cleanly to TEXCOORD1.xyzw without splitting!
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2,
                ParticleSystemVertexStream.Custom1XYZW,
            });
        }

        private static ParticleSystem.MinMaxCurve ZeroCurve() => new ParticleSystem.MinMaxCurve(1f, MakeCurve((0f, 0f), (1f, 0f)));

        private static AnimationCurve MakeCurve(params (float t, float v)[] keys)
        {
            Keyframe[] kfs = new Keyframe[keys.Length];
            for (int i = 0; i < keys.Length; i++) kfs[i] = new Keyframe(keys[i].t, keys[i].v);
            AnimationCurve curve = new AnimationCurve(kfs);
            for (int i = 0; i < kfs.Length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Auto);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Auto);
            }
            return curve;
        }

        private static ParticleSystem.MinMaxGradient MakeAlphaGradient(params (float t, float a)[] alphaKeys)
        {
            Gradient g = new Gradient();
            GradientAlphaKey[] aKeys = new GradientAlphaKey[alphaKeys.Length];
            for (int i = 0; i < alphaKeys.Length; i++) aKeys[i] = new GradientAlphaKey(alphaKeys[i].a, alphaKeys[i].t);
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, aKeys);
            return new ParticleSystem.MinMaxGradient(g);
        }

        private static Mesh LoadMeshFromFbx(string fbxPath)
        {
            Mesh direct = AssetDatabase.LoadAssetAtPath<Mesh>(fbxPath);
            if (direct != null) return direct;
            Object[] subs = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < subs.Length; i++)
                if (subs[i] is Mesh m) return m;
            Debug.LogError($"[WindMove1SetupTool] No Mesh found in {fbxPath}");
            return null;
        }

        #endregion

        #region 5. MovementGym Scene Wiring, Decal Layer Tagging & Missing-Script Console Cleanup

        public static void WireMovementGymScene(
            GameObject move1Prefab,
            GameObject shockCollarPrefab,
            GameObject groundFracturePrefab,
            bool interactive)
        {
            if (!File.Exists(MovementGymScenePath)) return;

            Scene activeScene = SceneManager.GetActiveScene();
            bool alreadyInGym = activeScene.IsValid() && activeScene.path == MovementGymScenePath;

            if (!alreadyInGym)
            {
                if (activeScene.isDirty && !interactive)
                {
                    Debug.LogWarning("[WindMove1SetupTool] Another scene has unsaved edits; run Tools -> Ethereal Star -> VFX -> Setup Wind Move 1 (Piercing Thrust) when ready.");
                    return;
                }
                if (activeScene.isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            }

            string prevScenePath = alreadyInGym ? null : activeScene.path;
            Scene gymScene = alreadyInGym
                ? activeScene
                : EditorSceneManager.OpenScene(MovementGymScenePath, OpenSceneMode.Single);

            int taggedFloors = 0;
            int isolatedActors = 0;
            int strippedMissingScripts = 0;
            int destroyedLegacyObjects = 0;

            GameObject[] roots = gymScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null) continue;

                if (root.name == "WindComboShowcase")
                {
                    Object.DestroyImmediate(root);
                    destroyedLegacyObjects++;
                    continue;
                }

                foreach (Transform tr in root.GetComponentsInChildren<Transform>(true))
                {
                    if (tr.name.StartsWith("Wind_Move1") || tr.name.StartsWith("WindMove1") || tr.name.StartsWith("WindCombo"))
                    {
                        int removed = GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tr.gameObject);
                        if (removed > 0)
                        {
                            strippedMissingScripts += removed;
                            EditorUtility.SetDirty(tr.gameObject);
                        }
                    }
                }

                if (root.name == "GymEnvironment")
                {
                    MeshRenderer[] envRenderers = root.GetComponentsInChildren<MeshRenderer>(true);
                    for (int r = 0; r < envRenderers.Length; r++)
                    {
                        MeshRenderer mr = envRenderers[r];
                        uint desired = mr.renderingLayerMask | GroundDecalRenderingLayerBit;
                        if (mr.renderingLayerMask != desired)
                        {
                            mr.renderingLayerMask = desired;
                            EditorUtility.SetDirty(mr);
                        }
                        taggedFloors++;
                    }
                }
                else if (root.name == "Player" || root.name == "GymActors")
                {
                    Renderer[] actorRenderers = root.GetComponentsInChildren<Renderer>(true);
                    for (int r = 0; r < actorRenderers.Length; r++)
                    {
                        Renderer rend = actorRenderers[r];
                        uint desired = rend.renderingLayerMask & ~GroundDecalRenderingLayerBit;
                        if (desired == 0u) desired = 1u;
                        if (rend.renderingLayerMask != desired)
                        {
                            rend.renderingLayerMask = desired;
                            EditorUtility.SetDirty(rend);
                        }
                        isolatedActors++;
                    }
                }
            }

            GameObject showcase = null;
            roots = gymScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == "WindMove1Showcase")
                {
                    showcase = roots[i];
                    break;
                }
            }
            if (showcase == null)
            {
                showcase = new GameObject("WindMove1Showcase");
                SceneManager.MoveGameObjectToScene(showcase, gymScene);
            }

            WindMove1Runner runner = showcase.GetComponent<WindMove1Runner>();
            if (runner == null) runner = showcase.AddComponent<WindMove1Runner>();
            runner.Move1Prefab = move1Prefab;
            runner.ShockCollarPrefab = shockCollarPrefab;
            runner.GroundFracturePrefab = groundFracturePrefab;
            EditorUtility.SetDirty(runner);

            WindMove1GymTrigger trigger = showcase.GetComponent<WindMove1GymTrigger>();
            if (trigger == null) trigger = showcase.AddComponent<WindMove1GymTrigger>();
            EditorUtility.SetDirty(trigger);

            EditorSceneManager.MarkSceneDirty(gymScene);
            EditorSceneManager.SaveScene(gymScene);

            Debug.Log($"[WindMove1SetupTool] Wired MovementGym.unity: {taggedFloors} floor renderers tagged, {isolatedActors} actor renderers isolated, {destroyedLegacyObjects} legacy WindComboShowcase removed, {strippedMissingScripts} missing scripts cleaned.");

            if (!string.IsNullOrEmpty(prevScenePath) && prevScenePath != MovementGymScenePath)
            {
                EditorSceneManager.OpenScene(prevScenePath, OpenSceneMode.Single);
            }
        }

        #endregion

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            string leaf = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
