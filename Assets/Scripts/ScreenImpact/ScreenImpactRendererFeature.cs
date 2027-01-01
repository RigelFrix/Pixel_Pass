using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace EtherealStar.ScreenImpact
{
    /// <summary>
    /// Sibling to PixelPass: warps/grades the finished fullscreen color buffer.
    /// While active, OutlinedPixelate skips so this sees the unpixelated frame.
    /// </summary>
    public sealed class ScreenImpactRendererFeature : ScriptableRendererFeature
    {
        private const string MaterialResourcePath = "ScreenImpact/ScreenImpactFilter";
        private const string SilhouetteMaterialResourcePath = "ScreenImpact/ScreenImpactSilhouette";
        private const string NoiseResourcePath = "ScreenImpact/ImpactNoise";
        private const string LutCoreMaskResourcePath = "ScreenImpact/ImpactLutCoreMask";
        private const string VefectsNoisePath =
            "Assets/Vefects/Easy Impact Frames/VFX/Impact Frames/Textures/T_VFX_Blue_Noise_01_1024px.tga";
        private const string VefectsLutCoreMaskPath =
            "Assets/Vefects/Easy Impact Frames/VFX/Impact Frames/Textures/LUTs/T_VFX_Radial_Core_LUT_01_End.tga";

        [SerializeField]
        [HideInInspector]
        private Material m_Material;

        // Only ever used for its shader — a Resources material is how a Hidden shader survives
        // into a build (Shader.Find alone would strip it).
        [SerializeField]
        [HideInInspector]
        private Material m_SilhouetteMaterial;

        private Texture2D m_NoiseTexture;
        private Texture2D m_LutCoreMask;
        private ScreenImpactPass m_Pass;

        public void SetMaterial(Material material)
        {
            m_Material = material;
        }

        public void SetSilhouetteMaterial(Material material)
        {
            m_SilhouetteMaterial = material;
        }

        public override void Create()
        {
            // Always re-resolve — stale material/texture refs across Play restarts.
            if (m_Material == null || m_Material.shader == null)
            {
                m_Material = Resources.Load<Material>(MaterialResourcePath);
#if UNITY_EDITOR
                if (m_Material == null)
                    m_Material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                        "Assets/Scripts/ScreenImpact/Resources/ScreenImpact/ScreenImpactFilter.mat");
#endif
            }

            if (m_SilhouetteMaterial == null || m_SilhouetteMaterial.shader == null)
            {
                m_SilhouetteMaterial = Resources.Load<Material>(SilhouetteMaterialResourcePath);
#if UNITY_EDITOR
                if (m_SilhouetteMaterial == null)
                    m_SilhouetteMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                        "Assets/Scripts/ScreenImpact/Resources/ScreenImpact/ScreenImpactSilhouette.mat");
#endif
            }

            m_NoiseTexture = Resources.Load<Texture2D>(NoiseResourcePath);
#if UNITY_EDITOR
            if (m_NoiseTexture == null)
                m_NoiseTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(VefectsNoisePath);
#endif

            m_LutCoreMask = Resources.Load<Texture2D>(LutCoreMaskResourcePath);
#if UNITY_EDITOR
            if (m_LutCoreMask == null)
                m_LutCoreMask = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(VefectsLutCoreMaskPath);
#endif

            m_Pass = m_Material != null && m_Material.shader != null
                ? new ScreenImpactPass(name, m_Material, m_SilhouetteMaterial, m_NoiseTexture, m_LutCoreMask)
                : null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (m_Material == null || m_Material.shader == null || m_Pass == null)
                return;

            if (renderingData.cameraData.cameraType == CameraType.Preview ||
                renderingData.cameraData.cameraType == CameraType.Reflection)
            {
                return;
            }

            if (!ScreenImpactFrameState.IsActive)
                return;

            if (m_NoiseTexture == null || m_LutCoreMask == null)
            {
                m_NoiseTexture = Resources.Load<Texture2D>(NoiseResourcePath) ?? m_NoiseTexture;
                m_LutCoreMask = Resources.Load<Texture2D>(LutCoreMaskResourcePath) ?? m_LutCoreMask;
#if UNITY_EDITOR
                if (m_NoiseTexture == null)
                    m_NoiseTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(VefectsNoisePath);
                if (m_LutCoreMask == null)
                    m_LutCoreMask = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(VefectsLutCoreMaskPath);
#endif
            }

            if (m_SilhouetteMaterial == null || m_SilhouetteMaterial.shader == null)
            {
                m_SilhouetteMaterial = Resources.Load<Material>(SilhouetteMaterialResourcePath) ?? m_SilhouetteMaterial;
#if UNITY_EDITOR
                if (m_SilhouetteMaterial == null)
                    m_SilhouetteMaterial = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                        "Assets/Scripts/ScreenImpact/Resources/ScreenImpact/ScreenImpactSilhouette.mat");
#endif
            }

            m_Pass.SetSilhouetteMaterial(m_SilhouetteMaterial);
            m_Pass.SetTextures(m_NoiseTexture, m_LutCoreMask);
            m_Pass.ConfigureInput(ScriptableRenderPassInput.None);
            m_Pass.renderPassEvent = (RenderPassEvent)((int)RenderPassEvent.AfterRenderingPostProcessing + 1);
            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            m_Pass = null;
        }

        private sealed class ScreenImpactPass : ScriptableRenderPass
        {
            private static readonly int SourceTextureId = Shader.PropertyToID("_SourceTexture");
            private static readonly int ImpactNoiseTextureId = Shader.PropertyToID("_ImpactNoiseTexture");
            private static readonly int ImpactLutCoreMaskId = Shader.PropertyToID("_ImpactLutCoreMask");
            private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int ImpactTintId = Shader.PropertyToID("_ImpactTint");
            private static readonly int FlashAmountId = Shader.PropertyToID("_FlashAmount");
            private static readonly int UseImpactNoiseId = Shader.PropertyToID("_UseImpactNoise");
            private static readonly int UseImpactLutCoreMaskId = Shader.PropertyToID("_UseImpactLutCoreMask");
            private static readonly int ImpactCenterId = Shader.PropertyToID("_ImpactCenter");
            private static readonly int ImpactDistortParamsId = Shader.PropertyToID("_ImpactDistortParams");
            private static readonly int ImpactDistortMotionId = Shader.PropertyToID("_ImpactDistortMotion");
            private static readonly int ImpactDistortGradeId = Shader.PropertyToID("_ImpactDistortGrade");
            private static readonly int ImpactDistortGradeBaseId = Shader.PropertyToID("_ImpactDistortGradeBase");
            private static readonly int ImpactLutCoreParamsId = Shader.PropertyToID("_ImpactLutCoreParams");
            private static readonly int ImpactLutCoreMotionId = Shader.PropertyToID("_ImpactLutCoreMotion");
            private static readonly int ImpactSilhouetteId = Shader.PropertyToID("_ImpactSilhouette");
            private static readonly int ImpactSilhouetteParamsId = Shader.PropertyToID("_ImpactSilhouetteParams");
            private static readonly int ImpactSilhouetteTexelId = Shader.PropertyToID("_ImpactSilhouetteTexel");
            private static readonly int ImpactAnimeParamsId = Shader.PropertyToID("_ImpactAnimeParams");
            private static readonly int ImpactAnimeDirId = Shader.PropertyToID("_ImpactAnimeDir");
            private static readonly int ImpactAnimeInkId = Shader.PropertyToID("_ImpactAnimeInk");
            private static readonly int ImpactAnimePaperId = Shader.PropertyToID("_ImpactAnimePaper");
            private static readonly int ImpactAnimeAccentId = Shader.PropertyToID("_ImpactAnimeAccent");
            private static readonly int ImpactAnimeRimAId = Shader.PropertyToID("_ImpactAnimeRimA");
            private static readonly int ImpactAnimeRimBId = Shader.PropertyToID("_ImpactAnimeRimB");
            private static readonly int ImpactProcActorsId = Shader.PropertyToID("_ImpactProcActors");
            private static readonly int ImpactProcMetricsId = Shader.PropertyToID("_ImpactProcMetrics");
            private static readonly int ImpactProcTuningId = Shader.PropertyToID("_ImpactProcTuning");
            private static readonly int ImpactProcSpatialId = Shader.PropertyToID("_ImpactProcSpatial");
            private static readonly int ImpactProcSpaceDirId = Shader.PropertyToID("_ImpactProcSpaceDir");
            private static readonly int ImpactVefectsParamsAId = Shader.PropertyToID("_ImpactVefectsParamsA");
            private static readonly int ImpactVefectsParamsBId = Shader.PropertyToID("_ImpactVefectsParamsB");
            private static readonly int ImpactVefectsZapColorId = Shader.PropertyToID("_ImpactVefectsZapColor");
            private static readonly MaterialPropertyBlock SharedPropertyBlock = new MaterialPropertyBlock();
            private static readonly ShaderTagId ForwardShaderTag = new ShaderTagId("UniversalForward");

            private static readonly Vector2 BaseSize = new Vector2(1f, 0.01f);
            private static readonly Vector2 BaseSpeed = new Vector2(0.1f, -0.1f);
            private const float MaterialBoost = 10f;

            private readonly Material m_Material;
            private readonly ProfilingSampler m_SilhouetteSampler = new ProfilingSampler("Screen Impact Silhouette");
            private readonly ProfilingSampler m_SubjectSilhouetteSampler = new ProfilingSampler("Screen Impact Subject Silhouette");
            private Material m_SilhouetteMaterial;
            private Shader m_SilhouetteShader;
            private Texture2D m_NoiseTexture;
            private Texture2D m_LutCoreMask;

            private sealed class BlitPassData
            {
                public Material Material;
                public int PassIndex;
                public TextureHandle SourceTexture;
                public TextureHandle Silhouette;
                public bool HasSilhouette;
                public Texture2D NoiseTexture;
                public Texture2D LutCoreMask;
                public Color Tint;
                public float FlashAmount;
                public Vector4 ImpactCenter;
                public Vector4 DistortParams;
                public Vector4 DistortMotion;
                public Vector4 DistortGrade;
                public Vector4 DistortGradeBase;
                public Vector4 LutCoreParams;
                public Vector4 LutCoreMotion;
                public Vector4 SilhouetteParams;
                public Vector4 SilhouetteTexel;
                public Vector4 AnimeParams;
                public Vector4 AnimeDir;
                public Color AnimeInk;
                public Color AnimePaper;
                public Color AnimeAccent;
                public Color AnimeRimA;
                public Color AnimeRimB;
                public Vector4 ProcActors;
                public Vector4 ProcMetrics;
                public Vector4 ProcTuning;
                public Vector4 ProcSpatial;
                public Vector4 ProcSpaceDir;
                public Vector4 VefectsParamsA;
                public Vector4 VefectsParamsB;
                public Color VefectsZapColor;
            }

            private sealed class SilhouettePassData
            {
                public RendererListHandle RendererList;
            }

            private sealed class SubjectSilhouettePassData
            {
                public Material SilhouetteMaterial;
                public Renderer[] AttackerRenderers;
                public Renderer[] TargetRenderers;
                public int AttackerPassIndex;
                public int TargetPassIndex;
            }

            public ScreenImpactPass(
                string passName,
                Material material,
                Material silhouetteMaterial,
                Texture2D noiseTexture,
                Texture2D lutCoreMask)
            {
                profilingSampler = new ProfilingSampler(passName);
                m_Material = material;
                m_SilhouetteMaterial = silhouetteMaterial;
                m_SilhouetteShader = silhouetteMaterial != null ? silhouetteMaterial.shader : null;
                m_NoiseTexture = noiseTexture;
                m_LutCoreMask = lutCoreMask;
                requiresIntermediateTexture = true;
            }

            public void SetSilhouetteMaterial(Material silhouetteMaterial)
            {
                if (silhouetteMaterial != null)
                {
                    m_SilhouetteMaterial = silhouetteMaterial;
                    if (silhouetteMaterial.shader != null)
                        m_SilhouetteShader = silhouetteMaterial.shader;
                }
            }

            public void SetTextures(Texture2D noiseTexture, Texture2D lutCoreMask)
            {
                if (noiseTexture != null)
                    m_NoiseTexture = noiseTexture;
                if (lutCoreMask != null)
                    m_LutCoreMask = lutCoreMask;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resourcesData = frameData.Get<UniversalResourceData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                if (!resourcesData.activeColorTexture.IsValid() || m_Material == null)
                    return;

                TextureHandle source = resourcesData.activeColorTexture;
                int width = Mathf.Max(1, cameraData.cameraTargetDescriptor.width);
                int height = Mathf.Max(1, cameraData.cameraTargetDescriptor.height);

                TextureDesc destinationDesc = renderGraph.GetTextureDesc(source);
                destinationDesc.name = "_ScreenImpactColor";
                destinationDesc.clearBuffer = false;
                destinationDesc.msaaSamples = MSAASamples.None;
                TextureHandle destination = renderGraph.CreateTexture(destinationDesc);

                float aspect = height > 0 ? (float)width / height : 1f;
                Vector2 center = ScreenImpactFrameState.ImpactCenterUV;
                bool isAnime = ScreenImpactFrameState.AnimeStage != ScreenImpactAnimeStage.Off;
                bool grade = !isAnime && ScreenImpactFrameState.ScreenGrade;
                bool warp = !isAnime && ScreenImpactFrameState.ScreenWarp;
                bool lutCore = !isAnime && ScreenImpactFrameState.LutCore;

                bool hasAttackerRenderers = ScreenImpactFrameState.SubjectRenderers != null && ScreenImpactFrameState.SubjectRenderers.Length > 0;
                bool hasTargetRenderers = ScreenImpactFrameState.TargetRenderers != null && ScreenImpactFrameState.TargetRenderers.Length > 0;
                bool useSubjectSilhouette = isAnime
                    && ScreenImpactFrameState.SubjectSilhouetteOnly
                    && (hasAttackerRenderers || hasTargetRenderers);

                bool floorSilhouettes = !isAnime
                    && grade
                    && ScreenImpactFrameState.SilhouetteFloor
                    && ScreenImpactFrameState.FlashAmount > 0.001f;

                TextureHandle silhouette = TextureHandle.nullHandle;
                if (useSubjectSilhouette)
                {
                    silhouette = RecordSubjectSilhouetteMask(
                        renderGraph,
                        resourcesData,
                        cameraData,
                        ScreenImpactFrameState.SubjectRenderers,
                        ScreenImpactFrameState.TargetRenderers);
                    useSubjectSilhouette = silhouette.IsValid();
                }
                else if (floorSilhouettes)
                {
                    silhouette = RecordSilhouetteMask(renderGraph, frameData, resourcesData, cameraData);
                    floorSilhouettes = silhouette.IsValid();
                }

                bool hasSilhouette = useSubjectSilhouette || floorSilhouettes;

                using (var builder = renderGraph.AddRasterRenderPass<BlitPassData>("Screen Impact Filter", out BlitPassData passData, profilingSampler))
                {
                    passData.Material = m_Material;
                    bool useVefectsOverview = ScreenImpactFrameState.AnimeStage == ScreenImpactAnimeStage.VefectsOverview
                        && m_Material.passCount > 2;
                    bool useProcedural = ScreenImpactFrameState.AnimeStage == ScreenImpactAnimeStage.ProceduralCollision
                        && m_Material.passCount > 1;
                    passData.PassIndex = useVefectsOverview ? 2 : (useProcedural ? 1 : 0);
                    passData.SourceTexture = source;
                    passData.Silhouette = silhouette;
                    passData.HasSilhouette = hasSilhouette;
                    passData.NoiseTexture = m_NoiseTexture;
                    passData.LutCoreMask = m_LutCoreMask;
                    passData.Tint = ScreenImpactFrameState.Tint;
                    passData.FlashAmount = ScreenImpactFrameState.FlashAmount;
                    passData.ImpactCenter = new Vector4(
                        center.x,
                        center.y,
                        aspect,
                        ScreenImpactFrameState.EffectTime);
                    passData.DistortParams = new Vector4(
                        warp ? 1f : 0f,
                        ScreenImpactFrameState.DistortAmount,
                        BaseSize.x,
                        BaseSize.y);
                    passData.DistortMotion = new Vector4(
                        BaseSpeed.x,
                        BaseSpeed.y,
                        ScreenImpactFrameState.DistortIntensity,
                        ScreenImpactFrameState.DistortSize);
                    passData.DistortGrade = new Vector4(
                        ScreenImpactFrameState.DistortBoost,
                        ScreenImpactFrameState.DistortContrast,
                        ScreenImpactFrameState.DistortDesaturate,
                        0f);
                    passData.DistortGradeBase = new Vector4(
                        MaterialBoost,
                        ScreenImpactFrameState.DistortRadius,
                        grade ? 1f : 0f,
                        0f);
                    passData.LutCoreParams = new Vector4(
                        lutCore ? 1f : 0f,
                        ScreenImpactFrameState.LutCoreAmount,
                        ScreenImpactFrameState.LutCoreAmplitude,
                        ScreenImpactFrameState.LutCoreDistortAmount);
                    passData.LutCoreMotion = new Vector4(
                        ScreenImpactFrameState.LutCorePan,
                        ScreenImpactFrameState.LutCoreSize,
                        (float)ScreenImpactFrameState.LutCoreMode,
                        0f);
                    passData.SilhouetteParams = new Vector4(
                        floorSilhouettes ? 1f : 0f,
                        ScreenImpactFrameState.SilhouetteThreshold,
                        ScreenImpactFrameState.SilhouetteEdge,
                        ScreenImpactFrameState.SilhouetteMode == ScreenImpactFloorMode.Tone ? 1f : 0f);
                    passData.SilhouetteTexel = new Vector4(1f / width, 1f / height, width, height);
                    passData.AnimeParams = isAnime
                        ? new Vector4(
                            (float)ScreenImpactFrameState.AnimeStage,
                            ScreenImpactFrameState.AnimeStepNormalizedTime,
                            ScreenImpactFrameState.AnimeSphereRadius,
                            ScreenImpactFrameState.AnimeSpikeIntensity)
                        : Vector4.zero;
                    passData.AnimeDir = isAnime
                        ? new Vector4(
                            ScreenImpactFrameState.AnimeScreenDirection.x,
                            ScreenImpactFrameState.AnimeScreenDirection.y,
                            ScreenImpactFrameState.AnimeBlurStrength,
                            useSubjectSilhouette ? 1f : 0f)
                        : Vector4.zero;
                    passData.AnimeInk = ScreenImpactFrameState.AnimeInkColor;
                    passData.AnimePaper = ScreenImpactFrameState.AnimePaperColor;
                    passData.AnimeAccent = ScreenImpactFrameState.AnimeAccentColor;
                    passData.AnimeRimA = ScreenImpactFrameState.AnimeRimColorA;
                    passData.AnimeRimB = ScreenImpactFrameState.AnimeRimColorB;
                    passData.ProcActors = new Vector4(
                        ScreenImpactFrameState.TargetUV.x,
                        ScreenImpactFrameState.TargetUV.y,
                        ScreenImpactFrameState.AttackerUV.x,
                        ScreenImpactFrameState.AttackerUV.y);
                    passData.ProcMetrics = new Vector4(
                        ScreenImpactFrameState.ProceduralSeed,
                        ScreenImpactFrameState.ProceduralIntensity,
                        ScreenImpactFrameState.TargetScreenRadius,
                        (float)ScreenImpactFrameState.ProceduralStyleIndex);
                    passData.ProcTuning = new Vector4(
                        ScreenImpactFrameState.ProceduralTargetEmphasis,
                        ScreenImpactFrameState.ProceduralDistortionStrength,
                        ScreenImpactFrameState.ProceduralVariationAmount,
                        ScreenImpactFrameState.ContactToTargetDist);
                    passData.ProcSpatial = ScreenImpactFrameState.ProceduralSpatialMetrics;
                    passData.ProcSpaceDir = ScreenImpactFrameState.ProceduralSpatialOpenSpace;
                    passData.VefectsParamsA = ScreenImpactFrameState.VefectsParamsA;
                    passData.VefectsParamsB = ScreenImpactFrameState.VefectsParamsB;
                    passData.VefectsZapColor = ScreenImpactFrameState.VefectsZapColor;

                    builder.UseTexture(passData.SourceTexture, AccessFlags.Read);
                    if (hasSilhouette)
                        builder.UseTexture(passData.Silhouette, AccessFlags.Read);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (BlitPassData data, RasterGraphContext context) =>
                    {
                        SharedPropertyBlock.Clear();
                        SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                        SharedPropertyBlock.SetTexture(SourceTextureId, data.SourceTexture);
                        SharedPropertyBlock.SetColor(ImpactTintId, data.Tint);
                        SharedPropertyBlock.SetFloat(FlashAmountId, data.FlashAmount);
                        SharedPropertyBlock.SetVector(ImpactCenterId, data.ImpactCenter);
                        SharedPropertyBlock.SetVector(ImpactDistortParamsId, data.DistortParams);
                        SharedPropertyBlock.SetVector(ImpactDistortMotionId, data.DistortMotion);
                        SharedPropertyBlock.SetVector(ImpactDistortGradeId, data.DistortGrade);
                        SharedPropertyBlock.SetVector(ImpactDistortGradeBaseId, data.DistortGradeBase);
                        SharedPropertyBlock.SetVector(ImpactLutCoreParamsId, data.LutCoreParams);
                        SharedPropertyBlock.SetVector(ImpactLutCoreMotionId, data.LutCoreMotion);
                        SharedPropertyBlock.SetVector(ImpactSilhouetteParamsId, data.SilhouetteParams);
                        SharedPropertyBlock.SetVector(ImpactSilhouetteTexelId, data.SilhouetteTexel);
                        SharedPropertyBlock.SetVector(ImpactAnimeParamsId, data.AnimeParams);
                        SharedPropertyBlock.SetVector(ImpactAnimeDirId, data.AnimeDir);
                        SharedPropertyBlock.SetColor(ImpactAnimeInkId, data.AnimeInk);
                        SharedPropertyBlock.SetColor(ImpactAnimePaperId, data.AnimePaper);
                        SharedPropertyBlock.SetColor(ImpactAnimeAccentId, data.AnimeAccent);
                        SharedPropertyBlock.SetColor(ImpactAnimeRimAId, data.AnimeRimA);
                        SharedPropertyBlock.SetColor(ImpactAnimeRimBId, data.AnimeRimB);
                        SharedPropertyBlock.SetVector(ImpactProcActorsId, data.ProcActors);
                        SharedPropertyBlock.SetVector(ImpactProcMetricsId, data.ProcMetrics);
                        SharedPropertyBlock.SetVector(ImpactProcTuningId, data.ProcTuning);
                        SharedPropertyBlock.SetVector(ImpactProcSpatialId, data.ProcSpatial);
                        SharedPropertyBlock.SetVector(ImpactProcSpaceDirId, data.ProcSpaceDir);
                        SharedPropertyBlock.SetVector(ImpactVefectsParamsAId, data.VefectsParamsA);
                        SharedPropertyBlock.SetVector(ImpactVefectsParamsBId, data.VefectsParamsB);
                        SharedPropertyBlock.SetColor(ImpactVefectsZapColorId, data.VefectsZapColor);
                        SharedPropertyBlock.SetTexture(
                            ImpactSilhouetteId,
                            data.HasSilhouette ? (Texture)data.Silhouette : Texture2D.blackTexture);

                        bool useNoise = data.NoiseTexture != null;
                        SharedPropertyBlock.SetFloat(UseImpactNoiseId, useNoise ? 1f : 0f);
                        if (useNoise)
                            SharedPropertyBlock.SetTexture(ImpactNoiseTextureId, data.NoiseTexture);

                        bool useLutMask = data.LutCoreMask != null;
                        SharedPropertyBlock.SetFloat(UseImpactLutCoreMaskId, useLutMask ? 1f : 0f);
                        if (useLutMask)
                            SharedPropertyBlock.SetTexture(ImpactLutCoreMaskId, data.LutCoreMask);

                        context.cmd.DrawProcedural(
                            Matrix4x4.identity,
                            data.Material,
                            data.PassIndex,
                            MeshTopology.Triangles,
                            3,
                            1,
                            SharedPropertyBlock);
                    });
                }

                resourcesData.cameraColor = destination;
            }

            /// <summary>
            /// Draws every opaque renderer with the silhouette override shader, so the filter can
            /// floor each object to one tone instead of classifying shaded pixels one by one.
            /// Override shaders keep per-material values (_BaseColor / _BaseMap) but skip the SRP
            /// Batcher — acceptable because this only runs on flash frames.
            /// </summary>
            private TextureHandle RecordSilhouetteMask(
                RenderGraph renderGraph,
                ContextContainer frameData,
                UniversalResourceData resourcesData,
                UniversalCameraData cameraData)
            {
                if (m_SilhouetteShader == null || cameraData.camera == null)
                    return TextureHandle.nullHandle;

                if (!resourcesData.activeDepthTexture.IsValid())
                    return TextureHandle.nullHandle;

                UniversalRenderingData renderingData = frameData.Get<UniversalRenderingData>();

                TextureDesc colorDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                colorDesc.name = "_ScreenImpactSilhouette";
                colorDesc.format = GraphicsFormat.R8G8B8A8_UNorm;
                colorDesc.msaaSamples = MSAASamples.None;
                colorDesc.bindTextureMS = false;
                colorDesc.filterMode = FilterMode.Point;
                colorDesc.wrapMode = TextureWrapMode.Clamp;
                colorDesc.clearBuffer = true;
                colorDesc.clearColor = Color.clear;

                // Own depth buffer: this runs after post processing, so URP's depth is long gone
                // as a writable attachment and its sample count would not match ours anyway.
                TextureDesc depthDesc = renderGraph.GetTextureDesc(resourcesData.activeDepthTexture);
                depthDesc.name = "_ScreenImpactSilhouetteDepth";
                depthDesc.msaaSamples = MSAASamples.None;
                depthDesc.bindTextureMS = false;
                depthDesc.clearBuffer = true;

                TextureHandle color = renderGraph.CreateTexture(colorDesc);
                TextureHandle depth = renderGraph.CreateTexture(depthDesc);

                var sortingSettings = new SortingSettings(cameraData.camera)
                {
                    criteria = cameraData.defaultOpaqueSortFlags
                };

                var drawingSettings = new DrawingSettings(ForwardShaderTag, sortingSettings)
                {
                    overrideShader = m_SilhouetteShader,
                    overrideShaderPassIndex = 0,
                    enableInstancing = true,
                    perObjectData = PerObjectData.None
                };

                var filteringSettings = new FilteringSettings(RenderQueueRange.opaque);
                var listParams = new RendererListParams(
                    renderingData.cullResults,
                    drawingSettings,
                    filteringSettings);

                using (var builder = renderGraph.AddRasterRenderPass<SilhouettePassData>(
                           "Screen Impact Silhouette",
                           out SilhouettePassData passData,
                           m_SilhouetteSampler))
                {
                    passData.RendererList = renderGraph.CreateRendererList(listParams);
                    builder.UseRendererList(passData.RendererList);
                    builder.SetRenderAttachment(color, 0, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(depth, AccessFlags.Write);
                    builder.AllowPassCulling(false);

                    builder.SetRenderFunc(static (SilhouettePassData data, RasterGraphContext context) =>
                    {
                        context.cmd.DrawRendererList(data.RendererList);
                    });
                }

                return color;
            }

            /// <summary>
            /// Draws ONLY the explicitly registered actor renderers (Attacker in Pass 1 -> R channel,
            /// Struck Target in Pass 2 -> G channel, view-space NdotV -> B channel) into a shared depth-tested
            /// actor mask so both Niko and the struck enemy participate cleanly with accurate 3D occlusion
            /// while the orthographic ground plane stays excluded.
            /// </summary>
            private TextureHandle RecordSubjectSilhouetteMask(
                RenderGraph renderGraph,
                UniversalResourceData resourcesData,
                UniversalCameraData cameraData,
                Renderer[] attackerRenderers,
                Renderer[] targetRenderers)
            {
                if (m_SilhouetteMaterial == null || m_SilhouetteMaterial.shader == null || cameraData.camera == null)
                    return TextureHandle.nullHandle;

                bool hasAny = (attackerRenderers != null && attackerRenderers.Length > 0) ||
                              (targetRenderers != null && targetRenderers.Length > 0);
                if (!resourcesData.activeDepthTexture.IsValid() || !hasAny)
                    return TextureHandle.nullHandle;

                TextureDesc colorDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                colorDesc.name = "_ScreenImpactSubjectSilhouette";
                colorDesc.format = GraphicsFormat.R8G8B8A8_UNorm;
                colorDesc.msaaSamples = MSAASamples.None;
                colorDesc.bindTextureMS = false;
                colorDesc.filterMode = FilterMode.Point;
                colorDesc.wrapMode = TextureWrapMode.Clamp;
                colorDesc.clearBuffer = true;
                colorDesc.clearColor = Color.clear;

                TextureDesc depthDesc = renderGraph.GetTextureDesc(resourcesData.activeDepthTexture);
                depthDesc.name = "_ScreenImpactSubjectSilhouetteDepth";
                depthDesc.msaaSamples = MSAASamples.None;
                depthDesc.bindTextureMS = false;
                depthDesc.clearBuffer = true;

                TextureHandle color = renderGraph.CreateTexture(colorDesc);
                TextureHandle depth = renderGraph.CreateTexture(depthDesc);

                using (var builder = renderGraph.AddRasterRenderPass<SubjectSilhouettePassData>(
                           "Screen Impact Subject Silhouette",
                           out SubjectSilhouettePassData passData,
                           m_SubjectSilhouetteSampler))
                {
                    passData.SilhouetteMaterial = m_SilhouetteMaterial;
                    passData.AttackerRenderers = attackerRenderers;
                    passData.TargetRenderers = targetRenderers;
                    passData.AttackerPassIndex = m_SilhouetteMaterial.passCount > 1 ? 1 : 0;
                    passData.TargetPassIndex = m_SilhouetteMaterial.passCount > 2 ? 2 : passData.AttackerPassIndex;
                    builder.SetRenderAttachment(color, 0, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(depth, AccessFlags.Write);
                    builder.AllowPassCulling(false);

                    builder.SetRenderFunc(static (SubjectSilhouettePassData data, RasterGraphContext context) =>
                    {
                        Material mat = data.SilhouetteMaterial;
                        if (mat == null)
                            return;

                        DrawActorRendererSet(context.cmd, data.AttackerRenderers, mat, data.AttackerPassIndex);
                        DrawActorRendererSet(context.cmd, data.TargetRenderers, mat, data.TargetPassIndex);
                    });
                }

                return color;
            }

            private static void DrawActorRendererSet(RasterCommandBuffer cmd, Renderer[] list, Material mat, int passIdx)
            {
                if (list == null || list.Length == 0)
                    return;

                for (int i = 0; i < list.Length; i++)
                {
                    Renderer r = list[i];
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy)
                        continue;

                    int subCount = 1;
                    if (r is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                        subCount = Mathf.Max(1, smr.sharedMesh.subMeshCount);
                    else if (r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
                        subCount = Mathf.Max(1, mf.sharedMesh.subMeshCount);

                    for (int sub = 0; sub < subCount; sub++)
                    {
                        cmd.DrawRenderer(r, mat, sub, passIdx);
                    }
                }
            }
        }
    }
}
