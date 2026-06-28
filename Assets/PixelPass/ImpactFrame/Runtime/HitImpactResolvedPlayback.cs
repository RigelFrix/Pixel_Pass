using UnityEngine;

namespace PixelPass
{
    public readonly struct HitImpactResolvedStep
    {
        public readonly HitImpactStep step;
        public readonly float duration;
        public readonly float intensityScale;
        public readonly float luminanceThreshold;
        public readonly int targetLayers;

        public HitImpactResolvedStep(
            HitImpactStep step,
            float duration,
            float intensityScale,
            float luminanceThreshold,
            int targetLayers)
        {
            this.step = step;
            this.duration = duration;
            this.intensityScale = intensityScale;
            this.luminanceThreshold = luminanceThreshold;
            this.targetLayers = targetLayers;
        }
    }

    public sealed class HitImpactResolvedPlayback
    {
        public HitImpactResolvedStep[] steps { get; }
        public Camera camera { get; }
        public Vector3? worldFocus { get; }
        public Transform maskTarget { get; }

        public HitImpactResolvedPlayback(HitImpactResolvedStep[] steps, Camera camera, Vector3? worldFocus, Transform maskTarget = null)
        {
            this.steps = steps;
            this.camera = camera;
            this.worldFocus = worldFocus;
            this.maskTarget = maskTarget;
        }

        public int StepCount => steps != null ? steps.Length : 0;

        public float TotalDuration
        {
            get
            {
                if (steps == null)
                {
                    return 0f;
                }

                float total = 0f;
                for (int i = 0; i < steps.Length; i++)
                {
                    total += steps[i].duration;
                }

                return total;
            }
        }
    }
}
