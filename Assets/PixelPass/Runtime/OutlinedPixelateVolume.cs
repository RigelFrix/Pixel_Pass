using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PixelPass
{
    [VolumeComponentMenu("Post-processing Custom/Outlined Pixelate")]
    [VolumeRequiresRendererFeatures(typeof(OutlinedPixelateRendererFeature))]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    [DisplayInfo(name = "Outlined Pixelate")]
    public sealed class OutlinedPixelateVolume : VolumeComponent, IPostProcessComponent
    {
        [Tooltip("The size of each screen-space pixel block.")]
        public ClampedIntParameter pixelSize = new ClampedIntParameter(6, 1, 128);

        [Tooltip("How strongly normal discontinuities brighten edge pixels.")]
        public ClampedFloatParameter normalEdgeStrength = new ClampedFloatParameter(0.3f, 0f, 4f);

        [Tooltip("How strongly depth discontinuities darken edge pixels.")]
        public ClampedFloatParameter depthEdgeStrength = new ClampedFloatParameter(0.4f, 0f, 4f);

        [Header("Pixel Grid")]
        [Tooltip("Keeps the pixel grid tied to a stable reference resolution instead of the current Game view size.")]
        public BoolParameter fixedPixelGrid = new BoolParameter(true);

        [Tooltip("The vertical resolution used as the stable reference when Fixed Pixel Grid is enabled.")]
        public ClampedIntParameter referenceVerticalResolution = new ClampedIntParameter(1080, 16, 4320);

        [Header("Target Filtering")]
        [Tooltip("When enabled, the effect only applies to objects on the selected layers.")]
        public BoolParameter limitToLayers = new BoolParameter(false);

        [Tooltip("Objects on these layers receive the effect when layer filtering is enabled.")]
        public LayerMaskParameter affectedLayers = new LayerMaskParameter(~0);

        public bool IsActive()
        {
            return pixelSize.value > 1 || normalEdgeStrength.value > 0f || depthEdgeStrength.value > 0f;
        }
    }
}
