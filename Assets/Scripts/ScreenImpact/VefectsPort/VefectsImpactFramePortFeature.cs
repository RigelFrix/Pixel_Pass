using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Vefects Port fullscreen hit flash.
/// Runs after post-processing. PixelPass is muted while Port is active so the
/// flash grades the unpixelated frame (same path as Screen Impact / F).
/// </summary>
public sealed class VefectsImpactFramePortFeature : ScriptableRendererFeature
{
    private const string MaterialResourcePath = "ScreenImpact/VefectsImpactFramePort";
    private const string NoiseResourcePath = "ScreenImpact/ImpactNoise";
    private const string VefectsNoisePath =
        "Assets/Vefects/Easy Impact Frames/VFX/Impact Frames/Textures/T_VFX_Blue_Noise_01_1024px.tga";
    private const string MaterialAssetPath =
        "Assets/Scripts/ScreenImpact/Resources/ScreenImpact/VefectsImpactFramePort.mat";
    private const string ShaderAssetPath =
        "Assets/Scripts/ScreenImpact/VefectsPort/Shaders/VefectsImpactFramePort.shader";

    [SerializeField]
    [HideInInspector]
    private Material m_Material;

    private Texture2D m_NoiseTexture;
    private PortPass m_Pass;

    public static int EnqueueCount { get; private set; }
    public static int RecordCount { get; private set; }
    public static int LastEnqueueFrame { get; private set; }
    public static int LastRecordFrame { get; private set; }
    public static float LastRecordedIntensity { get; private set; }
    public static bool LastHadNoise { get; private set; }
    public static bool LastHadLut { get; private set; }

    public static void ResetTelemetry()
    {
        EnqueueCount = 0;
        RecordCount = 0;
        LastEnqueueFrame = -1;
        LastRecordFrame = -1;
        LastRecordedIntensity = 0f;
        LastHadNoise = false;
        LastHadLut = false;
    }

    public static void NoteRecorded()
    {
        RecordCount++;
        LastRecordFrame = Time.frameCount;
    }

    public override void Create()
    {
        ResolveResources();
        m_Pass = m_Material != null && m_Material.shader != null
            ? new PortPass(name, m_Material, m_NoiseTexture)
            : null;
    }

    private void ResolveResources()
    {
        if (m_Material == null || m_Material.shader == null)
        {
            m_Material = Resources.Load<Material>(MaterialResourcePath);
#if UNITY_EDITOR
            if (m_Material == null)
                m_Material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(MaterialAssetPath);
            if (m_Material != null && m_Material.shader == null)
            {
                Shader shader = UnityEditor.AssetDatabase.LoadAssetAtPath<Shader>(ShaderAssetPath);
                if (shader != null)
                    m_Material.shader = shader;
            }
#endif
        }

        m_NoiseTexture = Resources.Load<Texture2D>(NoiseResourcePath);
#if UNITY_EDITOR
        if (m_NoiseTexture == null)
            m_NoiseTexture = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(VefectsNoisePath);
#endif
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (m_Material == null || m_Material.shader == null || m_Pass == null)
            return;

        if (renderingData.cameraData.cameraType == CameraType.Preview ||
            renderingData.cameraData.cameraType == CameraType.Reflection)
            return;

        if (!VefectsImpactFramePortState.IsActive)
            return;

        if (m_NoiseTexture == null)
            ResolveResources();

        EnqueueCount++;
        LastEnqueueFrame = Time.frameCount;
        LastRecordedIntensity = VefectsImpactFramePortState.Intensity;
        LastHadNoise = m_NoiseTexture != null;
        LastHadLut = false;

        m_Pass.SetNoise(m_NoiseTexture);
        m_Pass.ConfigureInput(ScriptableRenderPassInput.None);
        // Same slot as Screen Impact: PixelPass skips while we are active.
        m_Pass.renderPassEvent = (RenderPassEvent)((int)RenderPassEvent.AfterRenderingPostProcessing + 1);
        renderer.EnqueuePass(m_Pass);
    }

