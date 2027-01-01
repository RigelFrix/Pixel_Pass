using UnityEngine;

namespace EtherealStar.Vfx
{
    /// <summary>
    /// A reusable rendering treatment, independent of hit detection and gameplay timing.
    /// Stroke materials use U in swing order and V from the inner edge to the outer margin.
    /// </summary>
    [CreateAssetMenu(menuName = "Ethereal Star/VFX/Sword Slash Variant", fileName = "SlashVariant")]
    public sealed class SwordSlashVariant : ScriptableObject
    {
        [Tooltip("Leave empty for the Classic layers. Stroke shaders receive _Age, _Sweep, _Phase, _Seed, _Color and _HDRIntensity.")]
        public Material strokeMaterial;

        [Header("Stroke")]
        [Tooltip("Lifetime of the brush and its torn rim. Zero uses the requested swing duration.")]
        [Range(0f, 1f)] public float lifetimeOverrideSec;
        [Tooltip("Visual reach relative to the attack arc. Does not affect hit detection.")]
        [Range(0.5f, 2f)] public float radiusScale = 1f;
        [Tooltip("Fraction of swing lifetime when the cutting tip reaches the far end of the arc.")]
        [Range(0.25f, 0.85f)] public float sweepFraction = 0.62f;
        public Color tint = Color.white;
        [Range(0f, 1f)] public float attackTintWeight = 1f;

        [Header("Detached brush particles")]
        [Tooltip("Use a Slash Flecks material. Leave empty for a stroke without particles.")]
        public Material fleckMaterial;
        [Range(0, 24)] public int tipFlecks = 16;
        [Range(0, 40)] public int breakFlecks = 40;
        [Tooltip("Maximum time the scattered flecks stay visible after the stroke ends.")]
        [Range(0f, 0.5f)] public float fleckLingerSec = 0.16f;

        // Quadratic travel through the first three bright frames. The inverse
        // schedules particles at their own point on the accelerating/decelerating arc.
        public static float TipPosition(float phase)
        {
            float t = Mathf.Clamp01(phase);
            return t * (1.42f - 0.42f * t);
        }

        public static float TipArrival(float arcT) =>
            (1.42f - Mathf.Sqrt(1.42f * 1.42f - 1.68f * Mathf.Clamp01(arcT))) / 0.84f;
    }
}
