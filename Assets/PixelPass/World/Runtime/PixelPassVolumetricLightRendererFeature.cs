using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PixelPass.World
{
    /// <summary>
    /// Holland-style god rays: march along the main sun through cloud + shadow fields, additive on the color buffer.
    /// Runs before post so OutlinedPixelate still pixelates the final image.
    /// </summary>
    public sealed class PixelPassVolumetricLightRendererFeature : ScriptableRendererFeature
    {
        private const string MaterialResourcePath = "PixelPass/VolumetricLight";

        [SerializeField]
        [HideInInspector]
        private Material m_Material;

        private VolumetricLightPass m_Pass;

        public void SetMaterial(Material material)
        {
            m_Material = material;
        }

        public override void Create()
        {
            if (m_Material == null || m_Material.shader == null)
            {
                m_Material = Resources.Load<Material>(MaterialResourcePath);
#if UNITY_EDITOR
                if (m_Material == null)
                    m_Material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                        "Assets/PixelPass/Resources/PixelPass/VolumetricLight.mat");
#endif
            }

            m_Pass = m_Material != null && m_Material.shader != null
                ? new VolumetricLightPass(name, m_Material)
                : null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (m_Pass == null || m_Material == null)
                return;

            if (renderingData.cameraData.cameraType == CameraType.Preview ||
                renderingData.cameraData.cameraType == CameraType.Reflection)
            {
                return;
            }

            m_Pass.renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
            m_Pass.ConfigureInput(ScriptableRenderPassInput.Depth);
            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            m_Pass = null;
        }

        private sealed class VolumetricLightPass : ScriptableRenderPass
        {
            private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
            private static readonly int SourceTextureId = Shader.PropertyToID("_BlitTexture");
            private static readonly MaterialPropertyBlock SharedPropertyBlock = new MaterialPropertyBlock();

            private readonly Material m_Material;

            private sealed class PassData
            {
                public Material Material;
                public TextureHandle Source;
            }

            public VolumetricLightPass(string passName, Material material)
            {
                profilingSampler = new ProfilingSampler(passName);
                m_Material = material;
                requiresIntermediateTexture = true;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                UniversalResourceData resources = frameData.Get<UniversalResourceData>();
                if (!resources.activeColorTexture.IsValid() || m_Material == null)
                    return;

                TextureHandle source = resources.activeColorTexture;
                TextureDesc destinationDesc = renderGraph.GetTextureDesc(source);
                destinationDesc.name = "_PixelPassVolumetricColor";
                destinationDesc.clearBuffer = false;
                destinationDesc.msaaSamples = MSAASamples.None;
                TextureHandle destination = renderGraph.CreateTexture(destinationDesc);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>(
                           "PixelPass Volumetric Light",
                           out PassData passData,
                           profilingSampler))
                {
                    passData.Material = m_Material;
                    passData.Source = source;
                    builder.UseTexture(source, AccessFlags.Read);
                    builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                    {
                        SharedPropertyBlock.Clear();
                        SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                        SharedPropertyBlock.SetTexture(SourceTextureId, data.Source);
                        Blitter.BlitTexture(context.cmd, data.Source, new Vector4(1f, 1f, 0f, 0f), data.Material, 0);
                    });
                }

                resources.cameraColor = destination;
            }
        }
    }
}