    protected override void Dispose(bool disposing)
    {
        m_Pass = null;
    }

    private sealed class PortPass : ScriptableRenderPass
    {
        private static readonly int SourceTextureId = Shader.PropertyToID("_SourceTexture");
        private static readonly int NoiseId = Shader.PropertyToID("_VefectsNoiseTexture");
        private static readonly int BlitScaleBiasId = Shader.PropertyToID("_BlitScaleBias");
        private static readonly int CenterId = Shader.PropertyToID("_VefectsCenter");
        private static readonly int Custom1Id = Shader.PropertyToID("_VefectsCustom1");
        private static readonly int Custom2Id = Shader.PropertyToID("_VefectsCustom2");
        private static readonly MaterialPropertyBlock SharedPropertyBlock = new MaterialPropertyBlock();

        private readonly Material m_Material;
        private Texture2D m_Noise;

        private sealed class PassData
        {
            public Material Material;
            public TextureHandle Source;
            public Texture2D Noise;
            public Vector4 Center;
            public Vector4 Custom1;
            public Vector4 Custom2;
        }

        public PortPass(string passName, Material material, Texture2D noise)
        {
            profilingSampler = new ProfilingSampler(passName);
            m_Material = material;
            m_Noise = noise;
            requiresIntermediateTexture = true;
        }

        public void SetNoise(Texture2D noise)
        {
            if (noise != null)
                m_Noise = noise;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            UniversalResourceData resourcesData = frameData.Get<UniversalResourceData>();
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            if (!resourcesData.activeColorTexture.IsValid() || m_Material == null || m_Material.shader == null)
                return;

            TextureHandle source = resourcesData.activeColorTexture;
            int width = Mathf.Max(1, cameraData.cameraTargetDescriptor.width);
            int height = Mathf.Max(1, cameraData.cameraTargetDescriptor.height);
            float aspect = height > 0 ? (float)width / height : 1f;

            TextureDesc destinationDesc = renderGraph.GetTextureDesc(source);
            destinationDesc.name = "_VefectsImpactFramePortColor";
            destinationDesc.clearBuffer = false;
            destinationDesc.msaaSamples = MSAASamples.None;
            TextureHandle destination = renderGraph.CreateTexture(destinationDesc);

            Vector2 c = VefectsImpactFramePortState.CenterUV;

            using (var builder = renderGraph.AddRasterRenderPass<PassData>(
                       "Vefects Impact Frame Port", out PassData passData, profilingSampler))
            {
                passData.Material = m_Material;
                passData.Source = source;
                passData.Noise = m_Noise;
                passData.Center = new Vector4(
                    c.x,
                    c.y,
                    aspect,
                    VefectsImpactFramePortState.EffectTime);
                passData.Custom1 = new Vector4(
                    VefectsImpactFramePortState.Intensity,
                    VefectsImpactFramePortState.Desaturate,
                    VefectsImpactFramePortState.Contrast,
                    VefectsImpactFramePortState.Invert);
                passData.Custom2 = new Vector4(
                    VefectsImpactFramePortState.Boost,
                    VefectsImpactFramePortState.Size,
                    0f,
                    1f);

                builder.UseTexture(passData.Source, AccessFlags.Read);
                builder.SetRenderAttachment(destination, 0, AccessFlags.Write);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    VefectsImpactFramePortFeature.NoteRecorded();

                    SharedPropertyBlock.Clear();
                    SharedPropertyBlock.SetVector(BlitScaleBiasId, new Vector4(1f, 1f, 0f, 0f));
                    SharedPropertyBlock.SetTexture(SourceTextureId, data.Source);
                    SharedPropertyBlock.SetVector(CenterId, data.Center);
                    SharedPropertyBlock.SetVector(Custom1Id, data.Custom1);
                    SharedPropertyBlock.SetVector(Custom2Id, data.Custom2);
                    if (data.Noise != null)
                        SharedPropertyBlock.SetTexture(NoiseId, data.Noise);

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
    }
}
