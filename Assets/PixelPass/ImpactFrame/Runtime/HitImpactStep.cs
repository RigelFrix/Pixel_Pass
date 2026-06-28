using UnityEngine;
using UnityEngine.Serialization;

namespace PixelPass
{
    [CreateAssetMenu(fileName = "HitImpactStep", menuName = "Pixel Pass/Hit Impact/Step")]
    public sealed class HitImpactStep : ScriptableObject
    {
        [Header("Timing")]
        [Min(0.01f)]
        public float duration = 0.1f;

        public AnimationCurve intensityCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);

        [Header("Impact Colors")]
        [InspectorName("Target Object")]
        [FormerlySerializedAs("whiteColor")]
        [Tooltip("Solid fill color for the masked hit target.")]
        public Color targetObjectColor = Color.white;

        [InspectorName("Background Color")]
        [FormerlySerializedAs("blackColor")]
        [Tooltip("Solid fill color for the rest of the screen.")]
        public Color backgroundColor = Color.black;

        [Tooltip("Used only for fullscreen crush when Use Target Mask is off.")]
        [Range(0f, 1f)]
        public float luminanceThreshold = 0.452f;

        [Tooltip("Used only for fullscreen crush when Use Target Mask is off.")]
        [Range(0f, 0.2f)]
        public float luminanceFeather = 0f;

        [Tooltip("Used only for fullscreen crush when Use Target Mask is off.")]
        [Range(0f, 1f)]
        public float screenFlip = 0f;

        [Tooltip("Legacy luminance option. Ignored when Use Target Mask is on.")]
        public bool invertTargetMask = false;

        [Header("Target Isolation")]
        [Tooltip("When on, Target Object color fills masked layers and Background Color fills the rest of the screen.")]
        public bool useTargetMask = true;
        [Tooltip("Fallback layer mask when no Target Object transform is provided at playback time.")]
        public LayerMask targetLayers = 1 << 7;

        [Header("Style")]
        public ImpactFrameStyle style = ImpactFrameStyle.AnimePosterize;

        [Header("Advanced Graded Style")]
        public ImpactFrameFocusMode focusMode = ImpactFrameFocusMode.ScreenCenter;
        public Vector2 customScreenPoint = new Vector2(0.5f, 0.5f);

        [Range(0.01f, 1f)]
        public float radialRadius = 0.28f;

        [Range(0.001f, 0.5f)]
        public float radialFeather = 0.06f;

        [Min(1f)]
        public float radialHardness = 4f;

        [Min(0f)]
        public float contrast = 2.5f;

        [Min(0f)]
        public float brightness = 1.15f;

        [Range(0f, 1f)]
        public float saturation = 0f;

        [Range(0f, 1f)]
        public float invert = 1f;

        public Color tint = Color.white;

        [Range(0f, 1f)]
        public float tintStrength = 0.35f;

        public Color overlayColor = new Color(0.05f, 0.05f, 0.05f, 1f);

        [Range(0f, 1f)]
        public float overlayStrength = 0.65f;

        public Texture2D colorLut;

        [Range(0f, 1f)]
        public float lutStrength = 0.85f;

        public float lutOffset;

        public float lutScrollSpeed;

        [Range(0f, 0.2f)]
        public float radialDistortion = 0.035f;

        [Range(-0.25f, 0.25f)]
        public float zoomPunch = 0.04f;

        public Texture2D noiseTexture;

        public Vector2 noiseScale = new Vector2(3f, 3f);

        public Vector2 noiseSpeed = new Vector2(0.15f, -0.15f);

        [Range(0f, 2f)]
        public float noiseStrength = 0.75f;

        [Range(0f, 64f)]
        public float lineCount = 28f;

        [Range(0f, 1f)]
        public float lineStrength = 0.45f;

        [Range(0.0005f, 0.02f)]
        public float lineThickness = 0.004f;

        [Range(0f, 1f)]
        public float grainStrength = 0.2f;

        public Color flashColor = Color.white;

        [Range(0f, 1f)]
        public float flashStrength = 0.35f;

        public Vector2 GetDefaultFocusScreenUv()
        {
            if (focusMode == ImpactFrameFocusMode.CustomScreenPoint)
            {
                return customScreenPoint;
            }

            return new Vector2(0.5f, 0.5f);
        }

        public float EvaluateIntensity(float normalizedTime)
        {
            if (intensityCurve == null || intensityCurve.length == 0)
            {
                return 1f - normalizedTime;
            }

            return Mathf.Clamp01(intensityCurve.Evaluate(Mathf.Clamp01(normalizedTime)));
        }

        private void OnValidate()
        {
            luminanceThreshold = Mathf.Clamp01(luminanceThreshold);
            luminanceFeather = Mathf.Clamp(luminanceFeather, 0f, 0.2f);
            radialRadius = Mathf.Clamp(radialRadius, 0.01f, 1f);
            radialFeather = Mathf.Clamp(radialFeather, 0.001f, 0.5f);
            duration = Mathf.Max(0.01f, duration);
        }
    }
}
