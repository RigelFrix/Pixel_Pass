#ifndef PIXELPASS_BANDING_INCLUDED
#define PIXELPASS_BANDING_INCLUDED

// Requires the including shader to have pulled in URP Core.hlsl first.

// Quantizes a 0..1 light value into hard bands. Softness widens the transition by roughly one
// screen-space derivative, which keeps band edges from crawling once the frame is pixelated.
half PixelPassQuantizeLight(half lightValue, half stepCount, half softness)
{
    half clampedValue = saturate(lightValue);
    half levels = max(stepCount - 1.0h, 1.0h);
    half scaledValue = clampedValue * levels;

    if (softness <= 0.0001h)
        return floor(scaledValue + 0.0001h) / levels;

    half bandFloor = floor(scaledValue);
    half bandFraction = frac(scaledValue);
    half bandWidth = max(fwidth(scaledValue) * softness * 2.0h, 0.0001h);
    half bandBlend = smoothstep(0.5h - bandWidth, 0.5h + bandWidth, bandFraction);

    return saturate((bandFloor + bandBlend) / levels);
}

// Stepped Blinn-Phong highlight shared by the cel and toon looks. They differ only in the
// exponent range they map smoothness onto, so that stays a parameter.
half PixelPassStepSpecular(
    half3 lightDirectionWS,
    half3 normalWS,
    half3 viewDirectionWS,
    half smoothness,
    half minExponent,
    half maxExponent,
    half threshold)
{
    half3 halfVector = SafeNormalize(lightDirectionWS + viewDirectionWS);
    half specular = pow(saturate(dot(normalWS, halfVector)), lerp(minExponent, maxExponent, smoothness));
    return step(threshold, specular);
}

#endif
