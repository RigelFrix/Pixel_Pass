using UnityEngine;

namespace PixelPass
{
    [CreateAssetMenu(fileName = "HitImpactLibrary", menuName = "Pixel Pass/Hit Impact/Library")]
    public sealed class HitImpactLibrary : ScriptableObject
    {
        public HitImpactPreset defaultPreset;
        public HitImpactPreset lightHit;
        public HitImpactPreset mediumHit;
        public HitImpactPreset heavyHit;
        public HitImpactPreset critHit;
        public HitImpactPreset finisherHit;

        [Min(0f)]
        public float mediumDamageThreshold = 25f;

        [Min(0f)]
        public float heavyDamageThreshold = 55f;

        public HitImpactPreset Resolve(HitImpactContext context)
        {
            if (context.isFinisher && finisherHit != null)
            {
                return finisherHit;
            }

            if (context.isCrit && critHit != null)
            {
                return critHit;
            }

            if (context.damage >= heavyDamageThreshold && heavyHit != null)
            {
                return heavyHit;
            }

            if (context.damage >= mediumDamageThreshold && mediumHit != null)
            {
                return mediumHit;
            }

            if (lightHit != null)
            {
                return lightHit;
            }

            return defaultPreset;
        }
    }
}
