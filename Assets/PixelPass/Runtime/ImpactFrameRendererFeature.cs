using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PixelPass
{
    public sealed class ImpactFrameRendererFeature : ScriptableRendererFeature
    {
        private const string MaterialResourcePath = "PixelPass/ImpactFrame";

        [SerializeField]
        [HideInInspector]
        private Material m_Material;

        private Material m_MaskMaterial;
        private ImpactFrameRenderPass m_Pass;

        public void SetMaterial(Material material)
        {
            m_Material = material;
        }

        public override void Create()
        {
            if (m_Material == null)
            {
                m_Material = Resources.Load<Material>(MaterialResourcePath);
            }

#if UNITY_EDITOR
            if (m_Material == null)
            {
                m_Material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                    "Assets/PixelPass/ImpactFrame/Resources/PixelPass/ImpactFrame.mat");
            }
#endif

            EnsureMaskMaterial();
            m_Pass = m_Material != null ? new ImpactFrameRenderPass(m_Material, m_MaskMaterial) : null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (m_Pass == null || m_Material == null || !HitImpactService.IsActive)
            {
                return;
            }

            if (renderingData.cameraData.cameraType == CameraType.Preview ||
                renderingData.cameraData.cameraType == CameraType.Reflection)
            {
                return;
            }

            HitImpactShaderParams shaderParams = HitImpactService.CurrentParams;
            if (shaderParams.NeedsTargetMask)
            {
                m_Pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            m_Pass.renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing;
            m_Pass.Setup(shaderParams);
            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            m_Pass = null;
            CoreUtils.Destroy(m_MaskMaterial);
            m_MaskMaterial = null;
        }

        private void EnsureMaskMaterial()
        {
            if (m_MaskMaterial != null)
            {
                return;
            }

            Shader maskShader = Shader.Find("Hidden/PixelPass/OutlinedPixelateMask");
#if UNITY_EDITOR
            if (maskShader == null)
            {
                maskShader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(
                    "Assets/PixelPass/Shaders/OutlinedPixelateMask.shader");
            }
#endif

            if (maskShader != null)
            {
                m_MaskMaterial = CoreUtils.CreateEngineMaterial(maskShader);
                m_MaskMaterial.name = "ImpactFrame_TargetMask";
            }
        }

        private sealed class ImpactFrameRenderPass : ScriptableRenderPass
        {
            private static readonly int SourceTextureId = Shader.PropertyToID("_SourceTexture");
            private static readonly int TargetMaskId = Shader.PropertyToID("_TargetMask");
            private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
            private static readonly int StyleId = Shader.PropertyToID("_Style");
            private static readonly int TargetObjectColorId = Shader.PropertyToID("_TargetObjectColor");
            private static readonly int BackgroundColorId = Shader.PropertyToID("_BackgroundColor");
            private static readonly int LuminanceThresholdId = Shader.PropertyToID("_LuminanceThreshold");
            private static readonly int LuminanceFeatherId = Shader.PropertyToID("_LuminanceFeather");
            private static readonly int ScreenFlipId = Shader.PropertyToID("_ScreenFlip");
            private static readonly int InvertTargetMaskId = Shader.PropertyToID("_InvertTargetMask");
            private static readonly int UseTargetMaskId = Shader.PropertyToID("_UseTargetMask");
            private static readonly int FocusCenterId = Shader.PropertyToID("_FocusCenter");
            private static readonly int RadialRadiusId = Shader.PropertyToID("_RadialRadius");
            private static readonly int RadialFeatherId = Shader.PropertyToID("_RadialFeather");
            private static readonly int RadialHardnessId = Shader.PropertyToID("_RadialHardness");
            private static readonly int ContrastId = Shader.PropertyToID("_Contrast");
            private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");
            private static readonly int SaturationId = Shader.PropertyToID("_Saturation");
            private static readonly int InvertId = Shader.PropertyToID("_Invert");
            private static readonly int TintColorId = Shader.PropertyToID("_TintColor");
            private static readonly int TintStrengthId = Shader.PropertyToID("_TintStrength");
            private static readonly int OverlayColorId = Shader.PropertyToID("_OverlayColor");
            private static readonly int OverlayStrengthId = Shader.PropertyToID("_OverlayStrength");
            private static readonly int ColorLutId = Shader.PropertyToID("_ColorLut");
            private static readonly int LutStrengthId = Shader.PropertyToID("_LutStrength");
            private static readonly int LutOffsetId = Shader.PropertyToID("_LutOffset");
            private static readonly int LutScrollSpeedId = Shader.PropertyToID("_LutScrollSpeed");
            private static readonly int RadialDistortionId = Shader.PropertyToID("_RadialDistortion");
            private static readonly int ZoomPunchId = Shader.PropertyToID("_ZoomPunch");
            private static readonly int NoiseTextureId = Shader.PropertyToID("_NoiseTexture");
            private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
            private static readonly int NoiseSpeedId = Shader.PropertyToID("_NoiseSpeed");
            private static readonly int NoiseStrengthId = Shader.PropertyToID("_NoiseStrength");
            private static readonly int LineCountId = Shader.PropertyToID("_LineCount");
            private static readonly int LineStrengthId = Shader.PropertyToID("_LineStrength");
            private static readonly int LineThicknessId = Shader.PropertyToID("_LineThickness");
            private static readonly int GrainStrengthId = Shader.PropertyToID("_GrainStrength");
            private static readonly int FlashColorId = Shader.PropertyToID("_FlashColor");
            private static readonly int FlashStrengthId = Shader.PropertyToID("_FlashStrength");
            private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            private static readonly List<ShaderTagId> SharedShaderTagIds = new List<ShaderTagId>(4);
            private static readonly MaterialPropertyBlock SharedPropertyBlock = new MaterialPropertyBlock();
            private static readonly Texture2D DefaultNoise = Texture2D.whiteTexture;
            private static readonly Texture2D DefaultLut = Texture2D.whiteTexture;
            private static readonly Texture2D DefaultMask = Texture2D.blackTexture;

            private readonly Material m_Material;
            private readonly Material m_MaskMaterial;
            private readonly ProfilingSampler m_ProfilingSampler = new ProfilingSampler("PixelPass Impact Frame");
            private HitImpactShaderParams m_Params;

            public ImpactFrameRenderPass(Material material, Material maskMaterial)
            {
                m_Material = material;
                m_MaskMaterial = maskMaterial;
            }

            public void Setup(HitImpactShaderParams shaderParams)
            {
                m_Params = shaderParams;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (!m_Params.IsVisible)
                {
                    return;
                }

                UniversalResourceData resourcesData = frameData.Get<UniversalResourceData>();
                if (!resourcesData.activeColorTexture.IsValid())
                {
                    return;
                }

                TextureHandle source = resourcesData.activeColorTexture;
                TextureHandle targetMask = TextureHandle.nullHandle;

                if (m_Params.NeedsTargetMask && m_MaskMaterial != null)
                {
                    TextureHandle depthTexture = resourcesData.activeDepthTexture.IsValid()
                        ? resourcesData.activeDepthTexture
                        : resourcesData.cameraDepthTexture;

                    targetMask = CreateTargetMask(
                        renderGraph,
                        frameData,
                        resourcesData,
                        depthTexture,
                        m_Params);
                }

                TextureDesc destinationDesc = renderGraph.GetTextureDesc(source);
                destinationDesc.name = "_PixelPassImpactFrame";
                destinationDesc.clearBuffer = false;
                destinationDesc.msaaSamples = MSAASamples.None;

                TextureHandle destination = renderGraph.CreateTexture(destinationDesc);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("PixelPass Impact Frame", out PassData passData, m_ProfilingSampler))
                {
                    passData.material = m_Material;
                    passData.sourceTexture = source;
                    passData.targetMask = targetMask;
                    passData.shaderParams = m_Params;

                    builder.UseTexture(passData.sourceTexture, AccessFlags.Read);

                    if (passData.targetMask.IsValid())
                    {
                        builder.UseTexture(passData.targetMask, AccessFlags.Read);
                    }

                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                    {
                        ExecutePass(
                            context.cmd,
                            data.material,
                            data.sourceTexture,
                            data.targetMask.IsValid() ? data.targetMask : default,
                            data.shaderParams);
                    });
                }

                resourcesData.cameraColor = destination;
            }

            private TextureHandle CreateTargetMask(
                RenderGraph renderGraph,
                ContextContainer frameData,
                UniversalResourceData resourcesData,
                TextureHandle depthTexture,
                HitImpactShaderParams shaderParams)
            {
                using (var builder = renderGraph.AddRasterRenderPass<MaskPassData>("PixelPass Impact Frame Mask", out MaskPassData passData, m_ProfilingSampler))
                {
                    TextureDesc maskDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                    maskDesc.name = "_PixelPassImpactFrameMask";
                    maskDesc.clearBuffer = true;
                    maskDesc.clearColor = Color.black;
                    maskDesc.msaaSamples = MSAASamples.None;
                    maskDesc.format = GraphicsFormat.R8_UNorm;
                    maskDesc.filterMode = FilterMode.Point;
                    maskDesc.wrapMode = TextureWrapMode.Clamp;
                    maskDesc.depthBufferBits = DepthBits.None;

                    TextureHandle maskTexture = renderGraph.CreateTexture(maskDesc);
                    passData.maskTarget = shaderParams.maskTarget;
                    passData.maskMaterial = m_MaskMaterial;
                    passData.useObjectMask = shaderParams.UsesObjectMask;
                    passData.rendererListHandle = passData.useObjectMask
                        ? default
                        : CreateMaskRendererList(frameData, renderGraph, shaderParams.targetLayers, m_MaskMaterial);

                    if (!passData.useObjectMask)
                    {
                        builder.UseRendererList(passData.rendererListHandle);
                    }

                    builder.SetRenderAttachment(maskTexture, 0, AccessFlags.Write);

                    if (depthTexture.IsValid())
                    {
                        builder.SetRenderAttachmentDepth(depthTexture, AccessFlags.Read);
                    }

                    builder.SetRenderFunc(static (MaskPassData data, RasterGraphContext context) =>
                    {
                        context.cmd.ClearRenderTarget(RTClearFlags.Color, Color.black, 1f, 0);
                        if (data.useObjectMask)
                        {
                            HitImpactMaskUtility.DrawRendererMask(context.cmd, data.maskTarget, data.maskMaterial);
                        }
                        else
                        {
                            context.cmd.DrawRendererList(data.rendererListHandle);
                        }
                    });

                    return maskTexture;
                }
            }

            private static RendererListHandle CreateMaskRendererList(
                ContextContainer frameData,
                RenderGraph renderGraph,
                int layerMask,
                Material overrideMaterial)
            {
                UniversalRenderingData universalRenderingData = frameData.Get<UniversalRenderingData>();
                UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
                UniversalLightData lightData = frameData.Get<UniversalLightData>();

                FilteringSettings filterSettings = new FilteringSettings(RenderQueueRange.opaque, layerMask);
                SharedShaderTagIds.Clear();
                SharedShaderTagIds.Add(new ShaderTagId("UniversalGBuffer"));
                SharedShaderTagIds.Add(new ShaderTagId("UniversalForwardOnly"));
                SharedShaderTagIds.Add(new ShaderTagId("UniversalForward"));
                SharedShaderTagIds.Add(new ShaderTagId("SRPDefaultUnlit"));
                SharedShaderTagIds.Add(new ShaderTagId("LightweightForward"));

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

            private static void ExecutePass(
                RasterCommandBuffer cmd,
                Material material,
                TextureHandle sourceTexture,
                TextureHandle targetMask,
                HitImpactShaderParams shaderParams)
            {
                ApplyShaderParams(material, shaderParams);

                SharedPropertyBlock.Clear();
                SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));

                if (sourceTexture.IsValid())
                {
                    SharedPropertyBlock.SetTexture(SourceTextureId, sourceTexture);
                }

                if (targetMask.IsValid() && shaderParams.NeedsTargetMask)
                {
                    SharedPropertyBlock.SetTexture(TargetMaskId, targetMask);
                }
                else
                {
                    SharedPropertyBlock.SetTexture(TargetMaskId, DefaultMask);
                }

                cmd.DrawProcedural(Matrix4x4.identity, material, 0, MeshTopology.Triangles, 3, 1, SharedPropertyBlock);
            }

            private static void ApplyShaderParams(Material material, HitImpactShaderParams shaderParams)
            {
                material.SetFloat(IntensityId, shaderParams.intensity);
                material.SetFloat(StyleId, shaderParams.style);
                material.SetColor(TargetObjectColorId, shaderParams.targetObjectColor);
                material.SetColor(BackgroundColorId, shaderParams.backgroundColor);
                material.SetFloat(LuminanceThresholdId, shaderParams.luminanceThreshold);
                material.SetFloat(LuminanceFeatherId, shaderParams.luminanceFeather);
                material.SetFloat(ScreenFlipId, shaderParams.screenFlip);
                material.SetFloat(InvertTargetMaskId, shaderParams.invertTargetMask);
                material.SetFloat(UseTargetMaskId, shaderParams.useTargetMask);
                material.SetVector(FocusCenterId, shaderParams.focusCenter);
                material.SetFloat(RadialRadiusId, shaderParams.radialRadius);
                material.SetFloat(RadialFeatherId, shaderParams.radialFeather);
                material.SetFloat(RadialHardnessId, shaderParams.radialHardness);
                material.SetFloat(ContrastId, shaderParams.contrast);
                material.SetFloat(BrightnessId, shaderParams.brightness);
                material.SetFloat(SaturationId, shaderParams.saturation);
                material.SetFloat(InvertId, shaderParams.invert);
                material.SetColor(TintColorId, shaderParams.tint);
                material.SetFloat(TintStrengthId, shaderParams.tintStrength);
                material.SetColor(OverlayColorId, shaderParams.overlayColor);
                material.SetFloat(OverlayStrengthId, shaderParams.overlayStrength);
                material.SetTexture(ColorLutId, shaderParams.colorLut != null ? shaderParams.colorLut : DefaultLut);
                material.SetFloat(LutStrengthId, shaderParams.lutStrength);
                material.SetFloat(LutOffsetId, shaderParams.lutOffset);
                material.SetFloat(LutScrollSpeedId, shaderParams.lutScrollSpeed);
                material.SetFloat(RadialDistortionId, shaderParams.radialDistortion);
                material.SetFloat(ZoomPunchId, shaderParams.zoomPunch);
                material.SetTexture(NoiseTextureId, shaderParams.noiseTexture != null ? shaderParams.noiseTexture : DefaultNoise);
                material.SetVector(NoiseScaleId, new Vector4(shaderParams.noiseScale.x, shaderParams.noiseScale.y, 0f, 0f));
                material.SetVector(NoiseSpeedId, new Vector4(shaderParams.noiseSpeed.x, shaderParams.noiseSpeed.y, 0f, 0f));
                material.SetFloat(NoiseStrengthId, shaderParams.noiseStrength);
                material.SetFloat(LineCountId, shaderParams.lineCount);
                material.SetFloat(LineStrengthId, shaderParams.lineStrength);
                material.SetFloat(LineThicknessId, shaderParams.lineThickness);
                material.SetFloat(GrainStrengthId, shaderParams.grainStrength);
                material.SetColor(FlashColorId, shaderParams.flashColor);
                material.SetFloat(FlashStrengthId, shaderParams.flashStrength);
            }

            private sealed class PassData
            {
                public Material material;
                public TextureHandle sourceTexture;
                public TextureHandle targetMask;
                public HitImpactShaderParams shaderParams;
            }

            private sealed class MaskPassData
            {
                public Transform maskTarget;
                public Material maskMaterial;
                public bool useObjectMask;
                public RendererListHandle rendererListHandle;
            }
        }
    }
}
