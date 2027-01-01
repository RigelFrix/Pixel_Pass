using System.Collections.Generic;
using System.IO;
using EtherealStar.Locomotion;
using EtherealStar.ScreenImpact;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace EtherealStar.Vfx.Editor
{
    /// <summary>
    /// Enforces deterministic import settings for Impact Shockwave's 4 crisp RGBA sprite textures.
    /// </summary>
    public sealed class ImpactShockwaveAssetPostprocessor : AssetPostprocessor
    {
        private const string TexturesPrefix = "Assets/VFX/ImpactShockwave/Textures/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(TexturesPrefix) || !assetPath.EndsWith(".png"))
                return;

            TextureImporter importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = true;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
        }
    }

    /// <summary>
    /// Authoring &amp; wiring tool for Pixel_Pass's reusable 9-layer Anime Impact Shockwave Hit VFX
    /// (modeled after ParticleFX Studio's Impact Shockwave):
    ///   - Analytical SDF ring shader (<c>Stylized/Shockwave Ring</c>) for Ink Edge, White Ring, Leading Edge
    ///   - Sprite shader (<c>Stylized/Shockwave Sprite</c>) for Flash, Hit Core, Impact Lines, Ink Lines, White Chips, Twinkles
    ///   - 3 reusable presets (Light / Medium / Heavy Finisher with optional 2-frame B&amp;W ScreenImpact snap)
    ///   - Wires <see cref="ImpactShockwaveRunner"/> and <see cref="ImpactShockwaveHitDriver"/> onto Niko
    ///     in <c>MovementGym.unity</c> and <c>Niko.prefab</c>.
    /// </summary>
    [InitializeOnLoad]
    public static class ImpactShockwaveSetupTool
    {
        public const string RootDir = "Assets/VFX/ImpactShockwave";
        public const string TexturesDir = RootDir + "/Textures";
        public const string MaterialsDir = RootDir + "/Materials";
        public const string PrefabsDir = RootDir + "/Prefabs";
        public const string PresetsDir = "Assets/Settings/VFX";
        public const string ScreenImpactPresetsDir = "Assets/Scripts/ScreenImpact/Presets";

        public const string RingShaderPath = "Assets/Shaders/Stylized/StylizedShockwaveRing.shader";
        public const string SpriteShaderPath = "Assets/Shaders/Stylized/StylizedShockwaveSprite.shader";
        public const string RingShaderName = "Stylized/Shockwave Ring";
        public const string SpriteShaderName = "Stylized/Shockwave Sprite";

        public const string PrefabPath = PrefabsDir + "/VFX_ImpactShockwave.prefab";
        public const string LightPresetPath = PresetsDir + "/ImpactShockwave_LightHit.asset";
        public const string MediumPresetPath = PresetsDir + "/ImpactShockwave_MediumHit.asset";
        public const string HeavyPresetPath = PresetsDir + "/ImpactShockwave_HeavyFinisher.asset";
        public const string SnapImpactPresetPath = ScreenImpactPresetsDir + "/HitImpact_ShockwaveSnap.asset";
        public const string NikoPrefabPath = "Assets/Characters/Niko/Prefabs/Niko.prefab";
        public const string MovementGymScenePath = "Assets/Scenes/MovementGym.unity";

        private const string SetupMarkerPath = RootDir + "/.impact-shockwave-v2";
        private const string LegacyMarkerPathV1 = RootDir + "/.impact-shockwave-v1";
        private const string SessionKey = "ImpactShockwaveSetupTool.V2b";

        public static readonly string[] RequiredTexturePaths =
        {
            TexturesDir + "/T_Impact_SoftGlow.png",
            TexturesDir + "/T_Impact_TaperedLine.png",
            TexturesDir + "/T_Impact_Shard.png",
            TexturesDir + "/T_Impact_Twinkle.png",
        };

        public static readonly string[] RequiredShaderNames =
        {
            RingShaderName,
            SpriteShaderName,
        };

        static ImpactShockwaveSetupTool()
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
            ImpactShockwavePreset lightPreset = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(LightPresetPath);
            ImpactShockwavePreset mediumPreset = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(MediumPresetPath);
            ImpactShockwavePreset heavyPreset = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(HeavyPresetPath);

            bool assetsReady = File.Exists(SetupMarkerPath) &&
                               prefab != null &&
                               lightPreset != null &&
                               mediumPreset != null &&
                               heavyPreset != null;
            if (assetsReady)
            {
                EnsureActiveMovementGymWired(prefab, lightPreset, mediumPreset, heavyPreset);
                SessionState.SetBool(SessionKey, true);
                return;
            }

            if (SessionState.GetBool(SessionKey, false))
            {
                return;
            }

            SetupImpactShockwave(interactive: false);
            SessionState.SetBool(SessionKey, true);
        }

        private static void EnsureActiveMovementGymWired(
            GameObject prefab,
            ImpactShockwavePreset lightPreset,
            ImpactShockwavePreset mediumPreset,
            ImpactShockwavePreset heavyPreset)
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

            WireMovementGymScene(prefab, lightPreset, mediumPreset, heavyPreset, interactive: false);
        }

        private static bool IsMovementGymWired(Scene gymScene)
        {
            GameObject[] roots = gymScene.GetRootGameObjects();
            bool foundAnyPlayer = false;
            for (int i = 0; i < roots.Length; i++)
            {
                CharacterLocomotionController[] locos = roots[i].GetComponentsInChildren<CharacterLocomotionController>(true);
                for (int j = 0; j < locos.Length; j++)
                {
                    foundAnyPlayer = true;
                    ImpactShockwaveRunner runner = locos[j].GetComponentInChildren<ImpactShockwaveRunner>(true);
                    ImpactShockwaveHitDriver driver = locos[j].GetComponentInChildren<ImpactShockwaveHitDriver>(true);
                    if (runner == null || runner.ShockwavePrefab == null || driver == null)
                    {
                        return false;
                    }
                }
            }
            return foundAnyPlayer;
        }

        [MenuItem("Tools/Ethereal Star/VFX/Setup Impact Shockwave VFX")]
        public static void MenuSetupImpactShockwave()
        {
            SetupImpactShockwave(interactive: true);
        }

        public static void SetupImpactShockwave(bool interactive)
        {
            EnsureFolder(TexturesDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder(PresetsDir);
            EnsureFolder(ScreenImpactPresetsDir);

            if (File.Exists(LegacyMarkerPathV1)) File.Delete(LegacyMarkerPathV1);

            EnsureTextureImportSettings();
            MaterialSet mats = BuildMaterials();
            GameObject prefab = BuildShockwavePrefab(mats);

            ScreenImpactPreset snapPreset = BuildShockwaveSnapScreenImpactPreset();
            ImpactShockwavePreset lightPreset = BuildPresetAsset(
                LightPresetPath, scale: 0.66f, camBias: 1.0f, surfaceOffset: 0.0f,
                chromRim: 0.014f, caPeak: 0.22f, useImpactFrame: false, snapPreset: null,
                shake: 0.12f, vertImpulse: 0.028f);
            ImpactShockwavePreset mediumPreset = BuildPresetAsset(
                MediumPresetPath, scale: 0.84f, camBias: 1.0f, surfaceOffset: 0.0f,
                chromRim: 0.017f, caPeak: 0.34f, useImpactFrame: false, snapPreset: null,
                shake: 0.19f, vertImpulse: 0.045f);
            ImpactShockwavePreset heavyPreset = BuildPresetAsset(
                HeavyPresetPath, scale: 1.15f, camBias: 1.0f, surfaceOffset: 0.0f,
                chromRim: 0.022f, caPeak: 0.50f, useImpactFrame: true, snapPreset: snapPreset,
                shake: 0.30f, vertImpulse: 0.085f);

            WireNikoPrefab(prefab, lightPreset, mediumPreset, heavyPreset);
            WireMovementGymScene(prefab, lightPreset, mediumPreset, heavyPreset, interactive);

            File.WriteAllText(SetupMarkerPath, "impact-shockwave-v2-screen-contact-overlay\n");
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[ImpactShockwaveSetupTool] Impact Shockwave VFX v2 ready (on-screen target-contact overlay ZTest Always, queues 3268-3276, 3 kick presets, Niko prefab & MovementGym wired).");
        }

        #region 1. Import Settings & Materials

        private struct MaterialSet
        {
            public Material Flash;
            public Material HitCore;
            public Material InkEdge;
            public Material WhiteRing;
            public Material LeadingEdge;
            public Material ImpactLines;
            public Material InkLines;
            public Material WhiteChips;
            public Material Twinkles;
        }

        private static void EnsureTextureImportSettings()
        {
            for (int i = 0; i < RequiredTexturePaths.Length; i++)
            {
                string path = RequiredTexturePaths[i];
                if (!File.Exists(path)) continue;
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;
                bool dirty = false;
                if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
                if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
                if (dirty) importer.SaveAndReimport();
            }
        }

        private static Shader ResolveShader(string path, string name)
        {
            Shader s = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (s == null) s = Shader.Find(name);
            if (s == null)
                throw new System.InvalidOperationException($"[ImpactShockwaveSetupTool] Missing required shader '{name}' ({path}).");
            return s;
        }

        private static Material LoadOrCreateMaterial(string path, Shader shader)
        {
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

        private static MaterialSet BuildMaterials()
        {
            Shader ringShader = ResolveShader(RingShaderPath, RingShaderName);
            Shader spriteShader = ResolveShader(SpriteShaderPath, SpriteShaderName);

            Texture2D texGlow = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_Impact_SoftGlow.png");
            Texture2D texLine = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_Impact_TaperedLine.png");
            Texture2D texShard = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_Impact_Shard.png");
            Texture2D texTwinkle = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturesDir + "/T_Impact_Twinkle.png");

            Color inkDark = new Color(0.043f, 0.043f, 0.063f, 1f); // #0b0b10

            MaterialSet set = new MaterialSet();

            // Monotonic overlay render queues (3268..3276, strictly above characters 2000, slashes 3040, HitConfirmedSlash 3265)
            // with ZTest Always + DepthFade 0 so the on-screen hit-contact shockwave never clips into the struck target or floor.
            float zAlways = (float)CompareFunction.Always;

            // 1. Flash (Soft radial white burst behind the ring)
            set.Flash = LoadOrCreateMaterial(MaterialsDir + "/M_ImpactShockwave_Flash.mat", spriteShader);
            ConfigureSpriteMat(set.Flash, texGlow, Color.white, additive: false, hdr: 1.45f, opacity: 0.70f, depthFade: 0.0f, renderQueue: 3268, zTest: zAlways);

            // 2. Hit Core (Punchy hot center flare right at the struck spot)
            set.HitCore = LoadOrCreateMaterial(MaterialsDir + "/M_ImpactShockwave_HitCore.mat", spriteShader);
            ConfigureSpriteMat(set.HitCore, texGlow, Color.white, additive: true, hdr: 1.95f, opacity: 0.92f, depthFade: 0.0f, renderQueue: 3269, zTest: zAlways);

            // 3. Ink Edge (Dark #0b0b10 contrast rim sitting behind the white wave)
            set.InkEdge = LoadOrCreateMaterial(MaterialsDir + "/M_ImpactShockwave_InkEdge.mat", ringShader);
            set.InkEdge.SetFloat("_Mode", 0f);
            set.InkEdge.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            set.InkEdge.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            set.InkEdge.SetFloat("_ZTest", zAlways);
            set.InkEdge.SetFloat("_PremultiplyGlow", 0f);
            set.InkEdge.SetColor("_CoreColor", inkDark);
            set.InkEdge.SetColor("_MidColor", inkDark);
            set.InkEdge.SetFloat("_HDRIntensity", 1.0f);
            set.InkEdge.SetFloat("_Opacity", 0.96f);
            set.InkEdge.SetFloat("_EdgeSoftness", 1.35f);
            set.InkEdge.SetFloat("_DepthFade", 0.0f);
            set.InkEdge.renderQueue = 3270;
            EditorUtility.SetDirty(set.InkEdge);

            // 4. White Ring (Shock Front — sharp outer crest + soft inward gradient trail)
            set.WhiteRing = LoadOrCreateMaterial(MaterialsDir + "/M_ImpactShockwave_WhiteRing.mat", ringShader);
            set.WhiteRing.SetFloat("_Mode", 1f);
            set.WhiteRing.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            set.WhiteRing.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            set.WhiteRing.SetFloat("_ZTest", zAlways);
            set.WhiteRing.SetFloat("_PremultiplyGlow", 0f);
            set.WhiteRing.SetColor("_CoreColor", Color.white);
            set.WhiteRing.SetColor("_MidColor", new Color(0.90f, 0.93f, 0.98f, 1f));
            set.WhiteRing.SetFloat("_HDRIntensity", 1.55f);
            set.WhiteRing.SetFloat("_Opacity", 0.92f);
            set.WhiteRing.SetFloat("_TailRatio", 3.6f);
            set.WhiteRing.SetFloat("_TailPower", 1.85f);
            set.WhiteRing.SetFloat("_EdgeSoftness", 1.35f);
            set.WhiteRing.SetFloat("_DepthFade", 0.0f);
            set.WhiteRing.renderQueue = 3271;
            EditorUtility.SetDirty(set.WhiteRing);

            // 5. Leading Edge (Razor HDR outer frontier + built-in cool/warm radial spectral rim split)
            set.LeadingEdge = LoadOrCreateMaterial(MaterialsDir + "/M_ImpactShockwave_LeadingEdge.mat", ringShader);
            set.LeadingEdge.SetFloat("_Mode", 2f);
            set.LeadingEdge.SetFloat("_SrcBlend", (float)BlendMode.One);
            set.LeadingEdge.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            set.LeadingEdge.SetFloat("_ZTest", zAlways);
            set.LeadingEdge.SetFloat("_PremultiplyGlow", 1f);
            set.LeadingEdge.SetColor("_CoreColor", Color.white);
            set.LeadingEdge.SetColor("_MidColor", Color.white);
            set.LeadingEdge.SetColor("_OuterTint", new Color(0.56f, 0.80f, 1.00f, 1f));
            set.LeadingEdge.SetColor("_InnerTint", new Color(1.00f, 0.80f, 0.56f, 1f));
            set.LeadingEdge.SetFloat("_HDRIntensity", 1.85f);
            set.LeadingEdge.SetFloat("_Opacity", 1.00f);
            set.LeadingEdge.SetFloat("_GlowSpread", 2.5f);
            set.LeadingEdge.SetFloat("_GlowIntensity", 0.65f);
            set.LeadingEdge.SetFloat("_ChromaticSplit", 0.015f);
            set.LeadingEdge.SetFloat("_EdgeSoftness", 1.35f);
            set.LeadingEdge.SetFloat("_DepthFade", 0.0f);
            set.LeadingEdge.renderQueue = 3272;
            EditorUtility.SetDirty(set.LeadingEdge);

            // 6. Impact Lines (Fast outward white back-tapered streaks)
            set.ImpactLines = LoadOrCreateMaterial(MaterialsDir + "/M_ImpactShockwave_ImpactLines.mat", spriteShader);
            ConfigureSpriteMat(set.ImpactLines, texLine, Color.white, additive: false, hdr: 1.65f, opacity: 0.96f, depthFade: 0.0f, renderQueue: 3273, zTest: zAlways);

            // 7. Ink Lines (Dark anime ink streaks cutting across bright backgrounds)
            set.InkLines = LoadOrCreateMaterial(MaterialsDir + "/M_ImpactShockwave_InkLines.mat", spriteShader);
            ConfigureSpriteMat(set.InkLines, texLine, inkDark, additive: false, hdr: 1.00f, opacity: 0.94f, depthFade: 0.0f, renderQueue: 3274, zTest: zAlways);

            // 8. White Chips (Spinning shard debris)
            set.WhiteChips = LoadOrCreateMaterial(MaterialsDir + "/M_ImpactShockwave_WhiteChips.mat", spriteShader);
            ConfigureSpriteMat(set.WhiteChips, texShard, Color.white, additive: false, hdr: 1.55f, opacity: 0.96f, depthFade: 0.0f, renderQueue: 3275, zTest: zAlways);

            // 9. Twinkles (Lingering interior 4-point anime sparkles)
            set.Twinkles = LoadOrCreateMaterial(MaterialsDir + "/M_ImpactShockwave_Twinkles.mat", spriteShader);
            ConfigureSpriteMat(set.Twinkles, texTwinkle, Color.white, additive: false, hdr: 1.85f, opacity: 1.00f, depthFade: 0.0f, renderQueue: 3276, zTest: zAlways);

            return set;
        }

        private static void ConfigureSpriteMat(
            Material mat,
            Texture2D tex,
            Color tint,
            bool additive,
            float hdr,
            float opacity,
            float depthFade,
            int renderQueue,
            float zTest)
        {
            mat.SetTexture("_MainTex", tex);
            mat.SetColor("_Color", tint);
            mat.SetFloat("_SrcBlend", additive ? (float)BlendMode.One : (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZTest", zTest);
            mat.SetFloat("_Additive", additive ? 1f : 0f);
            mat.SetFloat("_HDRIntensity", hdr);
            mat.SetFloat("_Opacity", opacity);
            mat.SetFloat("_DepthFade", depthFade);
            mat.renderQueue = renderQueue;
            EditorUtility.SetDirty(mat);
        }

        #endregion

        #region 2. 9-Layer Shuriken Prefab (Exact ParticleFX Impact Shockwave Choreography)

        private static GameObject BuildShockwavePrefab(MaterialSet mats)
        {
            Mesh quadMesh = ResolveUnitQuadMesh();
            GameObject root = new GameObject("VFX_ImpactShockwave");
            try
            {
                BuildLayer1Flash(root.transform, mats.Flash);
                BuildLayer2HitCore(root.transform, mats.HitCore);
                BuildLayer3InkEdge(root.transform, quadMesh, mats.InkEdge);
                BuildLayer4WhiteRing(root.transform, quadMesh, mats.WhiteRing);
                BuildLayer5LeadingEdge(root.transform, quadMesh, mats.LeadingEdge);
                BuildLayer6ImpactLines(root.transform, mats.ImpactLines);
                BuildLayer7InkLines(root.transform, mats.InkLines);
                BuildLayer8WhiteChips(root.transform, mats.WhiteChips);
                BuildLayer9Twinkles(root.transform, mats.Twinkles);

                return PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void BuildLayer1Flash(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateChildPS(parent, ImpactShockwaveRunner.FlashChildName);
            ParticleSystem.MainModule main = ps.main;
            ConfigureBaseMain(ref main, duration: 0.20f, delay: 0.02f, lifeMin: 0.14f, lifeMax: 0.14f,
                speedMin: 0f, speedMax: 0f, sizeMin: 1.72f, sizeMax: 1.72f, maxParticles: 2, worldSpace: false);

            ConfigureSingleBurst(ps, 1);
            DisableShape(ps);

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.50f), (0.12f, 1.00f), (1.00f, 1.15f)));

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.85f), (0.20f, 0.65f), (1.00f, 0.00f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.sortingFudge = 6f;
            DisableShadows(psr);
        }

        private static void BuildLayer2HitCore(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateChildPS(parent, ImpactShockwaveRunner.HitCoreChildName);
            ParticleSystem.MainModule main = ps.main;
            ConfigureBaseMain(ref main, duration: 0.16f, delay: 0.02f, lifeMin: 0.10f, lifeMax: 0.10f,
                speedMin: 0f, speedMax: 0f, sizeMin: 0.84f, sizeMax: 0.84f, maxParticles: 2, worldSpace: false);

            ConfigureSingleBurst(ps, 1);
            DisableShape(ps);

            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.70f), (0.30f, 1.10f), (1.00f, 0.50f)));

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 1.00f), (1.00f, 0.00f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.sortingFudge = 4f;
            DisableShadows(psr);
        }

        private static void BuildLayer3InkEdge(Transform parent, Mesh quadMesh, Material mat)
        {
            ParticleSystem ps = CreateChildPS(parent, ImpactShockwaveRunner.InkEdgeChildName);
            ParticleSystem.MainModule main = ps.main;
            ConfigureBaseMain(ref main, duration: 0.56f, delay: 0.04f, lifeMin: 0.49f, lifeMax: 0.49f,
                speedMin: 0f, speedMax: 0f, sizeMin: 2.75f, sizeMax: 2.75f, maxParticles: 2, worldSpace: false);

            ConfigureSingleBurst(ps, 1);
            DisableShape(ps);

            // Exact Studio Ink Edge trajectories (trails ~0.04-0.08 behind Leading Edge, holds intensity to 55% life)
            ConfigureRingCustom1(ps,
                radiusCurve: MakeCurve((0.00f, 0.11f), (0.12f, 0.40f), (0.33f, 0.62f), (0.53f, 0.72f), (1.00f, 0.79f)),
                widthCurve: MakeCurve((0.00f, 0.072f), (0.12f, 0.054f), (0.33f, 0.032f), (0.55f, 0.020f), (1.00f, 0.012f)),
                intensityCurve: MakeCurve((0.00f, 1.00f), (0.55f, 0.90f), (1.00f, 0.00f)),
                chromFadeCurve: MakeCurve((0.00f, 1.00f), (1.00f, 1.00f)));

            ConfigureRingRenderer(ps.GetComponent<ParticleSystemRenderer>(), quadMesh, mat, sortingFudge: 3f);
        }

        private static void BuildLayer4WhiteRing(Transform parent, Mesh quadMesh, Material mat)
        {
            ParticleSystem ps = CreateChildPS(parent, ImpactShockwaveRunner.WhiteRingChildName);
            ParticleSystem.MainModule main = ps.main;
            ConfigureBaseMain(ref main, duration: 0.50f, delay: 0.02f, lifeMin: 0.45f, lifeMax: 0.45f,
                speedMin: 0f, speedMax: 0f, sizeMin: 2.75f, sizeMax: 2.75f, maxParticles: 2, worldSpace: false);

            ConfigureSingleBurst(ps, 1);
            DisableShape(ps);

            // Exact Studio White Ring ease-out expansion (74% expanded by 26% life) + opacity hold to 22%
            ConfigureRingCustom1(ps,
                radiusCurve: MakeCurve((0.00f, 0.05f), (0.06f, 0.29f), (0.14f, 0.48f), (0.26f, 0.63f), (0.42f, 0.74f), (0.65f, 0.81f), (1.00f, 0.85f)),
                widthCurve: MakeCurve((0.00f, 0.082f), (0.18f, 0.064f), (0.48f, 0.042f), (1.00f, 0.018f)),
                intensityCurve: MakeCurve((0.00f, 1.00f), (0.22f, 1.00f), (0.55f, 0.60f), (0.80f, 0.22f), (1.00f, 0.00f)),
                chromFadeCurve: MakeCurve((0.00f, 1.00f), (1.00f, 1.00f)));

            ConfigureRingRenderer(ps.GetComponent<ParticleSystemRenderer>(), quadMesh, mat, sortingFudge: 1f);
        }

        private static void BuildLayer5LeadingEdge(Transform parent, Mesh quadMesh, Material mat)
        {
            ParticleSystem ps = CreateChildPS(parent, ImpactShockwaveRunner.LeadingEdgeChildName);
            ParticleSystem.MainModule main = ps.main;
            ConfigureBaseMain(ref main, duration: 0.52f, delay: 0.02f, lifeMin: 0.46f, lifeMax: 0.46f,
                speedMin: 0f, speedMax: 0f, sizeMin: 2.75f, sizeMax: 2.75f, maxParticles: 2, worldSpace: false);

            ConfigureSingleBurst(ps, 1);
            DisableShape(ps);

            // Exact Studio Leading Edge HDR peak (1.27) + sharp width taper + chromatic split decay (0.05s peak -> 0 @ 0.33s)
            ConfigureRingCustom1(ps,
                radiusCurve: MakeCurve((0.00f, 0.14f), (0.17f, 0.51f), (0.39f, 0.70f), (0.61f, 0.78f), (0.83f, 0.81f), (1.00f, 0.825f)),
                widthCurve: MakeCurve((0.00f, 0.058f), (0.17f, 0.036f), (0.39f, 0.020f), (0.65f, 0.012f), (1.00f, 0.008f)),
                intensityCurve: MakeCurve((0.00f, 1.27f), (0.17f, 1.11f), (0.39f, 0.83f), (0.61f, 0.50f), (0.83f, 0.20f), (1.00f, 0.00f)),
                chromFadeCurve: MakeCurve((0.00f, 0.55f), (0.07f, 1.00f), (0.67f, 0.00f), (1.00f, 0.00f)));

            ConfigureRingRenderer(ps.GetComponent<ParticleSystemRenderer>(), quadMesh, mat, sortingFudge: -1f);
        }

        private static void BuildLayer6ImpactLines(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateChildPS(parent, ImpactShockwaveRunner.ImpactLinesChildName);
            ParticleSystem.MainModule main = ps.main;
            ConfigureBaseMain(ref main, duration: 0.26f, delay: 0.02f, lifeMin: 0.12f, lifeMax: 0.20f,
                speedMin: 8.2f, speedMax: 12.6f, sizeMin: 0.042f, sizeMax: 0.074f, maxParticles: 32, worldSpace: true);

            ConfigureSingleBurst(ps, 28);
            ConfigureCircleEmission(ps, radius: 0.27f, radiusThickness: 0.15f, randomDir: 0.06f);
            ConfigureDrag(ps, 4.0f);

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 1.00f), (0.60f, 1.00f), (1.00f, 0.00f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = 3.2f;
            psr.velocityScale = 0.055f;
            psr.sharedMaterial = mat;
            psr.sortingFudge = -2f;
            DisableShadows(psr);
        }

        private static void BuildLayer7InkLines(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateChildPS(parent, ImpactShockwaveRunner.InkLinesChildName);
            ParticleSystem.MainModule main = ps.main;
            ConfigureBaseMain(ref main, duration: 0.24f, delay: 0.04f, lifeMin: 0.10f, lifeMax: 0.17f,
                speedMin: 7.0f, speedMax: 10.4f, sizeMin: 0.036f, sizeMax: 0.060f, maxParticles: 20, worldSpace: true);

            ConfigureSingleBurst(ps, 14);
            ConfigureCircleEmission(ps, radius: 0.38f, radiusThickness: 0.15f, randomDir: 0.06f);
            ConfigureDrag(ps, 4.0f);

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 0.96f), (0.60f, 0.92f), (1.00f, 0.00f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Stretch;
            psr.lengthScale = 3.6f;
            psr.velocityScale = 0.055f;
            psr.sharedMaterial = mat;
            psr.sortingFudge = -3f;
            DisableShadows(psr);
        }

        private static void BuildLayer8WhiteChips(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateChildPS(parent, ImpactShockwaveRunner.WhiteChipsChildName);
            ParticleSystem.MainModule main = ps.main;
            ConfigureBaseMain(ref main, duration: 0.56f, delay: 0.03f, lifeMin: 0.30f, lifeMax: 0.50f,
                speedMin: 2.8f, speedMax: 5.0f, sizeMin: 0.055f, sizeMax: 0.105f, maxParticles: 28, worldSpace: true);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white, new Color(0.90f, 0.91f, 0.94f, 1f));

            ConfigureSingleBurst(ps, 22);
            ConfigureCircleEmission(ps, radius: 0.16f, radiusThickness: 0.25f, randomDir: 0.14f);
            ConfigureDrag(ps, 4.0f);

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(-700f * Mathf.Deg2Rad, 700f * Mathf.Deg2Rad);

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 1.00f), (0.60f, 1.00f), (1.00f, 0.00f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.sortingFudge = -4f;
            DisableShadows(psr);
        }

        private static void BuildLayer9Twinkles(Transform parent, Material mat)
        {
            ParticleSystem ps = CreateChildPS(parent, ImpactShockwaveRunner.TwinklesChildName);
            ParticleSystem.MainModule main = ps.main;
            ConfigureBaseMain(ref main, duration: 0.52f, delay: 0.05f, lifeMin: 0.25f, lifeMax: 0.45f,
                speedMin: 0.95f, speedMax: 1.90f, sizeMin: 0.12f, sizeMax: 0.20f, maxParticles: 12, worldSpace: true);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 0.5f);

            ConfigureSingleBurst(ps, 8);
            ConfigureCircleEmission(ps, radius: 0.22f, radiusThickness: 0.30f, randomDir: 0.12f);
            ConfigureDrag(ps, 5.0f);

            ParticleSystem.RotationOverLifetimeModule rol = ps.rotationOverLifetime;
            rol.enabled = true;
            rol.z = new ParticleSystem.MinMaxCurve(-200f * Mathf.Deg2Rad, 200f * Mathf.Deg2Rad);

            // Studio Twinkles stay full opacity and disappear cleanly via Size over Life shrinking to 0
            ParticleSystem.SizeOverLifetimeModule sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, MakeCurve((0.00f, 0.30f), (0.15f, 1.20f), (0.40f, 0.90f), (1.00f, 0.00f)));

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            col.color = MakeAlphaGradient((0.00f, 1.00f), (1.00f, 1.00f));

            ParticleSystemRenderer psr = ps.GetComponent<ParticleSystemRenderer>();
            psr.renderMode = ParticleSystemRenderMode.Billboard;
            psr.sharedMaterial = mat;
            psr.sortingFudge = -5f;
            DisableShadows(psr);
        }

        #endregion

        #region 3. Presets & Scene / Prefab Wiring

        private static ScreenImpactPreset BuildShockwaveSnapScreenImpactPreset()
        {
            ScreenImpactPreset preset = AssetDatabase.LoadAssetAtPath<ScreenImpactPreset>(SnapImpactPresetPath);
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<ScreenImpactPreset>();
                AssetDatabase.CreateAsset(preset, SnapImpactPresetPath);
            }

            // Crisp 2-frame (~0.045s) inverted B&W impact snap using Pixel_Pass's existing ScreenImpactDirector
            var snapStep = new ScreenImpactTintFlash
            {
                tint = Color.black, // Black Screen Color = inverted anime ink/paper polarity!
                duration = 0.045f,
                strength = 0.88f,
                fadeIn = false,
                fadeOut = false,
                fadeInCurve = ScreenImpactTintFlash.DefaultFadeInCurve,
                fadeOutCurve = ScreenImpactTintFlash.DefaultFadeOutCurve,
                screenDistort = true,
                distortIntensity = 0.90f,
                distortSize = 1.0f,
                distortRadius = 4.0f,
                distortAmount = 0.006f,
                distortBoost = 2.0f,
                distortContrast = 12.0f,
                distortDesaturate = 1.0f,
                distortIntensityCurve = AnimationCurve.Constant(0f, 1f, 1f),
                distortContrastCurve = AnimationCurve.Constant(0f, 1f, 1f),
                distortBoostCurve = AnimationCurve.Constant(0f, 1f, 1f),
                distortDesaturateCurve = AnimationCurve.Constant(0f, 1f, 1f),
                distortSizeCurve = AnimationCurve.Constant(0f, 1f, 1f),
                polarityCurve = new AnimationCurve(),
                silhouetteFloor = true,
                silhouetteMode = ScreenImpactFloorMode.Silhouette,
                silhouetteThreshold = 0.45f,
                silhouetteEdge = 2.0f,
                lutCore = false,
                lutCoreMode = ScreenImpactLutCoreMode.VefectsRadius,
                lutCoreAmount = 0f,
                lutCoreAmplitude = 5f,
                lutCoreDistortAmount = 0f,
                lutCoreSize = 1f,
                lutCorePanCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f),
                animeStage = ScreenImpactAnimeStage.Off,
            };

            SerializedObject so = new SerializedObject(preset);
            SerializedProperty prioProp = so.FindProperty("priority");
            if (prioProp != null) prioProp.intValue = 12;

            SerializedProperty flashesProp = so.FindProperty("flashes");
            if (flashesProp != null)
            {
                flashesProp.arraySize = 1;
                SerializedProperty elem = flashesProp.GetArrayElementAtIndex(0);
                elem.FindPropertyRelative("tint").colorValue = snapStep.tint;
                elem.FindPropertyRelative("duration").floatValue = snapStep.duration;
                elem.FindPropertyRelative("strength").floatValue = snapStep.strength;
                elem.FindPropertyRelative("fadeIn").boolValue = snapStep.fadeIn;
                elem.FindPropertyRelative("fadeOut").boolValue = snapStep.fadeOut;
                elem.FindPropertyRelative("fadeInCurve").animationCurveValue = snapStep.fadeInCurve;
                elem.FindPropertyRelative("fadeOutCurve").animationCurveValue = snapStep.fadeOutCurve;
                elem.FindPropertyRelative("screenDistort").boolValue = snapStep.screenDistort;
                elem.FindPropertyRelative("distortIntensity").floatValue = snapStep.distortIntensity;
                elem.FindPropertyRelative("distortSize").floatValue = snapStep.distortSize;
                elem.FindPropertyRelative("distortRadius").floatValue = snapStep.distortRadius;
                elem.FindPropertyRelative("distortAmount").floatValue = snapStep.distortAmount;
                elem.FindPropertyRelative("distortBoost").floatValue = snapStep.distortBoost;
                elem.FindPropertyRelative("distortContrast").floatValue = snapStep.distortContrast;
                elem.FindPropertyRelative("distortDesaturate").floatValue = snapStep.distortDesaturate;
                elem.FindPropertyRelative("distortIntensityCurve").animationCurveValue = snapStep.distortIntensityCurve;
                elem.FindPropertyRelative("distortContrastCurve").animationCurveValue = snapStep.distortContrastCurve;
                elem.FindPropertyRelative("distortBoostCurve").animationCurveValue = snapStep.distortBoostCurve;
                elem.FindPropertyRelative("distortDesaturateCurve").animationCurveValue = snapStep.distortDesaturateCurve;
                elem.FindPropertyRelative("distortSizeCurve").animationCurveValue = snapStep.distortSizeCurve;
                elem.FindPropertyRelative("polarityCurve").animationCurveValue = snapStep.polarityCurve;
                elem.FindPropertyRelative("silhouetteFloor").boolValue = snapStep.silhouetteFloor;
                elem.FindPropertyRelative("silhouetteMode").enumValueIndex = (int)snapStep.silhouetteMode;
                elem.FindPropertyRelative("silhouetteThreshold").floatValue = snapStep.silhouetteThreshold;
                elem.FindPropertyRelative("silhouetteEdge").floatValue = snapStep.silhouetteEdge;
                elem.FindPropertyRelative("lutCore").boolValue = snapStep.lutCore;
                elem.FindPropertyRelative("animeStage").enumValueIndex = (int)ScreenImpactAnimeStage.Off;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(preset);
            return preset;
        }

        private static ImpactShockwavePreset BuildPresetAsset(
            string path,
            float scale,
            float camBias,
            float surfaceOffset,
            float chromRim,
            float caPeak,
            bool useImpactFrame,
            ScreenImpactPreset snapPreset,
            float shake,
            float vertImpulse)
        {
            ImpactShockwavePreset preset = AssetDatabase.LoadAssetAtPath<ImpactShockwavePreset>(path);
            if (preset == null)
            {
                preset = ScriptableObject.CreateInstance<ImpactShockwavePreset>();
                AssetDatabase.CreateAsset(preset, path);
            }

            preset.Configure(
                scale,
                ImpactShockwaveOrientationMode.CameraBillboard,
                camBias,
                surfaceOffset,
                chromRim,
                caPeak,
                useImpactFrame,
                snapPreset,
                shake,
                vertImpulse,
                onTopOfTarget: true,
                anchorToTarget: true);
            EditorUtility.SetDirty(preset);
            return preset;
        }

        private static void WireNikoPrefab(
            GameObject shockwavePrefab,
            ImpactShockwavePreset lightPreset,
            ImpactShockwavePreset mediumPreset,
            ImpactShockwavePreset heavyPreset)
        {
            if (!File.Exists(NikoPrefabPath)) return;

            GameObject contents = PrefabUtility.LoadPrefabContents(NikoPrefabPath);
            try
            {
                CharacterLocomotionController loco = contents.GetComponent<CharacterLocomotionController>();
                if (loco != null)
                {
                    AttachAndConfigureOnActor(contents, loco, shockwavePrefab, lightPreset, mediumPreset, heavyPreset);
                    PrefabUtility.SaveAsPrefabAsset(contents, NikoPrefabPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void WireMovementGymScene(
            GameObject shockwavePrefab,
            ImpactShockwavePreset lightPreset,
            ImpactShockwavePreset mediumPreset,
            ImpactShockwavePreset heavyPreset,
            bool interactive)
        {
            if (!File.Exists(MovementGymScenePath)) return;

            Scene activeScene = SceneManager.GetActiveScene();
            bool alreadyInGym = activeScene.IsValid() && activeScene.path == MovementGymScenePath;
            if (!alreadyInGym)
            {
                if (activeScene.isDirty && !interactive)
                {
                    Debug.LogWarning("[ImpactShockwaveSetupTool] Another scene has unsaved edits; run Tools -> Ethereal Star -> VFX -> Setup Impact Shockwave VFX when ready.");
                    return;
                }
                if (activeScene.isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
            }

            string prevScenePath = alreadyInGym ? null : activeScene.path;
            Scene gymScene = alreadyInGym
                ? activeScene
                : EditorSceneManager.OpenScene(MovementGymScenePath, OpenSceneMode.Single);

            int wiredPlayers = 0;
            GameObject[] roots = gymScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                CharacterLocomotionController[] locos = roots[i].GetComponentsInChildren<CharacterLocomotionController>(true);
                for (int j = 0; j < locos.Length; j++)
                {
                    AttachAndConfigureOnActor(locos[j].gameObject, locos[j], shockwavePrefab, lightPreset, mediumPreset, heavyPreset);
                    wiredPlayers++;
                }
            }

            if (wiredPlayers > 0)
            {
                EditorSceneManager.MarkSceneDirty(gymScene);
                EditorSceneManager.SaveScene(gymScene);
                Debug.Log($"[ImpactShockwaveSetupTool] Wired ImpactShockwaveRunner + ImpactShockwaveHitDriver onto {wiredPlayers} player actor(s) in MovementGym.unity.");
            }

            if (!string.IsNullOrEmpty(prevScenePath) && prevScenePath != MovementGymScenePath)
            {
                EditorSceneManager.OpenScene(prevScenePath, OpenSceneMode.Single);
            }
        }

        private static void AttachAndConfigureOnActor(
            GameObject actorGo,
            CharacterLocomotionController loco,
            GameObject shockwavePrefab,
            ImpactShockwavePreset lightPreset,
            ImpactShockwavePreset mediumPreset,
            ImpactShockwavePreset heavyPreset)
        {
            Transform vfxRig = actorGo.transform.Find("CombatVfxRig");
            if (vfxRig == null)
            {
                GameObject rigGo = new GameObject("CombatVfxRig");
                vfxRig = rigGo.transform;
                vfxRig.SetParent(actorGo.transform, false);
                vfxRig.localPosition = Vector3.zero;
                vfxRig.localRotation = Quaternion.identity;
                vfxRig.localScale = Vector3.one;
            }

            ImpactShockwaveRunner runner = actorGo.GetComponentInChildren<ImpactShockwaveRunner>(true);
            if (runner == null) runner = vfxRig.gameObject.AddComponent<ImpactShockwaveRunner>();
            runner.ShockwavePrefab = shockwavePrefab;
            runner.DefaultPreset = mediumPreset;
            EditorUtility.SetDirty(runner);

            ImpactShockwaveHitDriver driver = actorGo.GetComponentInChildren<ImpactShockwaveHitDriver>(true);
            if (driver == null) driver = vfxRig.gameObject.AddComponent<ImpactShockwaveHitDriver>();
            driver.Configure(runner, lightPreset, mediumPreset, heavyPreset, loco);
            EditorUtility.SetDirty(driver);
        }

        #endregion

        #region 4. Shuriken Helpers

        private static ParticleSystem CreateChildPS(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            return go.AddComponent<ParticleSystem>();
        }

        private static void ConfigureBaseMain(
            ref ParticleSystem.MainModule main,
            float duration,
            float delay,
            float lifeMin,
            float lifeMax,
            float speedMin,
            float speedMax,
            float sizeMin,
            float sizeMax,
            int maxParticles,
            bool worldSpace)
        {
            main.duration = duration;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = worldSpace ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startDelay = delay;
            main.startLifetime = Mathf.Approximately(lifeMin, lifeMax)
                ? new ParticleSystem.MinMaxCurve(lifeMin)
                : new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = Mathf.Approximately(speedMin, speedMax)
                ? new ParticleSystem.MinMaxCurve(speedMin)
                : new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = Mathf.Approximately(sizeMin, sizeMax)
                ? new ParticleSystem.MinMaxCurve(sizeMin)
                : new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = Color.white;
            main.maxParticles = maxParticles;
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
        }

        private static void ConfigureCircleEmission(ParticleSystem ps, float radius, float radiusThickness, float randomDir)
        {
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius;
            shape.radiusThickness = radiusThickness;
            shape.arc = 360f;
            shape.arcMode = ParticleSystemShapeMultiModeValue.Random;
            shape.randomDirectionAmount = randomDir;
        }

        private static void ConfigureDrag(ParticleSystem ps, float drag)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0f;
            lim.limit = 999f;
            lim.drag = new ParticleSystem.MinMaxCurve(drag);
            lim.multiplyDragByParticleSize = false;
            lim.multiplyDragByParticleVelocity = false;
        }

        private static void ConfigureRingCustom1(
            ParticleSystem ps,
            AnimationCurve radiusCurve,
            AnimationCurve widthCurve,
            AnimationCurve intensityCurve,
            AnimationCurve chromFadeCurve)
        {
            ParticleSystem.CustomDataModule custom = ps.customData;
            custom.enabled = true;
            custom.SetMode(ParticleSystemCustomData.Custom1, ParticleSystemCustomDataMode.Vector);
            custom.SetVectorComponentCount(ParticleSystemCustomData.Custom1, 4);
            custom.SetVector(ParticleSystemCustomData.Custom1, 0, new ParticleSystem.MinMaxCurve(1f, radiusCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 1, new ParticleSystem.MinMaxCurve(1f, widthCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 2, new ParticleSystem.MinMaxCurve(1f, intensityCurve));
            custom.SetVector(ParticleSystemCustomData.Custom1, 3, new ParticleSystem.MinMaxCurve(1f, chromFadeCurve));
        }

        private static void ConfigureRingRenderer(ParticleSystemRenderer psr, Mesh quadMesh, Material mat, float sortingFudge)
        {
            psr.renderMode = ParticleSystemRenderMode.Mesh;
            psr.mesh = quadMesh;
            psr.sharedMaterial = mat;
            psr.alignment = ParticleSystemRenderSpace.Local;
            psr.sortingFudge = sortingFudge;
            DisableShadows(psr);
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.Custom1XYZW,
            });
        }

        private static void DisableShadows(ParticleSystemRenderer psr)
        {
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
        }

        private static Mesh ResolveUnitQuadMesh()
        {
            Mesh builtin = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            if (builtin != null) return builtin;

            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Mesh m = tmp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(tmp);
            return m;
        }

        private static AnimationCurve MakeCurve(params (float t, float v)[] keys)
        {
            Keyframe[] kfs = new Keyframe[keys.Length];
            for (int i = 0; i < keys.Length; i++)
                kfs[i] = new Keyframe(keys[i].t, keys[i].v);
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
            for (int i = 0; i < alphaKeys.Length; i++)
                aKeys[i] = new GradientAlphaKey(alphaKeys[i].a, alphaKeys[i].t);
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, aKeys);
            return new ParticleSystem.MinMaxGradient(g);
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            string leaf = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        #endregion
    }
}
