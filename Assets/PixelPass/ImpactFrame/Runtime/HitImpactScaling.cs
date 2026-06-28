using System;
using UnityEngine;

namespace PixelPass
{
    [Serializable]
    public sealed class HitImpactScaling
    {
        [Min(0f)]
        public float minDamage = 10f;

        [Min(0.01f)]
        public float maxDamage = 80f;

        [Tooltip("Multiplies step intensity envelope from normalized damage.")]
        public AnimationCurve intensityFromDamage = AnimationCurve.Linear(0f, 0.65f, 1f, 1f);

        [Tooltip("Multiplies each step duration from normalized damage.")]
        public AnimationCurve durationFromDamage = AnimationCurve.Linear(0f, 0.85f, 1f, 1.15f);

        [Tooltip("Adds to step luminance threshold from normalized damage.")]
        public AnimationCurve thresholdFromDamage = AnimationCurve.Linear(0f, 0.04f, 1f, -0.04f);

        [Range(0f, 2f)]
        public float critIntensityMultiplier = 1.35f;

        [Range(0f, 2f)]
        public float critDurationMultiplier = 1.15f;

        [Range(-0.2f, 0.2f)]
        public float critThresholdOffset = -0.03f;

        [Range(0f, 2f)]
        public float finisherIntensityMultiplier = 1.5f;

        public float NormalizeDamage(float damage)
        {
            if (maxDamage <= minDamage)
            {
                return 1f;
            }

            return Mathf.Clamp01((damage - minDamage) / (maxDamage - minDamage));
        }

        public float EvaluateIntensityScale(float normalizedDamage, HitImpactContext context)
        {
            float scale = intensityFromDamage != null && intensityFromDamage.length > 0
                ? intensityFromDamage.Evaluate(normalizedDamage)
                : 1f;

            if (context.isCrit)
            {
                scale *= critIntensityMultiplier;
            }

            if (context.isFinisher)
            {
                scale *= finisherIntensityMultiplier;
            }

            return Mathf.Max(0f, scale);
        }

        public float EvaluateDurationScale(float normalizedDamage, HitImpactContext context)
        {
            float scale = durationFromDamage != null && durationFromDamage.length > 0
                ? durationFromDamage.Evaluate(normalizedDamage)
                : 1f;

            if (context.isCrit)
            {
                scale *= critDurationMultiplier;
            }

            return Mathf.Max(0.01f, scale);
        }

        public float EvaluateThresholdOffset(float normalizedDamage, HitImpactContext context)
        {
            float offset = thresholdFromDamage != null && thresholdFromDamage.length > 0
                ? thresholdFromDamage.Evaluate(normalizedDamage)
                : 0f;

            if (context.isCrit)
            {
                offset += critThresholdOffset;
            }

            return offset;
        }
    }
}
