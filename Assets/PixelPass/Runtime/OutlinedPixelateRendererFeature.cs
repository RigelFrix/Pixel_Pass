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

            OutlinedPixelateVolume volume = VolumeManager.instance.stack?.GetComponent<OutlinedPixelateVolume>();
            if (volume == null || !volume.IsActive())
                return;

            m_Pass.renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            m_Pass.ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
            m_Pass.Setup(volume);

            renderer.EnqueuePass(m_Pass);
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
            private static readonly int LowEdgeTextureId = Shader.PropertyToID("_LowEdgeTexture");
            private static readonly int CompositeTextureId = Shader.PropertyToID("_CompositeTexture");
            private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int LowResolutionId = Shader.PropertyToID("_LowResolution");
            private static readonly int NormalEdgeStrengthId = Shader.PropertyToID("_NormalEdgeStrength");
            private static readonly int DepthEdgeStrengthId = Shader.PropertyToID("_DepthEdgeStrength");
            private static readonly int UseLayerMaskId = Shader.PropertyToID("_UseLayerMask");
            private static readonly int UseOutlineMaskId = Shader.PropertyToID("_UseOutlineMask");
            private static readonly List<ShaderTagId> SharedShaderTagIds = new List<ShaderTagId>(4);
            private static readonly MaterialPropertyBlock SharedPropertyBlock = new MaterialPropertyBlock();

            private readonly Material m_Material;
            private readonly Material m_LayerMaskMaterial;

            private int m_PixelSize = 6;
            private float m_NormalEdgeStrength = 0.3f;
            private float m_DepthEdgeStrength = 0.4f;
            private bool m_FixedPixelGrid = true;
            private int m_ReferenceVerticalResolution = 1080;
            private bool m_UseLayerMask;
            private bool m_UseOutlineOnlyMask;
            private LayerMask m_AffectedLayers = ~0;
            private LayerMask m_OutlineOnlyLayers = 0;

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

            public void Setup(OutlinedPixelateVolume volume)
            {
                m_PixelSize = Mathf.Max(1, volume.pixelSize.value);
                m_NormalEdgeStrength = Mathf.Max(0f, volume.normalEdgeStrength.value);
                m_DepthEdgeStrength = Mathf.Max(0f, volume.depthEdgeStrength.value);
                m_FixedPixelGrid = volume.fixedPixelGrid.value;
                m_ReferenceVerticalResolution = Mathf.Max(16, volume.referenceVerticalResolution.value);
                m_AffectedLayers = volume.affectedLayers.value;
                m_OutlineOnlyLayers = volume.outlineOnlyLayers.value;
                m_UseLayerMask = ShouldUseLayerMask(m_AffectedLayers);
                m_UseOutlineOnlyMask = ShouldUseOutlineOnlyMask(m_OutlineOnlyLayers);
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

            private static Vector4 GetLowResolution(int width, int height, int pixelSize, bool fixedPixelGrid, int referenceVerticalResolution)
            {
                int effectiveHeight = height;
                int effectiveWidth = width;

                if (fixedPixelGrid)
                {
                    effectiveHeight = Mathf.Max(1, referenceVerticalResolution);
                    float aspect = height > 0 ? width / (float)height : 1f;
                    effectiveWidth = Mathf.Max(1, Mathf.RoundToInt(effectiveHeight * aspect));
                }

                int lowWidth = Mathf.Max(1, Mathf.FloorToInt(effectiveWidth / (float)pixelSize));
                int lowHeight = Mathf.Max(1, Mathf.FloorToInt(effectiveHeight / (float)pixelSize));

                return new Vector4(lowWidth, lowHeight, 1f / lowWidth, 1f / lowHeight);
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
                RTHandle lowEdgeTexture,
                RTHandle lowMaskTexture,
                bool useLayerMask)
            {
                SharedPropertyBlock.Clear();
                SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                SharedPropertyBlock.SetTexture(LowColorTextureId, lowColorTexture);
                SharedPropertyBlock.SetTexture(LowEdgeTextureId, lowEdgeTexture);

                if (lowMaskTexture != null)
                    SharedPropertyBlock.SetTexture(LowMaskTextureId, lowMaskTexture);

                SharedPropertyBlock.SetFloat(UseLayerMaskId, useLayerMask ? 1f : 0f);

                cmd.DrawProcedural(Matrix4x4.identity, material, (int)ShaderPassIndex.Composite, MeshTopology.Triangles, 3, 1, SharedPropertyBlock);
            }

            private static void ExecuteEdgePass(
                RasterCommandBuffer cmd,
                Material material,
                RTHandle lowDepthTexture,
                RTHandle lowNormalTexture,
                Vector4 lowResolution,
                float normalEdgeStrength,
                float depthEdgeStrength)
            {
                SharedPropertyBlock.Clear();
                SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                SharedPropertyBlock.SetTexture(LowDepthTextureId, lowDepthTexture);
                SharedPropertyBlock.SetTexture(LowNormalTextureId, lowNormalTexture);
                SharedPropertyBlock.SetVector(LowResolutionId, lowResolution);
                SharedPropertyBlock.SetFloat(NormalEdgeStrengthId, normalEdgeStrength);
                SharedPropertyBlock.SetFloat(DepthEdgeStrengthId, depthEdgeStrength);

                cmd.DrawProcedural(Matrix4x4.identity, material, (int)ShaderPassIndex.EdgeFactor, MeshTopology.Triangles, 3, 1, SharedPropertyBlock);
            }

            private static void ExecuteUpscalePass(
                RasterCommandBuffer cmd,
                Material material,
                RTHandle sourceTexture,
                RTHandle compositeTexture,
                RTHandle lowEdgeTexture,
                RTHandle lowMaskTexture,
                RTHandle lowOutlineMaskTexture,
                bool useLayerMask,
                bool useOutlineMask)
            {
                SharedPropertyBlock.Clear();
                SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                SharedPropertyBlock.SetTexture(SourceTextureId, sourceTexture);
                SharedPropertyBlock.SetTexture(CompositeTextureId, compositeTexture);
                SharedPropertyBlock.SetTexture(LowEdgeTextureId, lowEdgeTexture);

                if (lowMaskTexture != null)
                    SharedPropertyBlock.SetTexture(LowMaskTextureId, lowMaskTexture);

                if (lowOutlineMaskTexture != null)
                    SharedPropertyBlock.SetTexture(LowOutlineMaskTextureId, lowOutlineMaskTexture);

                SharedPropertyBlock.SetFloat(UseLayerMaskId, useLayerMask ? 1f : 0f);
                SharedPropertyBlock.SetFloat(UseOutlineMaskId, useOutlineMask ? 1f : 0f);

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

                Vector4 lowResolution = GetLowResolution(
                    cameraData.cameraTargetDescriptor.width,
                    cameraData.cameraTargetDescriptor.height,
                    m_PixelSize,
                    m_FixedPixelGrid,
                    m_ReferenceVerticalResolution);

                int lowWidth = Mathf.Max(1, Mathf.RoundToInt(lowResolution.x));
                int lowHeight = Mathf.Max(1, Mathf.RoundToInt(lowResolution.y));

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
                            data.depthEdgeStrength);
                    });
                }

                TextureDesc lowCompositeDesc = CreateLowResolutionDesc(renderGraph, resourcesData.activeColorTexture, lowWidth, lowHeight, "_OutlinedPixelateLowComposite");
                TextureHandle lowCompositeTexture = renderGraph.CreateTexture(lowCompositeDesc);

                using (var builder = renderGraph.AddRasterRenderPass<CompositePassData>($"{passName} Composite", out CompositePassData passData, profilingSampler))
                {
                    passData.material = m_Material;
                    passData.lowColorTexture = lowColorTexture;
                    passData.lowEdgeTexture = lowEdgeTexture;
                    passData.lowMaskTexture = lowMaskTexture;
                    passData.useLayerMask = lowMaskTexture.IsValid();

                    builder.UseTexture(passData.lowColorTexture, AccessFlags.Read);
                    builder.UseTexture(passData.lowEdgeTexture, AccessFlags.Read);

                    if (passData.lowMaskTexture.IsValid())
                        builder.UseTexture(passData.lowMaskTexture, AccessFlags.Read);

                    builder.SetRenderAttachment(lowCompositeTexture, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (CompositePassData data, RasterGraphContext context) =>
                    {
                        ExecuteCompositePass(
                            context.cmd,
                            data.material,
                            data.lowColorTexture,
                            data.lowEdgeTexture,
                            data.lowMaskTexture.IsValid() ? data.lowMaskTexture : null,
                            data.useLayerMask);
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
                    passData.lowEdgeTexture = lowEdgeTexture;
                    passData.lowMaskTexture = lowMaskTexture;
                    passData.lowOutlineMaskTexture = lowOutlineMaskTexture;
                    passData.useLayerMask = lowMaskTexture.IsValid();
                    passData.useOutlineMask = lowOutlineMaskTexture.IsValid();

                    builder.UseTexture(passData.sourceTexture, AccessFlags.Read);
                    builder.UseTexture(passData.compositeTexture, AccessFlags.Read);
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
                            data.lowEdgeTexture,
                            data.lowMaskTexture.IsValid() ? data.lowMaskTexture : null,
                            data.lowOutlineMaskTexture.IsValid() ? data.lowOutlineMaskTexture : null,
                            data.useLayerMask,
                            data.useOutlineMask);
                    });
                }

                resourcesData.cameraColor = destination;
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
            }

            private sealed class CompositePassData
            {
                public Material material;
                public TextureHandle lowColorTexture;
                public TextureHandle lowEdgeTexture;
                public TextureHandle lowMaskTexture;
                public bool useLayerMask;
            }

            private sealed class UpscalePassData
            {
                public Material material;
                public TextureHandle sourceTexture;
                public TextureHandle compositeTexture;
                public TextureHandle lowEdgeTexture;
                public TextureHandle lowMaskTexture;
                public TextureHandle lowOutlineMaskTexture;
                public bool useLayerMask;
                public bool useOutlineMask;
            }

            private sealed class LayerMaskPassData
            {
                public RendererListHandle rendererListHandle;
            }
        }
    }
}
