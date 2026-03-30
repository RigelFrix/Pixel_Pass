using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using System.Collections.Generic;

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
                Shader maskShader = Shader.Find("Universal Render Pipeline/Unlit");
                if (maskShader != null)
                {
                    m_LayerMaskMaterial = CoreUtils.CreateEngineMaterial(maskShader);
                    m_LayerMaskMaterial.name = "OutlinedPixelate_LayerMask";
                    m_LayerMaskMaterial.SetColor("_BaseColor", Color.white);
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
            m_Pass?.Dispose();
            m_Pass = null;
            CoreUtils.Destroy(m_LayerMaskMaterial);
            m_LayerMaskMaterial = null;
        }

        private sealed class OutlinedPixelatePass : ScriptableRenderPass
        {
            private static readonly int BlitTextureId = Shader.PropertyToID("_BlitTexture");
            private static readonly int LayerMaskTextureId = Shader.PropertyToID("_LayerMaskTexture");
            private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int PixelSizeId = Shader.PropertyToID("_PixelSize");
            private static readonly int NormalEdgeStrengthId = Shader.PropertyToID("_NormalEdgeStrength");
            private static readonly int DepthEdgeStrengthId = Shader.PropertyToID("_DepthEdgeStrength");
            private static readonly int RenderResolutionId = Shader.PropertyToID("_RenderResolution");
            private static readonly int UseLayerMaskId = Shader.PropertyToID("_UseLayerMask");
            private static readonly List<ShaderTagId> SharedShaderTagIds = new List<ShaderTagId>(4);

            private static readonly MaterialPropertyBlock SharedPropertyBlock = new MaterialPropertyBlock();

            private readonly Material m_Material;
            private readonly Material m_LayerMaskMaterial;

            private int m_PixelSize = 6;
            private float m_NormalEdgeStrength = 0.3f;
            private float m_DepthEdgeStrength = 0.4f;
            private bool m_FixedPixelGrid = true;
            private int m_ReferenceVerticalResolution = 1080;
            private bool m_LimitToLayers;
            private LayerMask m_AffectedLayers = ~0;

#if URP_COMPATIBILITY_MODE
            private RTHandle m_CopiedColor;
#endif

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
                m_LimitToLayers = volume.limitToLayers.value && volume.affectedLayers.value != 0;
                m_AffectedLayers = volume.affectedLayers.value;
            }

            private static Vector4 GetRenderResolution(int width, int height, int pixelSize, bool fixedPixelGrid, int referenceVerticalResolution)
            {
                int effectiveHeight = height;
                int effectiveWidth = width;

                if (fixedPixelGrid)
                {
                    effectiveHeight = Mathf.Max(1, referenceVerticalResolution);
                    float aspect = height > 0 ? width / (float)height : 1f;
                    effectiveWidth = Mathf.Max(1, Mathf.RoundToInt(effectiveHeight * aspect));
                }

                int renderWidth = Mathf.Max(1, Mathf.FloorToInt(effectiveWidth / (float)pixelSize));
                int renderHeight = Mathf.Max(1, Mathf.FloorToInt(effectiveHeight / (float)pixelSize));

                return new Vector4(
                    renderWidth,
                    renderHeight,
                    1f / renderWidth,
                    1f / renderHeight
                );
            }

            private static void ExecuteMainPass(
                RasterCommandBuffer cmd,
                RTHandle sourceTexture,
                RTHandle layerMaskTexture,
                Material material,
                int pixelSize,
                float normalEdgeStrength,
                float depthEdgeStrength,
                Vector4 renderResolution,
                bool useLayerMask)
            {
                SharedPropertyBlock.Clear();

                if (sourceTexture != null)
                    SharedPropertyBlock.SetTexture(BlitTextureId, sourceTexture);

                if (layerMaskTexture != null)
                    SharedPropertyBlock.SetTexture(LayerMaskTextureId, layerMaskTexture);

                SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                SharedPropertyBlock.SetFloat(PixelSizeId, pixelSize);
                SharedPropertyBlock.SetFloat(NormalEdgeStrengthId, normalEdgeStrength);
                SharedPropertyBlock.SetFloat(DepthEdgeStrengthId, depthEdgeStrength);
                SharedPropertyBlock.SetVector(RenderResolutionId, renderResolution);
                SharedPropertyBlock.SetFloat(UseLayerMaskId, useLayerMask ? 1f : 0f);

                cmd.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3, 1, SharedPropertyBlock);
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
                shaderTagIds.Add(new ShaderTagId("UniversalForwardOnly"));
                shaderTagIds.Add(new ShaderTagId("UniversalForward"));
                shaderTagIds.Add(new ShaderTagId("SRPDefaultUnlit"));
                shaderTagIds.Add(new ShaderTagId("LightweightForward"));
            }

