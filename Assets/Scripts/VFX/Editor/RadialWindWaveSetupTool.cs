using System.Collections.Generic;
using System.IO;
using EtherealStar.DevGym;
using EtherealStar.Locomotion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace EtherealStar.Vfx.Editor
{
    /// <summary>
    /// Enforces deterministic linear, uncompressed, U-Repeat / V-Clamp import settings for the
    /// channel-packed 2048x512 anime radial wind/smoke strip textures.
    /// </summary>
    public sealed class RadialWindWaveAssetPostprocessor : AssetPostprocessor
    {
        private const string TexturesPrefix = "Assets/VFX/RadialWindWave/Textures/";
        private const string RawPrefix = "Assets/VFX/RadialWindWave/Textures/Raw/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(TexturesPrefix) || !assetPath.EndsWith(".png")) return;
            if (assetPath.StartsWith(RawPrefix)) return;

            TextureImporter importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false; // Linear channel-packed R=Erosion, G=Cel, B=Breakup, A=Mask
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.wrapModeU = TextureWrapMode.Repeat;
            importer.wrapModeV = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
        }
    }

    /// <summary>
    /// Authoring &amp; wiring tool for the reusable 2D-Strip-to-3D Anime Radial Wind Wave system
    /// (<c>Assets/VFX/RadialWindWave/</c>):
    ///   - Builds &amp; saves the 56x6 unwelded-seam flared 3D ring mesh (<c>SM_RadialWindWaveRing.asset</c>)
    ///   - Configures linear U-Repeat / V-Clamp imports on the generated &amp; channel-packed 2048x512 strips
    ///   - Builds matte 2-tone cel materials (<c>M_RadialWindWave_InnerFast.mat</c>, <c>M_RadialWindWave_OuterHeavy.mat</c>)
    ///   - Assembles <c>VFX_AnimeRadialWindWave.prefab</c> (World space, dual Shuriken Mesh rings, exact Custom1.xyzw streams)
    ///   - Ensures <c>PC_RPAsset.asset</c> keeps <c>m_RequireDepthTexture = true</c> for orthographic-safe floor depth fade
    ///   - Wires standalone preview host <c>RadialWindWavePreview</c> (<c>[3 / O]</c>, <c>[Shift+3 / Shift+O]</c>) into <c>MovementGym.unity</c>
    /// </summary>
    [InitializeOnLoad]
    public static class RadialWindWaveSetupTool
    {
        public const string RootDir = "Assets/VFX/RadialWindWave";
        public const string MeshesDir = RootDir + "/Meshes";
        public const string TexturesDir = RootDir + "/Textures";
        public const string RawTexturesDir = TexturesDir + "/Raw";
        public const string ShadersDir = RootDir + "/Shaders";
        public const string MaterialsDir = RootDir + "/Materials";
        public const string PrefabsDir = RootDir + "/Prefabs";

        public const string RingMeshPath = MeshesDir + "/SM_RadialWindWaveRing.asset";
        public const string VerticalRingMeshPath = MeshesDir + "/SM_RadialWindWaveRing_Vertical.asset";
        public const string RawInnerStripPath = RawTexturesDir + "/Raw_WindTear_InnerStrip.png";
        public const string RawOuterStripPath = RawTexturesDir + "/Raw_AirDustSkirt_OuterStrip.png";
        public const string InnerStripTexPath = TexturesDir + "/T_AnimeWindTearStrip_2048x512.png";
        public const string OuterStripTexPath = TexturesDir + "/T_AnimeDustSkirtStrip_2048x512.png";

        public const string ShaderPath = ShadersDir + "/StylizedRadialSmokeRing.shader";
        public const string ShaderName = "Stylized/Radial Smoke Ring";
        public const string BlitzSmearShaderPath = ShadersDir + "/StylizedSpeedBlitzSmear.shader";
        public const string BlitzSmearShaderName = "Stylized/Speed Blitz Smear";

        public const string InnerMaterialPath = MaterialsDir + "/M_RadialWindWave_InnerFast.mat";
        public const string OuterMaterialPath = MaterialsDir + "/M_RadialWindWave_OuterHeavy.mat";
        public const string BlitzSmearMaterialPath = MaterialsDir + "/M_SpeedBlitzSmear.mat";
        public const string PrefabPath = PrefabsDir + "/VFX_AnimeRadialWindWave.prefab";

        public const string RpAssetPath = "Assets/Settings/PC_RPAsset.asset";
        public const string MovementGymScenePath = "Assets/Scenes/MovementGym.unity";
        public const string IslandScenePath = "Assets/Scenes/Island.unity";
        public const string NikoPrefabPath = "Assets/Characters/Niko/Prefabs/Niko.prefab";
        public const string PreviewHostObjectName = "RadialWindWavePreview";

        private const string LegacySetupMarkerPathV1 = RootDir + "/.radial-wind-wave-v1";
        private const string LegacySetupMarkerPathV2 = RootDir + "/.radial-wind-wave-v2";
        private const string LegacySetupMarkerPathV3 = RootDir + "/.radial-wind-wave-v3";
        private const string LegacySetupMarkerPathV4 = RootDir + "/.radial-wind-wave-v4";
        private const string LegacySetupMarkerPathV5 = RootDir + "/.radial-wind-wave-v5";
        private const string LegacySetupMarkerPathV6 = RootDir + "/.radial-wind-wave-v6";
        public const string SetupMarkerPath = RootDir + "/.radial-wind-wave-v7";
        private const string SessionKey = "RadialWindWaveSetupTool.V7";

        private static bool pendingAutoSetup;
        private static bool isRunning;

        static RadialWindWaveSetupTool()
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
            if (!scene.IsValid() || scene.path != MovementGymScenePath) return;
            ScheduleAutoSetup();
        }

        private static void PollAutoSetup()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                // Keep polling until Edit Mode is idle (never silently drop setup on compile or Play Mode!)
                return;
            }

            EditorApplication.update -= PollAutoSetup;
            pendingAutoSetup = false;

            if (IsSetupUpToDate())
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
                Material innerMat = AssetDatabase.LoadAssetAtPath<Material>(InnerMaterialPath);
                Material outerMat = AssetDatabase.LoadAssetAtPath<Material>(OuterMaterialPath);
                EnsureActiveMovementGymWired(prefab, innerMat, outerMat);
                SessionState.SetBool(SessionKey, true);
                return;
            }

            SetupRadialWindWave(interactive: false);
            SessionState.SetBool(SessionKey, true);
        }

        public static bool IsSetupUpToDate()
        {
            if (!File.Exists(SetupMarkerPath)) return false;

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Mesh ringMesh = AssetDatabase.LoadAssetAtPath<Mesh>(RingMeshPath);
            Mesh verticalMesh = AssetDatabase.LoadAssetAtPath<Mesh>(VerticalRingMeshPath);
            Material innerMat = AssetDatabase.LoadAssetAtPath<Material>(InnerMaterialPath);
            Material outerMat = AssetDatabase.LoadAssetAtPath<Material>(OuterMaterialPath);
            Material smearMat = AssetDatabase.LoadAssetAtPath<Material>(BlitzSmearMaterialPath);
            if (prefab == null || ringMesh == null || verticalMesh == null || innerMat == null || outerMat == null || smearMat == null)
            {
                return false;
            }

            if (AssetDatabase.LoadAssetAtPath<Texture2D>(InnerStripTexPath) == null ||
                AssetDatabase.LoadAssetAtPath<Texture2D>(OuterStripTexPath) == null)
            {
                return false;
            }

            // Confirm meshes carry ZERO Float32 vertex colors, generous v7 bounds, and Mach-cone Z profile (V=0 lip +Z > V=1 tail -Z)
            if (ringMesh.colors.Length > 0 || verticalMesh.colors.Length > 0) return false;
            if (verticalMesh.bounds.size.x < 6.5f) return false;
            Vector3[] vVerts = verticalMesh.vertices;
            if (vVerts == null || vVerts.Length < 2 || vVerts[0].z <= vVerts[vVerts.Length - 1].z) return false;

            // Confirm prefab uses v7 explosive radial scale (startSizeX >= 2.0) while keeping sleek axial Z <= 1.10 & smooth 0-alpha fade by t=0.95
            ParticleSystem[] systems = prefab.GetComponentsInChildren<ParticleSystem>(true);
            if (systems == null || systems.Length < 2) return false;
            List<ParticleSystemVertexStream> streams = new(8);
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i].main.simulationSpace != ParticleSystemSimulationSpace.Local) return false;
                if (systems[i].main.startLifetime.constant > 0.39f) return false;
                if (systems[i].main.startSizeX.constant < 2.00f) return false;
                if (systems[i].main.startSizeZ.constant > 1.12f) return false;
                ParticleSystem.ColorOverLifetimeModule colMod = systems[i].colorOverLifetime;
                if (!colMod.enabled || colMod.color.gradient == null || colMod.color.gradient.Evaluate(0.95f).a > 0.005f) return false;

                ParticleSystemRenderer psr = systems[i].GetComponent<ParticleSystemRenderer>();
                if (psr == null || psr.mesh != verticalMesh || psr.enableGPUInstancing) return false;
                streams.Clear();
                psr.GetActiveVertexStreams(streams);
                if (!streams.Contains(ParticleSystemVertexStream.UV2)) return false;
            }

            if (innerMat.GetFloat("_Opacity") > 0.72f || outerMat.GetFloat("_Opacity") > 0.52f) return false;
            if (!innerMat.HasProperty("_BaseFadeEnd") || innerMat.GetFloat("_BaseFadeEnd") < 0.08f) return false;

            return true;
        }

        private static void EnsureActiveMovementGymWired(GameObject prefab, Material innerMat, Material outerMat)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || activeScene.path != MovementGymScenePath) return;
            if (IsMovementGymWired(activeScene)) return;
            WireMovementGymPreviewAndPunchDriver(prefab, innerMat, outerMat, interactive: false);
        }

        private static bool IsMovementGymWired(Scene gymScene)
        {
            bool hasTrigger = false;
            bool hasRunner = false;
            bool allPunchDriversWired = true;
            GameObject[] roots = gymScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (!hasTrigger && roots[i].GetComponentInChildren<RadialWindWaveGymTrigger>(true) != null)
                {
                    hasTrigger = true;
                }
                if (!hasRunner)
                {
                    RadialWindWaveRunner runner = roots[i].GetComponentInChildren<RadialWindWaveRunner>(true);
                    if (runner != null && runner.RadialWindWavePrefab != null)
                    {
                        hasRunner = true;
                    }
                }
                MeleeImpactVfxDriver[] drivers = roots[i].GetComponentsInChildren<MeleeImpactVfxDriver>(true);
                for (int d = 0; d < drivers.Length; d++)
                {
                    if (drivers[d].RadialWaveInnerMaterial == null || drivers[d].RadialWaveOuterMaterial == null)
                    {
                        allPunchDriversWired = false;
                    }
                }
            }
            return hasTrigger && hasRunner && allPunchDriversWired;
        }

        [MenuItem("Tools/Ethereal Star/VFX/Setup Radial Wind Wave VFX")]
        public static void MenuSetupRadialWindWave()
        {
            SetupRadialWindWave(interactive: true);
        }

        public static GameObject SetupRadialWindWave(bool interactive)
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                ScheduleAutoSetup();
                return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            }

            if (isRunning)
            {
                return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            }

            isRunning = true;
            try
            {
                EnsureFolder(MeshesDir);
                EnsureFolder(TexturesDir);
                EnsureFolder(ShadersDir);
                EnsureFolder(MaterialsDir);
                EnsureFolder(PrefabsDir);

                if (File.Exists(LegacySetupMarkerPathV1)) File.Delete(LegacySetupMarkerPathV1);
                if (File.Exists(LegacySetupMarkerPathV2)) File.Delete(LegacySetupMarkerPathV2);
                if (File.Exists(LegacySetupMarkerPathV3)) File.Delete(LegacySetupMarkerPathV3);
                if (File.Exists(LegacySetupMarkerPathV4)) File.Delete(LegacySetupMarkerPathV4);
                if (File.Exists(LegacySetupMarkerPathV5)) File.Delete(LegacySetupMarkerPathV5);
                if (File.Exists(LegacySetupMarkerPathV6)) File.Delete(LegacySetupMarkerPathV6);

                EnsureUrpDepthTextureConfigured();
                EnsureTextureImportSettings();

                BuildOrUpdateRingMeshAsset();
                Mesh verticalMesh = BuildOrUpdateVerticalRingMeshAsset();
                BuildMaterials(out Material innerMat, out Material outerMat);
                EnsureSpeedBlitzSmearMaterial();
                GameObject prefab = BuildPrefab(verticalMesh, innerMat, outerMat);

                WireNikoPrefabPunchDriver(innerMat, outerMat);
                WireMovementGymPreviewAndPunchDriver(prefab, innerMat, outerMat, interactive);
                WireOptionalScenePunchDriver(IslandScenePath, innerMat, outerMat, interactive);

                File.WriteAllText(SetupMarkerPath, "radial-wind-wave-v7-explosive-scale-and-blitz-smear\n");
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Debug.Log("[RadialWindWaveSetupTool] v7 ready: Explosive ~1.7x radial blast scale with sleek v6 air-cut profile, smooth 0-alpha fade by t=0.94, and M_SpeedBlitzSmear material.");
                return prefab;
            }
            finally
            {
                isRunning = false;
            }
        }

        private static void EnsureUrpDepthTextureConfigured()
        {
            UniversalRenderPipelineAsset rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(RpAssetPath);
            if (rp == null) return;
            SerializedObject so = new(rp);
            SerializedProperty reqDepth = so.FindProperty("m_RequireDepthTexture");
            if (reqDepth != null && !reqDepth.boolValue)
            {
                reqDepth.boolValue = true;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rp);
            }
        }

        private static void EnsureTextureImportSettings()
        {
            string[] paths = { InnerStripTexPath, OuterStripTexPath };
            for (int i = 0; i < paths.Length; i++)
            {
                if (!File.Exists(paths[i])) continue;
                TextureImporter ti = AssetImporter.GetAtPath(paths[i]) as TextureImporter;
                if (ti == null) continue;

                bool dirty = ti.textureType != TextureImporterType.Default ||
                             ti.sRGBTexture ||
                             ti.alphaSource != TextureImporterAlphaSource.FromInput ||
                             ti.alphaIsTransparency ||
                             ti.wrapModeU != TextureWrapMode.Repeat ||
                             ti.wrapModeV != TextureWrapMode.Clamp ||
                             ti.filterMode != FilterMode.Bilinear ||
                             !ti.mipmapEnabled ||
                             ti.textureCompression != TextureImporterCompression.Uncompressed ||
                             ti.npotScale != TextureImporterNPOTScale.None;

                if (dirty)
                {
                    ti.textureType = TextureImporterType.Default;
                    ti.sRGBTexture = false;
                    ti.alphaSource = TextureImporterAlphaSource.FromInput;
                    ti.alphaIsTransparency = false;
                    ti.wrapModeU = TextureWrapMode.Repeat;
                    ti.wrapModeV = TextureWrapMode.Clamp;
                    ti.filterMode = FilterMode.Bilinear;
                    ti.mipmapEnabled = true;
                    ti.textureCompression = TextureImporterCompression.Uncompressed;
                    ti.npotScale = TextureImporterNPOTScale.None;
                    ti.SaveAndReimport();
                }
            }
        }

        private static Mesh BuildOrUpdateRingMeshAsset()
        {
            Mesh generated = RadialStripRingMeshBuilder.BuildFlaredRingMesh(
                RadialStripRingMeshBuilder.DefaultRadialSegments,
                RadialStripRingMeshBuilder.DefaultVerticalRings,
                "SM_RadialWindWaveRing");

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(RingMeshPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(generated, RingMeshPath);
                EditorUtility.SetDirty(generated);
                return generated;
            }

            EditorUtility.CopySerialized(generated, existing);
            Object.DestroyImmediate(generated);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static Mesh BuildOrUpdateVerticalRingMeshAsset()
        {
            Mesh generated = RadialStripRingMeshBuilder.BuildVerticalFlaredRingMesh(
                RadialStripRingMeshBuilder.DefaultRadialSegments,
                RadialStripRingMeshBuilder.DefaultVerticalRings,
                "SM_RadialWindWaveRing_Vertical");

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(VerticalRingMeshPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(generated, VerticalRingMeshPath);
                EditorUtility.SetDirty(generated);
                return generated;
            }

            EditorUtility.CopySerialized(generated, existing);
            Object.DestroyImmediate(generated);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void BuildMaterials(out Material innerMat, out Material outerMat)
        {
            Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath) ?? Shader.Find(ShaderName);
            if (shader == null)
            {
                Debug.LogError($"[RadialWindWaveSetupTool] Missing shader '{ShaderName}' at {ShaderPath}.");
            }

            Texture2D innerTex = AssetDatabase.LoadAssetAtPath<Texture2D>(InnerStripTexPath);
            Texture2D outerTex = AssetDatabase.LoadAssetAtPath<Texture2D>(OuterStripTexPath);

            // InnerFast: Crisp pale anime white sheared wind-tear ribbon (airy 0.64 peak opacity, clean 0.16m floor fade)
            innerMat = LoadOrCreateMaterial(InnerMaterialPath, shader);
            innerMat.SetTexture("_MainTex", innerTex);
            innerMat.SetColor("_HighlightColor", new Color(1.00f, 1.00f, 0.99f, 1.0f));
            innerMat.SetColor("_ShadowColor", new Color(0.88f, 0.89f, 0.91f, 1.0f));
            innerMat.SetColor("_OutlineColor", new Color(0.48f, 0.50f, 0.54f, 1.0f));
            innerMat.SetFloat("_WhiteBoost", 1.16f);
            innerMat.SetFloat("_OutlineWidth", 0.020f);
            innerMat.SetFloat("_OutlineStrength", 0.30f);
            innerMat.SetFloat("_Opacity", 0.64f);
            innerMat.SetFloat("_EdgeSoftness", 0.065f);
            innerMat.SetFloat("_CurlAmount", 0.22f);
            innerMat.SetFloat("_VScrollAmount", 0.22f);
            innerMat.SetFloat("_USwirlAmount", 0.14f);
            innerMat.SetFloat("_BaseFadeEnd", 0.15f);
            innerMat.SetFloat("_TopGuardStart", 0.82f);
            innerMat.SetFloat("_DepthFadeDistance", 0.16f);
            innerMat.SetFloat("_BackFaceAlphaMul", 0.72f);
            innerMat.SetFloat("_BackFaceShadowShift", 0.10f);
            innerMat.SetFloat("_UseMpbOverride", 0.0f);
            innerMat.SetFloat("_AlphaMul", 1.0f);
            innerMat.renderQueue = 3028;
            EditorUtility.SetDirty(innerMat);

            // OuterHeavy: Translucent cool slate-tinted wind/dust skirt (0.45 peak opacity, feathered breakup, 0.16m floor fade)
            outerMat = LoadOrCreateMaterial(OuterMaterialPath, shader);
            outerMat.SetTexture("_MainTex", outerTex);
            outerMat.SetColor("_HighlightColor", new Color(0.98f, 0.99f, 1.00f, 1.0f));
            outerMat.SetColor("_ShadowColor", new Color(0.76f, 0.79f, 0.84f, 1.0f));
            outerMat.SetColor("_OutlineColor", new Color(0.40f, 0.43f, 0.48f, 1.0f));
            outerMat.SetFloat("_WhiteBoost", 1.14f);
            outerMat.SetFloat("_OutlineWidth", 0.022f);
            outerMat.SetFloat("_OutlineStrength", 0.34f);
            outerMat.SetFloat("_Opacity", 0.45f);
            outerMat.SetFloat("_EdgeSoftness", 0.080f);
            outerMat.SetFloat("_CurlAmount", 0.28f);
            outerMat.SetFloat("_VScrollAmount", 0.26f);
            outerMat.SetFloat("_USwirlAmount", -0.06f);
            outerMat.SetFloat("_BaseFadeEnd", 0.18f);
            outerMat.SetFloat("_TopGuardStart", 0.82f);
            outerMat.SetFloat("_DepthFadeDistance", 0.16f);
            outerMat.SetFloat("_BackFaceAlphaMul", 0.68f);
            outerMat.SetFloat("_BackFaceShadowShift", 0.14f);
            outerMat.SetFloat("_UseMpbOverride", 0.0f);
            outerMat.SetFloat("_AlphaMul", 1.0f);
            outerMat.renderQueue = 3024;
            EditorUtility.SetDirty(outerMat);
        }

        public static Material EnsureSpeedBlitzSmearMaterial()
        {
            EnsureFolder(MaterialsDir);
            Shader smearShader = AssetDatabase.LoadAssetAtPath<Shader>(BlitzSmearShaderPath) ?? Shader.Find(BlitzSmearShaderName);
            if (smearShader == null)
            {
                Debug.LogError($"[RadialWindWaveSetupTool] Missing shader '{BlitzSmearShaderName}' at {BlitzSmearShaderPath}.");
                return null;
            }

            Material mat = LoadOrCreateMaterial(BlitzSmearMaterialPath, smearShader);
            mat.SetColor("_CoreColor", new Color(0.96f, 0.98f, 1.00f, 1.0f));
            mat.SetColor("_TailColor", new Color(0.64f, 0.70f, 0.79f, 1.0f));
            mat.SetColor("_SilhouetteColor", new Color(0.28f, 0.33f, 0.42f, 1.0f));
            mat.SetColor("_RimColor", new Color(1.00f, 1.00f, 1.00f, 1.0f));
            mat.SetFloat("_SmearLength", 2.00f);
            mat.SetFloat("_SmearFade", 0.78f);
            mat.SetFloat("_SpikeSharpness", 3.0f);
            mat.SetFloat("_SpikeDensity", 12.5f);
            mat.SetFloat("_BlurStretch", 1.0f);
            mat.SetFloat("_LateralSquash", 1.0f);
            mat.renderQueue = 3018;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildPrefab(Mesh verticalRingMesh, Material innerMat, Material outerMat)
        {
            GameObject root = new("VFX_AnimeRadialWindWave");
            try
            {
                BuildInnerFastRing(root.transform, verticalRingMesh, innerMat);
                BuildOuterHeavyRing(root.transform, verticalRingMesh, outerMat);
                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void BuildInnerFastRing(Transform parent, Mesh verticalRingMesh, Material mat)
        {
            // v7 Explosive ~1.68x supersonic blast reach (~3.17m peak radius) while keeping v6's sleek ~0.98m air-slice depth!
            // Snaps to ~87% of peak diameter within the first 2-4 frames (t=0.16 / ~0.038s), then dissolves invisibly by t=0.94.
            ParticleSystem ps = CreateChildPs(parent, RadialWindWaveRunner.InnerFastChildName);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.30f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.00f;
            main.startLifetime = 0.24f;
            main.startSpeed = 0f;
            main.startSize3D = true;
            // Mesh CrestRadius=1.25 -> 2.15 * 1.18 * 1.25 = 3.17m explosive radius (~1.72x v6); Z stays sleek 0.94 * 1.10 * 0.95 = 0.98m!
            main.startSizeX = 2.15f;
            main.startSizeY = 2.15f;
            main.startSizeZ = 0.94f;
            main.startRotation3D = true;
            main.startRotationX = 0f;
            main.startRotationY = 0f;
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.maxParticles = 2;

            ConfigureSingleBurst(ps, 1);
            DisableShape(ps);

            // Sharpened Frame-1 explosive EaseOutExpo: 0.26 -> 1.06 (87% of peak spread!) by t=0.16 (~3 frames), then coasts to 1.18
            AnimationCurve radCurve = MakeSmoothCurve((0.00f, 0.26f), (0.04f, 0.76f), (0.09f, 0.96f), (0.16f, 1.06f), (0.50f, 1.14f), (1.00f, 1.18f));
            AnimationCurve axialCurve = MakeLinearCurve((0.00f, 0.56f), (0.12f, 1.10f), (0.48f, 0.84f), (1.00f, 0.52f));
            ConfigureSizeOverLifetime3D(ps, radCurve, radCurve, axialCurve);

            // Snappy Z-axis wind shear twist
            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.separateAxes = true;
            rol.x = 0f;
            rol.y = 0f;
            rol.z = 68f * Mathf.Deg2Rad;

            // Instant snap-in (0->1 by 4%), brief hold to 18%, smooth fade to strictly 0.0 by 94% (100% invisible before death!)
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.00f), (0.04f, 1.00f), (0.18f, 1.00f), (0.50f, 0.48f), (0.78f, 0.12f), (0.94f, 0.00f), (1.00f, 0.00f));

            // Custom1: x = Erosion sweeping early & past 1.0 (0.08 -> 1.08 by t=0.94 so every last wisp dissolves smoothly!)
            ConfigureCustom1(
                ps,
                erosionCurve: MakeLinearCurve((0.00f, 0.08f), (0.16f, 0.24f), (0.46f, 0.56f), (0.78f, 0.88f), (0.94f, 1.08f), (1.00f, 1.10f)),
                curlCurve: MakeLinearCurve((0.00f, 0.00f), (0.20f, 0.46f), (1.00f, 1.00f)),
                wobbleCurve: MakeLinearCurve((0.00f, 0.08f), (0.30f, 0.14f), (1.00f, 0.18f)));

            ConfigureRingRenderer(ps.GetComponent<ParticleSystemRenderer>(), verticalRingMesh, mat, sortingFudge: -1f);
        }

        private static void BuildOuterHeavyRing(Transform parent, Mesh verticalRingMesh, Material mat)
        {
            // v7 Explosive ~1.70x translucent outer cool-slate wind/dust shock skirt (~4.12m peak radius x sleek ~0.79m axial slice!)
            ParticleSystem ps = CreateChildPs(parent, RadialWindWaveRunner.OuterHeavyChildName);
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.40f;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = 0.018f;
            main.startLifetime = 0.34f;
            main.startSpeed = 0f;
            main.startSize3D = true;
            // Mesh CrestRadius=1.25 -> 2.75 * 1.20 * 1.25 = 4.125m explosive radius (~1.72x v6); Z stays thin 0.78 * 1.06 * 0.95 = 0.79m!
            main.startSizeX = 2.75f;
            main.startSizeY = 2.75f;
            main.startSizeZ = 0.78f;
            main.startRotation3D = true;
            main.startRotationX = 0f;
            main.startRotationY = 0f;
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = Color.white;
            main.maxParticles = 2;

            ConfigureSingleBurst(ps, 1);
            DisableShape(ps);

            // Sharpened Frame-1 explosive EaseOutExpo: 0.28 -> 1.08 (87% of peak spread!) by t=0.16 (~3-4 frames), then thins out
            AnimationCurve radCurve = MakeSmoothCurve((0.00f, 0.28f), (0.04f, 0.78f), (0.09f, 0.98f), (0.16f, 1.08f), (0.50f, 1.16f), (1.00f, 1.20f));
            AnimationCurve axialCurve = MakeLinearCurve((0.00f, 0.56f), (0.12f, 1.06f), (0.48f, 0.78f), (1.00f, 0.48f));
            ConfigureSizeOverLifetime3D(ps, radCurve, radCurve, axialCurve);

            // Smooth fade-out reaching strictly 0.0 at t=0.94 (zero pop-off!)
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.00f), (0.04f, 1.00f), (0.18f, 1.00f), (0.50f, 0.48f), (0.78f, 0.12f), (0.94f, 0.00f), (1.00f, 0.00f));

            ConfigureCustom1(
                ps,
                erosionCurve: MakeLinearCurve((0.00f, 0.10f), (0.18f, 0.28f), (0.48f, 0.60f), (0.80f, 0.90f), (0.94f, 1.08f), (1.00f, 1.10f)),
                curlCurve: MakeLinearCurve((0.00f, 0.00f), (0.22f, 0.48f), (1.00f, 1.00f)),
                wobbleCurve: MakeLinearCurve((0.00f, 0.12f), (0.35f, 0.20f), (1.00f, 0.26f)));

            ConfigureRingRenderer(ps.GetComponent<ParticleSystemRenderer>(), verticalRingMesh, mat, sortingFudge: 1f);
        }

        private static ParticleSystem CreateChildPs(Transform parent, string name)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.AddComponent<ParticleSystem>();
        }

        private static void ConfigureSingleBurst(ParticleSystem ps, short count)
        {
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0.0f, count) });
        }

        private static void DisableShape(ParticleSystem ps)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;
            shape.useMeshColors = false;
        }

        private static void ConfigureSizeOverLifetime3D(
            ParticleSystem ps,
            AnimationCurve xCurve,
            AnimationCurve yCurve,
            AnimationCurve zCurve)
        {
            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.separateAxes = true;
            sol.x = new ParticleSystem.MinMaxCurve(1f, xCurve);
            sol.y = new ParticleSystem.MinMaxCurve(1f, yCurve);
            sol.z = new ParticleSystem.MinMaxCurve(1f, zCurve);
        }

        private static void ConfigureCustom1(
            ParticleSystem ps,
            AnimationCurve erosionCurve,
            AnimationCurve curlCurve,
            AnimationCurve wobbleCurve)
        {
            ParticleSystem.CustomDataModule custom = ps.customData;
            custom.enabled = true;
            custom.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
            custom.SetVectorComponentCount(ParticleSystemCustomData.Custom1, 4);
            custom.SetVector(ParticleSystemCustomData.Custom1, 0, new ParticleSystem.MinMaxCurve(1f, erosionCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 1, new ParticleSystem.MinMaxCurve(1f, curlCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 2, new ParticleSystem.MinMaxCurve(1f, wobbleCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 3, new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f));
        }

        private static void ConfigureRingRenderer(ParticleSystemRenderer psr, Mesh ringMesh, Material mat, float sortingFudge)
        {
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = ringMesh;
            psr.sharedMaterial = mat;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.enableGPUInstancing = false;
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            psr.sortingFudge = sortingFudge;
            psr.renderingLayerMask = 1u;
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

        private static AnimationCurve MakeSmoothCurve(params (float t, float v)[] pts)
        {
            Keyframe[] keys = new Keyframe[pts.Length];
            for (int i = 0; i < pts.Length; i++) keys[i] = new Keyframe(pts[i].t, pts[i].v);
            AnimationCurve c = new(keys);
            for (int i = 0; i < keys.Length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(c, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(c, i, AnimationUtility.TangentMode.ClampedAuto);
            }
            return c;
        }

        private static AnimationCurve MakeLinearCurve(params (float t, float v)[] pts)
        {
            Keyframe[] keys = new Keyframe[pts.Length];
            for (int i = 0; i < pts.Length; i++) keys[i] = new Keyframe(pts[i].t, pts[i].v);
            AnimationCurve c = new(keys);
            for (int i = 0; i < keys.Length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(c, i, AnimationUtility.TangentMode.Linear);
                AnimationUtility.SetKeyRightTangentMode(c, i, AnimationUtility.TangentMode.Linear);
            }
            return c;
        }

        private static ParticleSystem.MinMaxGradient MakeAlphaGradient(params (float t, float a)[] alphaKeys)
        {
            Gradient g = new();
            GradientAlphaKey[] aKeys = new GradientAlphaKey[alphaKeys.Length];
            for (int i = 0; i < alphaKeys.Length; i++) aKeys[i] = new GradientAlphaKey(alphaKeys[i].a, alphaKeys[i].t);
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, aKeys);
            return new ParticleSystem.MinMaxGradient(g);
        }

        private static Material LoadOrCreateMaterial(string assetPath, Shader shader)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (shader != null && mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        private static void WireNikoPrefabPunchDriver(Material innerMat, Material outerMat)
        {
            if (innerMat == null || outerMat == null || !File.Exists(NikoPrefabPath)) return;

            GameObject contents = PrefabUtility.LoadPrefabContents(NikoPrefabPath);
            try
            {
                MeleeImpactVfxDriver[] drivers = contents.GetComponentsInChildren<MeleeImpactVfxDriver>(true);
                if (drivers.Length > 0)
                {
                    for (int i = 0; i < drivers.Length; i++)
                    {
                        drivers[i].ConfigureRadialWaveMaterials(innerMat, outerMat);
                        SerializedObject driverSo = new(drivers[i]);
                        SerializedProperty opProp = driverSo.FindProperty("radialWaveOpacity");
                        if (opProp != null && opProp.floatValue < 0.94f)
                        {
                            opProp.floatValue = 0.96f;
                            driverSo.ApplyModifiedPropertiesWithoutUndo();
                        }
                        EditorUtility.SetDirty(drivers[i]);
                    }
                    PrefabUtility.SaveAsPrefabAsset(contents, NikoPrefabPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void WireOptionalScenePunchDriver(string scenePath, Material innerMat, Material outerMat, bool interactive)
        {
            if (innerMat == null || outerMat == null || !File.Exists(scenePath)) return;

            Scene active = SceneManager.GetActiveScene();
            bool alreadyOpen = active.IsValid() && active.path == scenePath;
            if (!alreadyOpen && active.isDirty) return;

            string prevScenePath = active.IsValid() ? active.path : null;
            Scene scene = alreadyOpen ? active : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            try
            {
                if (BindScenePunchDrivers(scene, innerMat, outerMat))
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }
            finally
            {
                if (!alreadyOpen && !string.IsNullOrEmpty(prevScenePath) && prevScenePath != scenePath && File.Exists(prevScenePath))
                {
                    EditorSceneManager.OpenScene(prevScenePath, OpenSceneMode.Single);
                }
            }
        }

        private static bool BindScenePunchDrivers(Scene scene, Material innerMat, Material outerMat)
        {
            if (innerMat == null || outerMat == null) return false;
            bool changed = false;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                MeleeImpactVfxDriver[] drivers = roots[i].GetComponentsInChildren<MeleeImpactVfxDriver>(true);
                for (int d = 0; d < drivers.Length; d++)
                {
                    if (drivers[d].RadialWaveInnerMaterial != innerMat || drivers[d].RadialWaveOuterMaterial != outerMat)
                    {
                        drivers[d].ConfigureRadialWaveMaterials(innerMat, outerMat);
                        SerializedObject driverSo = new(drivers[d]);
                        SerializedProperty opProp = driverSo.FindProperty("radialWaveOpacity");
                        if (opProp != null && opProp.floatValue < 0.94f)
                        {
                            opProp.floatValue = 0.96f;
                            driverSo.ApplyModifiedPropertiesWithoutUndo();
                        }
                        EditorUtility.SetDirty(drivers[d]);
                        changed = true;
                    }
                }
            }
            return changed;
        }

        private static void WireMovementGymPreviewAndPunchDriver(GameObject prefab, Material innerMat, Material outerMat, bool interactive)
        {
            if (prefab == null || !File.Exists(MovementGymScenePath)) return;

            Scene active = SceneManager.GetActiveScene();
            bool alreadyOpen = active.IsValid() && active.path == MovementGymScenePath;

            if (!alreadyOpen && active.isDirty && !interactive)
            {
                Debug.LogWarning("[RadialWindWaveSetupTool] Active scene has unsaved edits; run Tools -> Ethereal Star -> VFX -> Setup Radial Wind Wave VFX when ready.");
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

                RadialWindWaveRunner runner = host.GetComponent<RadialWindWaveRunner>() ?? host.AddComponent<RadialWindWaveRunner>();
                runner.Configure(prefab);

                CharacterLocomotionController loco = FindPlayerLocomotion(scene);
                RadialWindWaveGymTrigger trigger = host.GetComponent<RadialWindWaveGymTrigger>() ?? host.AddComponent<RadialWindWaveGymTrigger>();
                trigger.Configure(runner, loco);

                BindScenePunchDrivers(scene, innerMat, outerMat);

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
