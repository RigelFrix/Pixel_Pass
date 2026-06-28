using UnityEngine;

namespace PixelPass
{
    public struct HitImpactRuntimeOverrides
    {
        public bool overrideLuminanceThreshold;
        public float luminanceThreshold;

        public bool overrideScreenFlip;
        public float screenFlip;

        public bool overrideIntensity;
        public float intensity;

        public bool HasAny =>
            overrideLuminanceThreshold ||
            overrideScreenFlip ||
            overrideIntensity;
    }

    public readonly struct HitImpactShaderParams
    {
        public readonly float intensity;
        public readonly float style;
        public readonly Color targetObjectColor;
        public readonly Color backgroundColor;
        public readonly float luminanceThreshold;
        public readonly float luminanceFeather;
        public readonly float screenFlip;
        public readonly float invertTargetMask;
        public readonly float useTargetMask;
        public readonly int targetLayers;
        public readonly Transform maskTarget;
        public readonly Vector2 focusCenter;
        public readonly float radialRadius;
        public readonly float radialFeather;
        public readonly float radialHardness;
        public readonly float contrast;
        public readonly float brightness;
        public readonly float saturation;
        public readonly float invert;
        public readonly Color tint;
        public readonly float tintStrength;
        public readonly Color overlayColor;
        public readonly float overlayStrength;
        public readonly Texture colorLut;
        public readonly float lutStrength;
        public readonly float lutOffset;
        public readonly float lutScrollSpeed;
        public readonly float radialDistortion;
        public readonly float zoomPunch;
        public readonly Texture noiseTexture;
        public readonly Vector2 noiseScale;
        public readonly Vector2 noiseSpeed;
        public readonly float noiseStrength;
        public readonly float lineCount;
        public readonly float lineStrength;
        public readonly float lineThickness;
        public readonly float grainStrength;
        public readonly Color flashColor;
        public readonly float flashStrength;

        public HitImpactShaderParams(
            float intensity,
            Vector2 focusCenter,
            HitImpactStep step,
            HitImpactResolvedStep resolved,
            Transform maskTarget = null,
            HitImpactRuntimeOverrides overrides = default)
        {
            float resolvedIntensity = intensity;
            if (overrides.overrideIntensity)
            {
                resolvedIntensity = overrides.intensity;
            }

            this.intensity = resolvedIntensity;
            style = (float)step.style;
            targetObjectColor = step.targetObjectColor;
            backgroundColor = step.backgroundColor;
            luminanceThreshold = overrides.overrideLuminanceThreshold
                ? overrides.luminanceThreshold
                : resolved.luminanceThreshold;
            luminanceFeather = step.luminanceFeather;
            screenFlip = overrides.overrideScreenFlip
                ? overrides.screenFlip
                : step.screenFlip;
            invertTargetMask = step.invertTargetMask ? 1f : 0f;
            useTargetMask = step.useTargetMask ? 1f : 0f;
            targetLayers = resolved.targetLayers != 0 ? resolved.targetLayers : step.targetLayers.value;
            this.maskTarget = maskTarget;
            this.focusCenter = focusCenter;
            radialRadius = step.radialRadius;
            radialFeather = step.radialFeather;
            radialHardness = step.radialHardness;
            contrast = step.contrast;
            brightness = step.brightness;
            saturation = step.saturation;
            invert = step.invert;
            tint = step.tint;
            tintStrength = step.tintStrength;
            overlayColor = step.overlayColor;
            overlayStrength = step.overlayStrength;
            colorLut = step.colorLut;
            lutStrength = step.lutStrength;
            lutOffset = step.lutOffset;
            lutScrollSpeed = step.lutScrollSpeed;
            radialDistortion = step.radialDistortion;
            zoomPunch = step.zoomPunch;
            noiseTexture = step.noiseTexture;
            noiseScale = step.noiseScale;
            noiseSpeed = step.noiseSpeed;
            noiseStrength = step.noiseStrength;
            lineCount = step.lineCount;
            lineStrength = step.lineStrength;
            lineThickness = step.lineThickness;
            grainStrength = step.grainStrength;
            flashColor = step.flashColor;
            flashStrength = step.flashStrength;
        }

        public bool IsVisible => intensity > 0.0001f;

        public bool NeedsTargetMask => useTargetMask > 0.5f && style < 0.5f;

        public bool UsesObjectMask => NeedsTargetMask && maskTarget != null;
    }
}