#if URP_COMPATIBILITY_MODE
            [System.Obsolete("This rendering path works in Compatibility Mode only, which is deprecated. Use the render graph API instead.")]
            public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
            {
                ResetTarget();

                RenderTextureDescriptor descriptor = renderingData.cameraData.cameraTargetDescriptor;
                descriptor.msaaSamples = 1;
                descriptor.depthBufferBits = (int)DepthBits.None;

                RenderingUtils.ReAllocateHandleIfNeeded(ref m_CopiedColor, descriptor, name: "_OutlinedPixelateColorCopy");
            }

            [System.Obsolete("This rendering path works in Compatibility Mode only, which is deprecated. Use the render graph API instead.")]
            public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
            {
                CommandBuffer cmd = CommandBufferPool.Get();

                using (new ProfilingScope(cmd, profilingSampler))
                {
                    RasterCommandBuffer rasterCmd = CommandBufferHelpers.GetRasterCommandBuffer(cmd);

                    CoreUtils.SetRenderTarget(cmd, m_CopiedColor);
                    Blitter.BlitTexture(rasterCmd, renderingData.cameraData.renderer.cameraColorTargetHandle, new Vector4(1f, 1f, 0f, 0f), 0f, false);

                    CoreUtils.SetRenderTarget(cmd, renderingData.cameraData.renderer.cameraColorTargetHandle);

                    Vector4 renderResolution = GetRenderResolution(
                        renderingData.cameraData.cameraTargetDescriptor.width,
                        renderingData.cameraData.cameraTargetDescriptor.height,
                        m_PixelSize,
                        m_FixedPixelGrid,
                        m_ReferenceVerticalResolution);

                    ExecuteMainPass(
                        rasterCmd,
                        m_CopiedColor,
                        null,
                        m_Material,
                        m_PixelSize,
                        m_NormalEdgeStrength,
                        m_DepthEdgeStrength,
                        renderResolution,
                        false);
                }

                context.ExecuteCommandBuffer(cmd);
                cmd.Clear();
                CommandBufferPool.Release(cmd);
            }
#endif

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resourcesData = frameData.Get<UniversalResourceData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                TextureHandle layerMaskTexture = TextureHandle.nullHandle;

                if (m_LimitToLayers)
                {
                    using (var builder = renderGraph.AddRasterRenderPass<LayerMaskPassData>($"{passName} Layer Mask", out LayerMaskPassData maskPassData, profilingSampler))
                    {
                        TextureDesc maskDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                        maskDesc.name = "_OutlinedPixelateLayerMask";
                        maskDesc.clearBuffer = true;
                        maskDesc.clearColor = Color.black;
                        maskDesc.msaaSamples = MSAASamples.None;
                        maskDesc.format = GraphicsFormat.R8_UNorm;

                        layerMaskTexture = renderGraph.CreateTexture(maskDesc);
                        maskPassData.rendererListHandle = CreateLayerMaskRendererList(frameData, renderGraph, m_AffectedLayers, m_LayerMaskMaterial);

                        if (!maskPassData.rendererListHandle.IsValid())
                            return;

                        builder.UseRendererList(maskPassData.rendererListHandle);
                        builder.SetRenderAttachment(layerMaskTexture, 0, AccessFlags.Write);

                        if (resourcesData.activeDepthTexture.IsValid())
                            builder.SetRenderAttachmentDepth(resourcesData.activeDepthTexture, AccessFlags.Write);

                        builder.SetRenderFunc(static (LayerMaskPassData data, RasterGraphContext context) =>
                        {
                            context.cmd.ClearRenderTarget(RTClearFlags.Color, Color.black, 1f, 0);
                            context.cmd.DrawRendererList(data.rendererListHandle);
                        });
                    }
                }

                using (var builder = renderGraph.AddRasterRenderPass<PassData>(passName, out PassData passData, profilingSampler))
                {
                    passData.material = m_Material;
                    passData.pixelSize = m_PixelSize;
                    passData.normalEdgeStrength = m_NormalEdgeStrength;
                    passData.depthEdgeStrength = m_DepthEdgeStrength;
                    passData.renderResolution = GetRenderResolution(
                        cameraData.cameraTargetDescriptor.width,
                        cameraData.cameraTargetDescriptor.height,
                        m_PixelSize,
                        m_FixedPixelGrid,
                        m_ReferenceVerticalResolution);
                    passData.inputTexture = resourcesData.activeColorTexture;
                    passData.layerMaskTexture = layerMaskTexture;
                    passData.useLayerMask = layerMaskTexture.IsValid();

                    if (passData.inputTexture.IsValid())
                        builder.UseTexture(passData.inputTexture, AccessFlags.Read);

                    if (passData.layerMaskTexture.IsValid())
                        builder.UseTexture(passData.layerMaskTexture, AccessFlags.Read);

                    if (resourcesData.cameraDepthTexture.IsValid())
                        builder.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);

                    if (resourcesData.cameraNormalsTexture.IsValid())
                        builder.UseTexture(resourcesData.cameraNormalsTexture, AccessFlags.Read);

                    TextureDesc destinationDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                    destinationDesc.name = "_OutlinedPixelateColor";
                    destinationDesc.clearBuffer = false;
                    destinationDesc.msaaSamples = MSAASamples.None;

                    TextureHandle destination = renderGraph.CreateTexture(destinationDesc);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                    {
                        ExecuteMainPass(
                            context.cmd,
                            data.inputTexture.IsValid() ? data.inputTexture : null,
                            data.layerMaskTexture.IsValid() ? data.layerMaskTexture : null,
                            data.material,
                            data.pixelSize,
                            data.normalEdgeStrength,
                            data.depthEdgeStrength,
                            data.renderResolution,
                            data.useLayerMask);
                    });

                    resourcesData.cameraColor = destination;
                }
            }

            public void Dispose()
            {
#if URP_COMPATIBILITY_MODE
                m_CopiedColor?.Release();
#endif
            }

            private sealed class PassData
            {
                public Material material;
                public TextureHandle inputTexture;
                public TextureHandle layerMaskTexture;
                public int pixelSize;
                public float normalEdgeStrength;
                public float depthEdgeStrength;
                public Vector4 renderResolution;
                public bool useLayerMask;
            }

            private sealed class LayerMaskPassData
            {
                public RendererListHandle rendererListHandle;
            }
        }
    }
}
