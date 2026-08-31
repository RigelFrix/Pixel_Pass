using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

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

        m_Pass.SetSilhouetteShader(m_SilhouetteMaterial != null ? m_SilhouetteMaterial.shader : null);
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
        private static readonly MaterialPropertyBlock SharedPropertyBlock = new MaterialPropertyBlock();
        private static readonly ShaderTagId ForwardShaderTag = new ShaderTagId("UniversalForward");

        private static readonly Vector2 BaseSize = new Vector2(1f, 0.01f);
        private static readonly Vector2 BaseSpeed = new Vector2(0.1f, -0.1f);
        private const float MaterialBoost = 10f;

        private readonly Material m_Material;
        private readonly ProfilingSampler m_SilhouetteSampler = new ProfilingSampler("Screen Impact Silhouette");
        private Shader m_SilhouetteShader;
        private Texture2D m_NoiseTexture;
        private Texture2D m_LutCoreMask;

        private sealed class BlitPassData
        {
            public Material Material;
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
        }

        private sealed class SilhouettePassData
        {
            public RendererListHandle RendererList;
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
            m_SilhouetteShader = silhouetteMaterial != null ? silhouetteMaterial.shader : null;
            m_NoiseTexture = noiseTexture;
            m_LutCoreMask = lutCoreMask;
            requiresIntermediateTexture = true;
        }

        public void SetSilhouetteShader(Shader shader)
        {
            if (shader != null)
                m_SilhouetteShader = shader;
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
            bool grade = ScreenImpactFrameState.ScreenGrade;
            bool warp = ScreenImpactFrameState.ScreenWarp;
            bool lutCore = ScreenImpactFrameState.LutCore;

            bool floorSilhouettes = grade
                && ScreenImpactFrameState.SilhouetteFloor
                && ScreenImpactFrameState.FlashAmount > 0.001f;

            TextureHandle silhouette = floorSilhouettes
                ? RecordSilhouetteMask(renderGraph, frameData, resourcesData, cameraData)
                : TextureHandle.nullHandle;
            floorSilhouettes = silhouette.IsValid();

            using (var builder = renderGraph.AddRasterRenderPass<BlitPassData>("Screen Impact Filter", out BlitPassData passData, profilingSampler))
            {
                passData.Material = m_Material;
                passData.SourceTexture = source;
                passData.Silhouette = silhouette;
                passData.HasSilhouette = floorSilhouettes;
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

                builder.UseTexture(passData.SourceTexture, AccessFlags.Read);
                if (floorSilhouettes)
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
                        0,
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
    }
}
