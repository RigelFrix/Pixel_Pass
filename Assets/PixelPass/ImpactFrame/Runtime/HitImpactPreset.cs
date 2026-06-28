using System.Collections.Generic;
using System;
using UnityEngine;

namespace PixelPass
{
    [Serializable]
    public sealed class HitImpactPresetStep
    {
        public string label;
        public HitImpactStep step;
    }

    [CreateAssetMenu(fileName = "HitImpactPreset", menuName = "Pixel Pass/Hit Impact/Preset")]
    public sealed class HitImpactPreset : ScriptableObject
    {
        [SerializeField]
        private HitImpactPresetStep[] steps = Array.Empty<HitImpactPresetStep>();

        public HitImpactScaling scaling = new HitImpactScaling();

        [Tooltip("Use the hit target's layer for the mask when the context provides one.")]
        public bool useTargetLayerFromContext = true;

        [Tooltip("Fallback mask layers when the context does not provide a target.")]
        public LayerMask fallbackTargetLayers = 1 << 7;

        public HitImpactPresetStep[] Steps => steps;

        public int StepCount => steps != null ? steps.Length : 0;

        public HitImpactResolvedPlayback BuildPlayback(HitImpactContext context)
        {
            if (steps == null || steps.Length == 0)
            {
                return new HitImpactResolvedPlayback(Array.Empty<HitImpactResolvedStep>(), context.camera, context.GetWorldFocus(), context.target);
            }

            float normalizedDamage = scaling.NormalizeDamage(context.damage);
            float intensityScale = scaling.EvaluateIntensityScale(normalizedDamage, context);
            float durationScale = scaling.EvaluateDurationScale(normalizedDamage, context);
            float thresholdOffset = scaling.EvaluateThresholdOffset(normalizedDamage, context);
            int targetLayers = ResolveTargetLayers(context);

            List<HitImpactResolvedStep> resolvedSteps = new List<HitImpactResolvedStep>(steps.Length);
            for (int i = 0; i < steps.Length; i++)
            {
                HitImpactStep step = steps[i]?.step;
                if (step == null)
                {
                    continue;
                }

                resolvedSteps.Add(new HitImpactResolvedStep(
                    step,
                    Mathf.Max(0.01f, step.duration * durationScale),
                    intensityScale,
                    Mathf.Clamp01(step.luminanceThreshold + thresholdOffset),
                    targetLayers));
            }

            return new HitImpactResolvedPlayback(
                resolvedSteps.ToArray(),
                context.camera,
                context.GetWorldFocus(),
                context.target);
        }

        private int ResolveTargetLayers(HitImpactContext context)
        {
            if (useTargetLayerFromContext && context.targetLayers.value != 0)
            {
                return context.targetLayers.value;
            }

            return fallbackTargetLayers.value;
        }
    }
}
