using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PixelPass
{
    /// <summary>
    /// Artistic controls for the pixelation pass. Everything here is volume blendable, so it
    /// can be driven per area or animated through a sequence.
    ///
    /// Resolution and art scale are deliberately not here: they belong to
    /// <see cref="PixelPerfectGrid"/> on the camera, which has to guarantee a whole number
    /// upscale. This component only scales that grid by whole steps so the guarantee survives.
    /// </summary>
    [VolumeComponentMenu("Post-processing Custom/Outlined Pixelate")]
    [VolumeRequiresRendererFeatures(typeof(OutlinedPixelateRendererFeature))]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    [DisplayInfo(name = "Outlined Pixelate")]
    public sealed class OutlinedPixelateVolume : VolumeComponent, IPostProcessComponent
    {
        [Header("Pixelation")]
        [Tooltip("Turn off to render outlines at full resolution with no pixelation, for a clean cel look. " +
                 "Framing is unaffected either way.")]
        public BoolParameter pixelation = new BoolParameter(true);

        [Tooltip("Extra chunkiness on top of the camera's Pixel Perfect Grid. 1 uses the grid as configured, " +
                 "2 makes every pixel twice as wide, and so on. Whole steps only, so pixels stay square and " +
                 "evenly sized at any display resolution.")]
        public ClampedIntParameter pixelSizeMultiplier = new ClampedIntParameter(1, 1, 8);

        [Header("Outlines")]
        [Tooltip("How strongly normal discontinuities brighten edge pixels. Picks out creases and facing changes.")]
        public ClampedFloatParameter normalEdgeStrength = new ClampedFloatParameter(0.3f, 0f, 4f);

        [Tooltip("How strongly depth discontinuities darken edge pixels. Picks out silhouettes and depth steps.")]
        public ClampedFloatParameter depthEdgeStrength = new ClampedFloatParameter(0.4f, 0f, 4f);

        [Header("Outline Recolor")]
        [Tooltip("Lets a silhouette lift toward white instead of darkening when it has nothing bright to " +
                 "darken against. Without this the outline is only a multiplier on the pixel's own colour, so " +
                 "it fades out on dark objects and disappears entirely in an unlit scene. Dark surfaces always " +
                 "lift; bright surfaces darken; mid-tones pick per edge from the backdrop behind the silhouette.")]
        public BoolParameter outlineAdaptive = new BoolParameter(true);

        [Tooltip("Brightness gate in the same scale the colour picker uses. Surfaces below this always lift; " +
                 "surfaces above always darken; mid-tones contrast with the backdrop sampled behind each edge.")]
        public ClampedFloatParameter outlineAdaptiveThreshold = new ClampedFloatParameter(0.25f, 0f, 1f);

        [Tooltip("How many grid pixels to walk into the object and outward into the backdrop when judging " +
                 "brightness. Cel shading puts hard bands across a surface, and reading a single pixel makes the " +
                 "outline flip polarity on every band boundary. The same span is used for both walks.")]
        public ClampedFloatParameter outlineAdaptiveSmoothing = new ClampedFloatParameter(4f, 0f, 16f);

        [Tooltip("Width of the crossover between always-lift and always-darken on the object's own surface. " +
                 "Mid-tones inside this band follow the backdrop instead.")]
        public ClampedFloatParameter outlineAdaptiveSoftness = new ClampedFloatParameter(0.08f, 0.001f, 0.5f);

        [Tooltip("How far a lifted outline travels toward white. 1 reaches pure white at full Depth Edge " +
                 "Strength, which is usually too hot; lower it for a grey rim that still reads.")]
        public ClampedFloatParameter outlineAdaptiveLift = new ClampedFloatParameter(0.6f, 0f, 3f);

        [Header("Outline Tuning")]
        [Tooltip("Depth step at which a silhouette starts to register. Raise it to stop gentle slopes from outlining, lower it to catch shallower steps.")]
        public ClampedFloatParameter depthEdgeThreshold = new ClampedFloatParameter(0.01f, 0.0001f, 0.2f);

        [Tooltip("How far past the threshold the silhouette response ramps up. Small values give an abrupt, more pixel-art edge.")]
        public ClampedFloatParameter depthEdgeSoftness = new ClampedFloatParameter(0.01f, 0.0001f, 0.2f);

        [Tooltip("How much accumulated normal difference counts as a crease. Raise it to keep only the strongest creases.")]
        public ClampedFloatParameter normalEdgeThreshold = new ClampedFloatParameter(0.1f, 0.001f, 2f);

        [Tooltip("Lets a slightly nearer neighbour still read as a crease rather than a silhouette. Raise it if creases drop out on surfaces angled away from the camera.")]
        public ClampedFloatParameter normalEdgeDepthTolerance = new ClampedFloatParameter(0.0025f, 0f, 0.2f);

        [Tooltip("Per axis weighting of the normal difference, in view space. Equal weights treat every facing change alike; biasing an axis emphasises creases that turn around it.")]
        public Vector3Parameter normalEdgeBias = new Vector3Parameter(Vector3.one);

        [Header("Target Filtering")]
        [Tooltip("Only objects on these layers receive pixelation and outlines. Everything applies the effect to the full frame; Nothing applies it to no objects.")]
        public LayerMaskParameter affectedLayers = new LayerMaskParameter(~0);

        [Tooltip("Objects on these layers keep their original color but receive the same outline treatment. This is useful for a highlighted target. " +
                 "This only has an effect when Affected Layers is not set to Everything.")]
        public LayerMaskParameter outlineOnlyLayers = new LayerMaskParameter(0);

        [Tooltip("Dense alpha-tested foliage (e.g. PixelPass Grass). Pixelated like affected layers, but depth/normal outlines are skipped " +
                 "so thousands of blade edges do not shimmer when the camera moves.")]
        public LayerMaskParameter outlineExcludedLayers = new LayerMaskParameter(0);

        public bool IsActive()
        {
            return pixelation.value || normalEdgeStrength.value > 0f || depthEdgeStrength.value > 0f;
        }

        /// <summary>
        /// Final upscale factor for a camera whose grid would natively use
        /// <paramref name="baseUpscaleFactor"/>. Disabling pixelation collapses the grid to the
        /// display's own resolution, which leaves outlines running at full resolution.
        /// </summary>
        public int ResolveUpscaleFactor(int baseUpscaleFactor)
        {
            if (!pixelation.value)
            {
                return 1;
            }

            return Mathf.Max(1, baseUpscaleFactor) * Mathf.Max(1, pixelSizeMultiplier.value);
        }
    }
}
