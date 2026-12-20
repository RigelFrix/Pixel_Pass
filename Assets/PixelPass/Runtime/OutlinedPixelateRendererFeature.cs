using EtherealStar.ScreenImpact;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PixelPass
{
    public sealed class OutlinedPixelateRendererFeature : ScriptableRendererFeature
    {
        private const string MaterialResourcePath = "PixelPass/OutlinedPixelate";

        [SerializeField]
        [HideInInspector]
        private Material m_Material;

        [SerializeField]
        [Min(16)]
        [Tooltip("Grid height used for cameras that have no Pixel Perfect Grid of their own, such as the Scene view. " +
                 "Ignored whenever a Pixel Perfect Grid exists, since its settings are used instead so previews match the game.")]
        private int m_FallbackReferencePixelHeight = 360;

        private Material m_LayerMaskMaterial;
        private OutlinedPixelatePass m_Pass;

        public void SetMaterial(Material material)
        {
            m_Material = material;
        }

        public override void Create()
        {
            if (m_Material == null)
                m_Material = Resources.Load<Material>(MaterialResourcePath);

#if UNITY_EDITOR
            if (m_Material == null)
                m_Material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/PixelPass/Resources/PixelPass/OutlinedPixelate.mat");
#endif

            if (m_LayerMaskMaterial == null)
            {
                Shader maskShader = Shader.Find("Hidden/PixelPass/OutlinedPixelateMask");
#if UNITY_EDITOR
                if (maskShader == null)
                    maskShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(
                        "Assets/PixelPass/Shaders/OutlinedPixelateMask.shader");
#endif
                if (maskShader == null)
                    maskShader = Shader.Find("Universal Render Pipeline/Unlit");

                if (maskShader != null)
                {
                    m_LayerMaskMaterial = CoreUtils.CreateEngineMaterial(maskShader);
                    m_LayerMaskMaterial.name = "OutlinedPixelate_LayerMask";
                }
            }

            m_Pass = m_Material != null && m_LayerMaskMaterial != null
                ? new OutlinedPixelatePass(name, m_Material, m_LayerMaskMaterial)
                : null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (m_Material == null || m_Pass == null)
                return;

            if (renderingData.cameraData.cameraType == CameraType.Preview ||
                renderingData.cameraData.cameraType == CameraType.Reflection)
            {
                return;
            }

            // Hit flash needs the unpixelated frame: skip PixelPass while Screen Impact
            // is active. Camera snap / grid math stay untouched.
            if (ScreenImpactFrameState.IsActive)
                return;

            OutlinedPixelateVolume volume = VolumeManager.instance.stack?.GetComponent<OutlinedPixelateVolume>();
            if (volume == null || !volume.IsActive())
                return;

            PixelPerfectGrid activeGrid = PixelPerfectGrid.Active;
            int referenceHeight = activeGrid != null ? activeGrid.ReferencePixelHeight : m_FallbackReferencePixelHeight;
            int maxUpscale = activeGrid != null ? activeGrid.MaxUpscaleFactor : 16;

            m_Pass.renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            m_Pass.ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
            m_Pass.Setup(volume, ResolveGrid(renderingData.cameraData.camera), referenceHeight, maxUpscale);

            renderer.EnqueuePass(m_Pass);
        }

        /// <summary>
        /// Only the grid's own camera gets the pixel perfect treatment. Scene view and any
        /// secondary camera fall back to the volume's reference grid so the editor still
        /// previews the effect without inheriting the game camera's snap state.
        /// </summary>
        private static PixelPerfectGrid ResolveGrid(Camera camera)
        {
            PixelPerfectGrid grid = PixelPerfectGrid.Active;
            if (grid == null || !grid.isActiveAndEnabled || grid.TargetCamera != camera)
            {
                return null;
            }

            return grid;
        }

        protected override void Dispose(bool disposing)
        {
            m_Pass = null;
            CoreUtils.Destroy(m_LayerMaskMaterial);
            m_LayerMaskMaterial = null;
        }

        private sealed class OutlinedPixelatePass : ScriptableRenderPass
        {
            private static readonly int SourceTextureId = Shader.PropertyToID("_SourceTexture");
            private static readonly int LowColorTextureId = Shader.PropertyToID("_LowColorTexture");
            private static readonly int LowDepthTextureId = Shader.PropertyToID("_LowDepthTexture");
            private static readonly int LowNormalTextureId = Shader.PropertyToID("_LowNormalTexture");
            private static readonly int LowMaskTextureId = Shader.PropertyToID("_LowMaskTexture");
            private static readonly int LowOutlineMaskTextureId = Shader.PropertyToID("_LowOutlineMaskTexture");
            private static readonly int LowOutlineExcludeMaskTextureId = Shader.PropertyToID("_LowOutlineExcludeMaskTexture");
            private static readonly int LowEdgeTextureId = Shader.PropertyToID("_LowEdgeTexture");
            private static readonly int CompositeTextureId = Shader.PropertyToID("_CompositeTexture");
            private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int LowResolutionId = Shader.PropertyToID("_LowResolution");
            private static readonly int NormalEdgeStrengthId = Shader.PropertyToID("_NormalEdgeStrength");
            private static readonly int DepthEdgeStrengthId = Shader.PropertyToID("_DepthEdgeStrength");
            private static readonly int DepthEdgeThresholdId = Shader.PropertyToID("_DepthEdgeThreshold");
            private static readonly int DepthEdgeSoftnessId = Shader.PropertyToID("_DepthEdgeSoftness");
            private static readonly int NormalEdgeThresholdId = Shader.PropertyToID("_NormalEdgeThreshold");
            private static readonly int NormalEdgeDepthToleranceId = Shader.PropertyToID("_NormalEdgeDepthTolerance");
            private static readonly int NormalEdgeBiasId = Shader.PropertyToID("_NormalEdgeBias");
            private static readonly int OutlineAdaptiveId = Shader.PropertyToID("_OutlineAdaptive");
            private static readonly int OutlineAdaptiveThresholdId = Shader.PropertyToID("_OutlineAdaptiveThreshold");
            private static readonly int OutlineAdaptiveSoftnessId = Shader.PropertyToID("_OutlineAdaptiveSoftness");
            private static readonly int OutlineAdaptiveLiftId = Shader.PropertyToID("_OutlineAdaptiveLift");
            private static readonly int OutlineAdaptiveSmoothingId = Shader.PropertyToID("_OutlineAdaptiveSmoothing");
            private static readonly int UseLayerMaskId = Shader.PropertyToID("_UseLayerMask");
            private static readonly int UseOutlineMaskId = Shader.PropertyToID("_UseOutlineMask");
            private static readonly int UseOutlineExcludeMaskId = Shader.PropertyToID("_UseOutlineExcludeMask");
            private static readonly int SubPixelOffsetId = Shader.PropertyToID("_SubPixelOffset");
            private static readonly List<ShaderTagId> SharedShaderTagIds = new List<ShaderTagId>(4);
            private static readonly MaterialPropertyBlock SharedPropertyBlock = new MaterialPropertyBlock();

            private readonly Material m_Material;
            private readonly Material m_LayerMaskMaterial;

            private float m_NormalEdgeStrength = 0.3f;
            private float m_DepthEdgeStrength = 0.4f;
            private EdgeTuning m_EdgeTuning = EdgeTuning.Default;
            private OutlineRecolor m_OutlineRecolor = OutlineRecolor.Default;
            private bool m_PixelationEnabled = true;
            private int m_PixelMultiplier = 1;
            private int m_ReferencePixelHeight = 360;
            private int m_MaxUpscaleFactor = 16;
            private bool m_UseLayerMask;
            private bool m_UseOutlineOnlyMask;
            private bool m_UseOutlineExcludedMask;
            private LayerMask m_AffectedLayers = ~0;
            private LayerMask m_OutlineOnlyLayers = 0;
            private LayerMask m_OutlineExcludedLayers = 0;
            private int m_GridWidth;
            private int m_GridHeight;
            private Vector2 m_SubPixelOffset;

            private enum ShaderPassIndex
            {
                CopySource = 0,
                CopyDepth = 1,
                CopyNormals = 2,
                EdgeFactor = 3,
                Composite = 4,
                Upscale = 5
            }

            public OutlinedPixelatePass(string passName, Material material, Material layerMaskMaterial)
            {
                profilingSampler = new ProfilingSampler(passName);
                m_Material = material;
                m_LayerMaskMaterial = layerMaskMaterial;
                requiresIntermediateTexture = true;
            }

            public void Setup(OutlinedPixelateVolume volume, PixelPerfectGrid grid, int referencePixelHeight, int maxUpscaleFactor)
            {
                m_NormalEdgeStrength = Mathf.Max(0f, volume.normalEdgeStrength.value);
                m_DepthEdgeStrength = Mathf.Max(0f, volume.depthEdgeStrength.value);
                m_EdgeTuning = EdgeTuning.FromVolume(volume);
                m_OutlineRecolor = OutlineRecolor.FromVolume(volume);
                m_PixelationEnabled = volume.pixelation.value;
                m_PixelMultiplier = Mathf.Max(1, volume.pixelSizeMultiplier.value);
                m_ReferencePixelHeight = referencePixelHeight;
                m_MaxUpscaleFactor = maxUpscaleFactor;
                m_AffectedLayers = volume.affectedLayers.value;
                m_OutlineOnlyLayers = volume.outlineOnlyLayers.value;
                m_OutlineExcludedLayers = volume.outlineExcludedLayers.value;
                m_UseLayerMask = ShouldUseLayerMask(m_AffectedLayers);
                m_UseOutlineOnlyMask = ShouldUseOutlineOnlyMask(m_OutlineOnlyLayers);
                m_UseOutlineExcludedMask = ShouldUseOutlineOnlyMask(m_OutlineExcludedLayers);

                if (grid != null)
                {
                    m_GridWidth = grid.GridWidth;
                    m_GridHeight = grid.GridHeight;
                    m_SubPixelOffset = grid.SubPixelOffset;
                }
                else
                {
                    m_GridWidth = 0;
                    m_GridHeight = 0;
                    m_SubPixelOffset = Vector2.zero;
                }
            }

            private static bool ShouldUseLayerMask(int layerMask)
            {
                return !IsAllLayersMask(layerMask);
            }

            private static bool IsAllLayersMask(int layerMask)
            {
                return layerMask == -1;
            }

            private static bool ShouldUseOutlineOnlyMask(int layerMask)
            {
                return layerMask != 0;
            }

            /// <summary>
            /// Grid for a camera that has no <see cref="PixelPerfectGrid"/> of its own. Uses the same
            /// whole number rule so the Scene view previews the same chunkiness as the game.
            /// </summary>
            private Vector2Int GetFallbackGridSize(int width, int height)
            {
                if (!m_PixelationEnabled)
                {
                    return new Vector2Int(width, height);
                }

                int scale = PixelPerfectGrid.ComputeUpscaleFactor(height, m_ReferencePixelHeight, m_MaxUpscaleFactor)
                            * m_PixelMultiplier;
                return PixelPerfectGrid.ComputeGridSize(width, height, scale);
            }

            private static TextureDesc CreateLowResolutionDesc(RenderGraph renderGraph, TextureHandle referenceTexture, int width, int height, string name)
            {
                TextureDesc desc = renderGraph.GetTextureDesc(referenceTexture);
                desc.width = width;
                desc.height = height;
                desc.name = name;
                desc.msaaSamples = MSAASamples.None;
                desc.clearBuffer = false;
                desc.filterMode = FilterMode.Point;
                desc.wrapMode = TextureWrapMode.Clamp;
                desc.useMipMap = false;
                desc.autoGenerateMips = false;
                desc.depthBufferBits = DepthBits.None;
                return desc;
            }

            private static void ExecuteCopyPass(RasterCommandBuffer cmd, Material material, int passIndex, RTHandle sourceTexture)
            {
                SharedPropertyBlock.Clear();
                SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));

                if (sourceTexture != null)
                    SharedPropertyBlock.SetTexture(SourceTextureId, sourceTexture);

                cmd.DrawProcedural(Matrix4x4.identity, material, passIndex, MeshTopology.Triangles, 3, 1, SharedPropertyBlock);
            }

            private static void ExecuteCompositePass(
                RasterCommandBuffer cmd,
                Material material,
                RTHandle lowColorTexture,
                RTHandle lowDepthTexture,
                RTHandle lowEdgeTexture,
                RTHandle lowMaskTexture,
                RTHandle lowOutlineExcludeMaskTexture,
                bool useLayerMask,
                bool useOutlineExcludeMask,
                Vector4 lowResolution,
                OutlineRecolor recolor)
            {
                SharedPropertyBlock.Clear();
                SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                SharedPropertyBlock.SetTexture(LowColorTextureId, lowColorTexture);
                SharedPropertyBlock.SetTexture(LowDepthTextureId, lowDepthTexture);
                SharedPropertyBlock.SetTexture(LowEdgeTextureId, lowEdgeTexture);

                if (lowMaskTexture != null)
                    SharedPropertyBlock.SetTexture(LowMaskTextureId, lowMaskTexture);

                if (lowOutlineExcludeMaskTexture != null)
                    SharedPropertyBlock.SetTexture(LowOutlineExcludeMaskTextureId, lowOutlineExcludeMaskTexture);

                SharedPropertyBlock.SetFloat(UseLayerMaskId, useLayerMask ? 1f : 0f);
                SharedPropertyBlock.SetFloat(UseOutlineExcludeMaskId, useOutlineExcludeMask ? 1f : 0f);

                // The outline reads its neighbours from the grid buffers, so it needs the same
                // texel step the edge pass used.
                SharedPropertyBlock.SetVector(LowResolutionId, lowResolution);
                recolor.Apply(SharedPropertyBlock);

                cmd.DrawProcedural(Matrix4x4.identity, material, (int)ShaderPassIndex.Composite, MeshTopology.Triangles, 3, 1, SharedPropertyBlock);
            }

            private static void ExecuteEdgePass(
                RasterCommandBuffer cmd,
                Material material,
                RTHandle lowDepthTexture,
                RTHandle lowNormalTexture,
                Vector4 lowResolution,
                float normalEdgeStrength,
                float depthEdgeStrength,
                EdgeTuning tuning)
            {
                SharedPropertyBlock.Clear();
                SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                SharedPropertyBlock.SetTexture(LowDepthTextureId, lowDepthTexture);
                SharedPropertyBlock.SetTexture(LowNormalTextureId, lowNormalTexture);
                SharedPropertyBlock.SetVector(LowResolutionId, lowResolution);
                SharedPropertyBlock.SetFloat(NormalEdgeStrengthId, normalEdgeStrength);
                SharedPropertyBlock.SetFloat(DepthEdgeStrengthId, depthEdgeStrength);
                SharedPropertyBlock.SetFloat(DepthEdgeThresholdId, tuning.DepthEdgeThreshold);
                SharedPropertyBlock.SetFloat(DepthEdgeSoftnessId, tuning.DepthEdgeSoftness);
                SharedPropertyBlock.SetFloat(NormalEdgeThresholdId, tuning.NormalEdgeThreshold);
                SharedPropertyBlock.SetFloat(NormalEdgeDepthToleranceId, tuning.NormalEdgeDepthTolerance);
                SharedPropertyBlock.SetVector(NormalEdgeBiasId, tuning.NormalEdgeBias);

                cmd.DrawProcedural(Matrix4x4.identity, material, (int)ShaderPassIndex.EdgeFactor, MeshTopology.Triangles, 3, 1, SharedPropertyBlock);
            }

            private static void ExecuteUpscalePass(
                RasterCommandBuffer cmd,
                Material material,
                RTHandle sourceTexture,
                RTHandle compositeTexture,
                RTHandle lowColorTexture,
                RTHandle lowDepthTexture,
                RTHandle lowEdgeTexture,
                RTHandle lowMaskTexture,
                RTHandle lowOutlineMaskTexture,
                bool useLayerMask,
                bool useOutlineMask,
                Vector4 subPixelOffset,
                Vector4 lowResolution,
                OutlineRecolor recolor)
            {
                SharedPropertyBlock.Clear();
                SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                SharedPropertyBlock.SetVector(SubPixelOffsetId, subPixelOffset);
                SharedPropertyBlock.SetTexture(SourceTextureId, sourceTexture);
                SharedPropertyBlock.SetTexture(CompositeTextureId, compositeTexture);
                SharedPropertyBlock.SetTexture(LowColorTextureId, lowColorTexture);
                SharedPropertyBlock.SetTexture(LowDepthTextureId, lowDepthTexture);
                SharedPropertyBlock.SetTexture(LowEdgeTextureId, lowEdgeTexture);

                if (lowMaskTexture != null)
                    SharedPropertyBlock.SetTexture(LowMaskTextureId, lowMaskTexture);

                if (lowOutlineMaskTexture != null)
                    SharedPropertyBlock.SetTexture(LowOutlineMaskTextureId, lowOutlineMaskTexture);

                SharedPropertyBlock.SetFloat(UseLayerMaskId, useLayerMask ? 1f : 0f);
                SharedPropertyBlock.SetFloat(UseOutlineMaskId, useOutlineMask ? 1f : 0f);

                // Outline-only layers keep their original colour but take the same edge, so they
                // need the same neighbourhood inputs as the composite.
                SharedPropertyBlock.SetVector(LowResolutionId, lowResolution);
                recolor.Apply(SharedPropertyBlock);

                cmd.DrawProcedural(Matrix4x4.identity, material, (int)ShaderPassIndex.Upscale, MeshTopology.Triangles, 3, 1, SharedPropertyBlock);
            }

            private TextureHandle CreateFullResolutionLayerMask(
                RenderGraph renderGraph,
                ContextContainer frameData,
                UniversalResourceData resourcesData,
                LayerMask layerMask,
                string textureName,
                string renderPassName)
            {
                using (var builder = renderGraph.AddRasterRenderPass<LayerMaskPassData>(renderPassName, out LayerMaskPassData passData, profilingSampler))
                {
                    TextureDesc maskDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                    maskDesc.name = textureName;
                    maskDesc.clearBuffer = true;
                    maskDesc.clearColor = Color.black;
                    maskDesc.msaaSamples = MSAASamples.None;
                    maskDesc.format = GraphicsFormat.R8_UNorm;
                    maskDesc.filterMode = FilterMode.Point;
                    maskDesc.wrapMode = TextureWrapMode.Clamp;
                    maskDesc.depthBufferBits = DepthBits.None;

                    TextureHandle maskTexture = renderGraph.CreateTexture(maskDesc);
                    passData.rendererListHandle = CreateLayerMaskRendererList(frameData, renderGraph, layerMask, m_LayerMaskMaterial);

                    builder.UseRendererList(passData.rendererListHandle);
                    builder.SetRenderAttachment(maskTexture, 0, AccessFlags.Write);
                    builder.SetRenderAttachmentDepth(resourcesData.activeDepthTexture, AccessFlags.Read);

                    builder.SetRenderFunc(static (LayerMaskPassData data, RasterGraphContext context) =>
                    {
                        context.cmd.ClearRenderTarget(RTClearFlags.Color, Color.black, 1f, 0);
                        context.cmd.DrawRendererList(data.rendererListHandle);
                    });

                    return maskTexture;
                }
            }

            private TextureHandle CreateLowResolutionMask(
                RenderGraph renderGraph,
                UniversalResourceData resourcesData,
                TextureHandle fullMaskTexture,
                int lowWidth,
                int lowHeight,
                string textureName,
                string renderPassName)
            {
                if (!fullMaskTexture.IsValid())
                    return TextureHandle.nullHandle;

                TextureDesc lowMaskDesc = CreateLowResolutionDesc(renderGraph, resourcesData.activeColorTexture, lowWidth, lowHeight, textureName);
                lowMaskDesc.format = GraphicsFormat.R8_UNorm;
                TextureHandle lowMaskTexture = renderGraph.CreateTexture(lowMaskDesc);

                using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>(renderPassName, out CopyPassData passData, profilingSampler))
                {
                    passData.material = m_Material;
                    passData.passIndex = (int)ShaderPassIndex.CopySource;
                    passData.sourceTexture = fullMaskTexture;

                    builder.UseTexture(passData.sourceTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(lowMaskTexture, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (CopyPassData data, RasterGraphContext context) =>
                    {
                        ExecuteCopyPass(context.cmd, data.material, data.passIndex, data.sourceTexture);
                    });
                }

                return lowMaskTexture;
            }

            private static RendererListHandle CreateLayerMaskRendererList(
                ContextContainer frameData,
                RenderGraph renderGraph,
                LayerMask layerMask,
                Material overrideMaterial)
            {
                UniversalRenderingData universalRenderingData = frameData.Get<UniversalRenderingData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                UniversalLightData lightData = frameData.Get<UniversalLightData>();

                FilteringSettings filterSettings = new FilteringSettings(RenderQueueRange.opaque, layerMask);
                SharedShaderTagIds.Clear();
                AddSupportedShaderTags(SharedShaderTagIds);

                DrawingSettings drawSettings = RenderingUtils.CreateDrawingSettings(
                    SharedShaderTagIds,
                    universalRenderingData,
                    cameraData,
                    lightData,
                    cameraData.defaultOpaqueSortFlags);

                drawSettings.overrideMaterial = overrideMaterial;
                drawSettings.overrideMaterialPassIndex = 0;

                RendererListParams parameters = new RendererListParams(
                    universalRenderingData.cullResults,
                    drawSettings,
                    filterSettings);

                return renderGraph.CreateRendererList(parameters);
            }

            private static void AddSupportedShaderTags(List<ShaderTagId> shaderTagIds)
            {
                shaderTagIds.Add(new ShaderTagId("UniversalGBuffer"));
                shaderTagIds.Add(new ShaderTagId("UniversalForwardOnly"));
                shaderTagIds.Add(new ShaderTagId("UniversalForward"));
                shaderTagIds.Add(new ShaderTagId("SRPDefaultUnlit"));
                shaderTagIds.Add(new ShaderTagId("LightweightForward"));
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resourcesData = frameData.Get<UniversalResourceData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();

                if (!resourcesData.activeColorTexture.IsValid() ||
                    !resourcesData.cameraDepthTexture.IsValid() ||
                    !resourcesData.cameraNormalsTexture.IsValid() ||
                    ((m_UseLayerMask || m_UseOutlineOnlyMask) && !resourcesData.activeDepthTexture.IsValid()))
                {
                    return;
                }

                int targetWidth = Mathf.Max(1, cameraData.cameraTargetDescriptor.width);
                int targetHeight = Mathf.Max(1, cameraData.cameraTargetDescriptor.height);

                // The camera's own grid already accounts for the snap it applied this frame, so it
                // wins. Anything else, such as the Scene view, derives an equivalent grid instead.
                Vector2Int grid = m_GridWidth > 0 && m_GridHeight > 0
                    ? new Vector2Int(m_GridWidth, m_GridHeight)
                    : GetFallbackGridSize(targetWidth, targetHeight);

                // A render scale other than 1 breaks the whole number upscale the grid assumes,
                // so clamp rather than allocate a buffer larger than the target it feeds.
                int lowWidth = Mathf.Clamp(grid.x, 1, targetWidth);
                int lowHeight = Mathf.Clamp(grid.y, 1, targetHeight);
                Vector4 lowResolution = new Vector4(lowWidth, lowHeight, 1f / lowWidth, 1f / lowHeight);

                // The snap discarded a fraction of a grid pixel. Shifting the upscaled image
                // back by it restores smooth motion without moving the grid itself.
                Vector4 subPixelOffset = new Vector4(
                    m_SubPixelOffset.x / lowWidth,
                    m_SubPixelOffset.y / lowHeight,
                    0f,
                    0f);

                TextureHandle fullLayerMaskTexture = TextureHandle.nullHandle;
                if (m_UseLayerMask)
                {
                    fullLayerMaskTexture = CreateFullResolutionLayerMask(
                        renderGraph,
                        frameData,
                        resourcesData,
                        m_AffectedLayers,
                        "_OutlinedPixelateLayerMask",
                        $"{passName} Layer Mask");
                }

                TextureHandle fullOutlineMaskTexture = TextureHandle.nullHandle;
                if (m_UseOutlineOnlyMask)
                {
                    fullOutlineMaskTexture = CreateFullResolutionLayerMask(
                        renderGraph,
                        frameData,
                        resourcesData,
                        m_OutlineOnlyLayers,
                        "_OutlinedPixelateOutlineMask",
                        $"{passName} Outline Mask");
                }

                TextureHandle fullOutlineExcludeMaskTexture = TextureHandle.nullHandle;
                if (m_UseOutlineExcludedMask)
                {
                    fullOutlineExcludeMaskTexture = CreateFullResolutionLayerMask(
                        renderGraph,
                        frameData,
                        resourcesData,
                        m_OutlineExcludedLayers,
                        "_OutlinedPixelateOutlineExcludeMask",
                        $"{passName} Outline Exclude Mask");
                }

                TextureDesc lowColorDesc = CreateLowResolutionDesc(renderGraph, resourcesData.activeColorTexture, lowWidth, lowHeight, "_OutlinedPixelateLowColor");
                TextureHandle lowColorTexture = renderGraph.CreateTexture(lowColorDesc);

                using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>($"{passName} Low Color", out CopyPassData passData, profilingSampler))
                {
                    passData.material = m_Material;
                    passData.passIndex = (int)ShaderPassIndex.CopySource;
                    passData.sourceTexture = resourcesData.activeColorTexture;

                    builder.UseTexture(passData.sourceTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(lowColorTexture, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (CopyPassData data, RasterGraphContext context) =>
                    {
                        ExecuteCopyPass(context.cmd, data.material, data.passIndex, data.sourceTexture);
                    });
                }

                TextureDesc lowDepthDesc = CreateLowResolutionDesc(renderGraph, resourcesData.activeColorTexture, lowWidth, lowHeight, "_OutlinedPixelateLowDepth");
                lowDepthDesc.format = GraphicsFormat.R32_SFloat;
                TextureHandle lowDepthTexture = renderGraph.CreateTexture(lowDepthDesc);

                using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>($"{passName} Low Depth", out CopyPassData passData, profilingSampler))
                {
                    passData.material = m_Material;
                    passData.passIndex = (int)ShaderPassIndex.CopyDepth;

                    builder.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(lowDepthTexture, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (CopyPassData data, RasterGraphContext context) =>
                    {
                        ExecuteCopyPass(context.cmd, data.material, data.passIndex, null);
                    });
                }

                TextureDesc lowNormalDesc = CreateLowResolutionDesc(renderGraph, resourcesData.activeColorTexture, lowWidth, lowHeight, "_OutlinedPixelateLowNormals");
                lowNormalDesc.format = GraphicsFormat.R16G16B16A16_SFloat;
                TextureHandle lowNormalTexture = renderGraph.CreateTexture(lowNormalDesc);

                using (var builder = renderGraph.AddRasterRenderPass<CopyPassData>($"{passName} Low Normals", out CopyPassData passData, profilingSampler))
                {
                    passData.material = m_Material;
                    passData.passIndex = (int)ShaderPassIndex.CopyNormals;

                    builder.UseTexture(resourcesData.cameraNormalsTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(lowNormalTexture, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (CopyPassData data, RasterGraphContext context) =>
                    {
                        ExecuteCopyPass(context.cmd, data.material, data.passIndex, null);
                    });
                }

                TextureHandle lowMaskTexture = CreateLowResolutionMask(
                    renderGraph,
                    resourcesData,
                    fullLayerMaskTexture,
                    lowWidth,
                    lowHeight,
                    "_OutlinedPixelateLowMask",
                    $"{passName} Low Mask");

                TextureHandle lowOutlineMaskTexture = CreateLowResolutionMask(
                    renderGraph,
                    resourcesData,
                    fullOutlineMaskTexture,
                    lowWidth,
                    lowHeight,
                    "_OutlinedPixelateLowOutlineMask",
                    $"{passName} Low Outline Mask");

                TextureHandle lowOutlineExcludeMaskTexture = CreateLowResolutionMask(
                    renderGraph,
                    resourcesData,
                    fullOutlineExcludeMaskTexture,
                    lowWidth,
                    lowHeight,
                    "_OutlinedPixelateLowOutlineExcludeMask",
                    $"{passName} Low Outline Exclude Mask");

                TextureDesc lowEdgeDesc = CreateLowResolutionDesc(renderGraph, resourcesData.activeColorTexture, lowWidth, lowHeight, "_OutlinedPixelateLowEdge");
                lowEdgeDesc.format = GraphicsFormat.R16_SFloat;
                TextureHandle lowEdgeTexture = renderGraph.CreateTexture(lowEdgeDesc);

                using (var builder = renderGraph.AddRasterRenderPass<EdgePassData>($"{passName} Edge Factor", out EdgePassData passData, profilingSampler))
                {
                    passData.material = m_Material;
                    passData.lowDepthTexture = lowDepthTexture;
                    passData.lowNormalTexture = lowNormalTexture;
                    passData.lowResolution = lowResolution;
                    passData.normalEdgeStrength = m_NormalEdgeStrength;
                    passData.depthEdgeStrength = m_DepthEdgeStrength;
                    passData.tuning = m_EdgeTuning;

                    builder.UseTexture(passData.lowDepthTexture, AccessFlags.Read);
                    builder.UseTexture(passData.lowNormalTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(lowEdgeTexture, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (EdgePassData data, RasterGraphContext context) =>
                    {
                        ExecuteEdgePass(
                            context.cmd,
                            data.material,
                            data.lowDepthTexture,
                            data.lowNormalTexture,
                            data.lowResolution,
                            data.normalEdgeStrength,
                            data.depthEdgeStrength,
                            data.tuning);
                    });
                }

                TextureDesc lowCompositeDesc = CreateLowResolutionDesc(renderGraph, resourcesData.activeColorTexture, lowWidth, lowHeight, "_OutlinedPixelateLowComposite");
                TextureHandle lowCompositeTexture = renderGraph.CreateTexture(lowCompositeDesc);

                using (var builder = renderGraph.AddRasterRenderPass<CompositePassData>($"{passName} Composite", out CompositePassData passData, profilingSampler))
                {
                    passData.material = m_Material;
                    passData.lowColorTexture = lowColorTexture;
                    passData.lowDepthTexture = lowDepthTexture;
                    passData.lowEdgeTexture = lowEdgeTexture;
                    passData.lowMaskTexture = lowMaskTexture;
                    passData.lowOutlineExcludeMaskTexture = lowOutlineExcludeMaskTexture;
                    passData.useLayerMask = lowMaskTexture.IsValid();
                    passData.useOutlineExcludeMask = lowOutlineExcludeMaskTexture.IsValid();
                    passData.lowResolution = lowResolution;
                    passData.recolor = m_OutlineRecolor;

                    builder.UseTexture(passData.lowColorTexture, AccessFlags.Read);
                    builder.UseTexture(passData.lowDepthTexture, AccessFlags.Read);
                    builder.UseTexture(passData.lowEdgeTexture, AccessFlags.Read);

                    if (passData.lowMaskTexture.IsValid())
                        builder.UseTexture(passData.lowMaskTexture, AccessFlags.Read);

                    if (passData.lowOutlineExcludeMaskTexture.IsValid())
                        builder.UseTexture(passData.lowOutlineExcludeMaskTexture, AccessFlags.Read);

                    builder.SetRenderAttachment(lowCompositeTexture, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (CompositePassData data, RasterGraphContext context) =>
                    {
                        ExecuteCompositePass(
                            context.cmd,
                            data.material,
                            data.lowColorTexture,
                            data.lowDepthTexture,
                            data.lowEdgeTexture,
                            data.lowMaskTexture.IsValid() ? data.lowMaskTexture : null,
                            data.lowOutlineExcludeMaskTexture.IsValid() ? data.lowOutlineExcludeMaskTexture : null,
                            data.useLayerMask,
                            data.useOutlineExcludeMask,
                            data.lowResolution,
                            data.recolor);
                    });
                }

                TextureDesc destinationDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                destinationDesc.name = "_OutlinedPixelateColor";
                destinationDesc.clearBuffer = false;
                destinationDesc.msaaSamples = MSAASamples.None;

                TextureHandle destination = renderGraph.CreateTexture(destinationDesc);

                using (var builder = renderGraph.AddRasterRenderPass<UpscalePassData>($"{passName} Upscale", out UpscalePassData passData, profilingSampler))
                {
                    passData.material = m_Material;
                    passData.sourceTexture = resourcesData.activeColorTexture;
                    passData.compositeTexture = lowCompositeTexture;
                    passData.lowColorTexture = lowColorTexture;
                    passData.lowDepthTexture = lowDepthTexture;
                    passData.lowEdgeTexture = lowEdgeTexture;
                    passData.lowMaskTexture = lowMaskTexture;
                    passData.lowOutlineMaskTexture = lowOutlineMaskTexture;
                    passData.useLayerMask = lowMaskTexture.IsValid();
                    passData.useOutlineMask = lowOutlineMaskTexture.IsValid();
                    passData.subPixelOffset = subPixelOffset;
                    passData.lowResolution = lowResolution;
                    passData.recolor = m_OutlineRecolor;

                    builder.UseTexture(passData.sourceTexture, AccessFlags.Read);
                    builder.UseTexture(passData.compositeTexture, AccessFlags.Read);
                    builder.UseTexture(passData.lowColorTexture, AccessFlags.Read);
                    builder.UseTexture(passData.lowDepthTexture, AccessFlags.Read);
                    builder.UseTexture(passData.lowEdgeTexture, AccessFlags.Read);

                    if (passData.lowMaskTexture.IsValid())
                        builder.UseTexture(passData.lowMaskTexture, AccessFlags.Read);

                    if (passData.lowOutlineMaskTexture.IsValid())
                        builder.UseTexture(passData.lowOutlineMaskTexture, AccessFlags.Read);

                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (UpscalePassData data, RasterGraphContext context) =>
                    {
                        ExecuteUpscalePass(
                            context.cmd,
                            data.material,
                            data.sourceTexture,
                            data.compositeTexture,
                            data.lowColorTexture,
                            data.lowDepthTexture,
                            data.lowEdgeTexture,
                            data.lowMaskTexture.IsValid() ? data.lowMaskTexture : null,
                            data.lowOutlineMaskTexture.IsValid() ? data.lowOutlineMaskTexture : null,
                            data.useLayerMask,
                            data.useOutlineMask,
                            data.subPixelOffset,
                            data.lowResolution,
                            data.recolor);
                    });
                }

                resourcesData.cameraColor = destination;
            }

            /// <summary>
            /// Shape of the outline response, separate from how strongly it is applied. Grouped so
            /// the edge pass keeps one parameter for tuning rather than a growing argument list.
            /// </summary>
            private readonly struct EdgeTuning
            {
                public readonly float DepthEdgeThreshold;
                public readonly float DepthEdgeSoftness;
                public readonly float NormalEdgeThreshold;
                public readonly float NormalEdgeDepthTolerance;
                public readonly Vector4 NormalEdgeBias;

                private EdgeTuning(
                    float depthEdgeThreshold,
                    float depthEdgeSoftness,
                    float normalEdgeThreshold,
                    float normalEdgeDepthTolerance,
                    Vector4 normalEdgeBias)
                {
                    DepthEdgeThreshold = depthEdgeThreshold;
                    DepthEdgeSoftness = depthEdgeSoftness;
                    NormalEdgeThreshold = normalEdgeThreshold;
                    NormalEdgeDepthTolerance = normalEdgeDepthTolerance;
                    NormalEdgeBias = normalEdgeBias;
                }

                public static EdgeTuning Default => new EdgeTuning(0.01f, 0.01f, 0.1f, 0.0025f, Vector4.one);

                public static EdgeTuning FromVolume(OutlinedPixelateVolume volume)
                {
                    Vector3 bias = volume.normalEdgeBias.value;

                    return new EdgeTuning(
                        Mathf.Max(0.0001f, volume.depthEdgeThreshold.value),
                        Mathf.Max(0.0001f, volume.depthEdgeSoftness.value),
                        Mathf.Max(0.0001f, volume.normalEdgeThreshold.value),
                        Mathf.Max(0f, volume.normalEdgeDepthTolerance.value),
                        new Vector4(bias.x, bias.y, bias.z, 0f));
                }
            }

            /// <summary>
            /// Whether a silhouette darkens or lifts. Read by the composite and upscale passes
            /// rather than the edge pass, because the decision needs the graded colour and the
            /// edge pass only sees depth and normals.
            /// </summary>
            private readonly struct OutlineRecolor
            {
                public readonly bool Adaptive;
                public readonly float Threshold;
                public readonly float Softness;
                public readonly float Lift;
                public readonly float Smoothing;

                private OutlineRecolor(
                    bool adaptive, float threshold, float softness, float lift, float smoothing)
                {
                    Adaptive = adaptive;
                    Threshold = threshold;
                    Softness = softness;
                    Lift = lift;
                    Smoothing = smoothing;
                }

                public static OutlineRecolor Default => new OutlineRecolor(true, 0.25f, 0.08f, 0.6f, 4f);

                public static OutlineRecolor FromVolume(OutlinedPixelateVolume volume)
                {
                    return new OutlineRecolor(
                        volume.outlineAdaptive.value,
                        Mathf.Clamp01(volume.outlineAdaptiveThreshold.value),
                        Mathf.Max(0.0001f, volume.outlineAdaptiveSoftness.value),
                        Mathf.Max(0f, volume.outlineAdaptiveLift.value),
                        Mathf.Max(0f, volume.outlineAdaptiveSmoothing.value));
                }

                public void Apply(MaterialPropertyBlock properties)
                {
                    properties.SetFloat(OutlineAdaptiveId, Adaptive ? 1f : 0f);
                    properties.SetFloat(OutlineAdaptiveThresholdId, Threshold);
                    properties.SetFloat(OutlineAdaptiveSoftnessId, Softness);
                    properties.SetFloat(OutlineAdaptiveLiftId, Lift);
                    properties.SetFloat(OutlineAdaptiveSmoothingId, Smoothing);
                }
            }

            private sealed class CopyPassData
            {
                public Material material;
                public TextureHandle sourceTexture;
                public int passIndex;
            }

            private sealed class EdgePassData
            {
                public Material material;
                public TextureHandle lowDepthTexture;
                public TextureHandle lowNormalTexture;
                public Vector4 lowResolution;
                public float normalEdgeStrength;
                public float depthEdgeStrength;
                public EdgeTuning tuning;
            }

            private sealed class CompositePassData
            {
                public Material material;
                public TextureHandle lowColorTexture;
                public TextureHandle lowDepthTexture;
                public TextureHandle lowEdgeTexture;
                public TextureHandle lowMaskTexture;
                public TextureHandle lowOutlineExcludeMaskTexture;
                public bool useLayerMask;
                public bool useOutlineExcludeMask;
                public Vector4 lowResolution;
                public OutlineRecolor recolor;
            }

            private sealed class UpscalePassData
            {
                public Material material;
                public TextureHandle sourceTexture;
                public TextureHandle compositeTexture;
                public TextureHandle lowColorTexture;
                public TextureHandle lowDepthTexture;
                public TextureHandle lowEdgeTexture;
                public TextureHandle lowMaskTexture;
                public TextureHandle lowOutlineMaskTexture;
                public bool useLayerMask;
                public bool useOutlineMask;
                public Vector4 subPixelOffset;
                public Vector4 lowResolution;
                public OutlineRecolor recolor;
            }

            private sealed class LayerMaskPassData
            {
                public RendererListHandle rendererListHandle;
            }
        }
    }
}
