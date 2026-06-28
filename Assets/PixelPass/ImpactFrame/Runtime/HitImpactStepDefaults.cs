using UnityEngine;

namespace PixelPass
{
    public static class HitImpactStepDefaults
    {
        public static void ApplyBlackWhite(HitImpactStep step)
        {
            step.style = ImpactFrameStyle.AnimePosterize;
            step.duration = 0.1f;
            step.intensityCurve = new AnimationCurve(
                new Keyframe(0f, 1f),
                new Keyframe(0.15f, 1f),
                new Keyframe(1f, 0f));
            step.targetObjectColor = Color.white;
            step.backgroundColor = Color.black;
            step.luminanceThreshold = 0.452f;
            step.luminanceFeather = 0f;
            step.screenFlip = 0f;
            step.invertTargetMask = false;
            step.useTargetMask = true;
            step.targetLayers = LayerMask.GetMask("Player");
        }
    }
}
