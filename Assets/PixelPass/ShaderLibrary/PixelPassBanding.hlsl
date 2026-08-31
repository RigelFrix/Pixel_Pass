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

// Dylearn toon light(): ceil(diffuse * cuts) * (1 / cuts). With cuts = 3 that yields
// 0, 1/3, 2/3, 1 — the chunky cloudy-daylight read once cloud shade caps diffuse first.
half PixelPassQuantizeLightDylearn(half lightValue, half cuts)
{
    half clampedValue = saturate(lightValue);
    half safeCuts = max(cuts, 1.0h);
    half cutWidth = 1.0h / safeCuts;
    half bandIndex = ceil(clampedValue * safeCuts);
    return clamp(bandIndex * cutWidth, 0.0h, 1.0h);
}

// Dylearn grass hybrid toon: hard ceil cuts with optional smooth band edges.
half PixelPassQuantizeLightDylearnHybrid(half diffuseAmount, half cuts, half gradientSize)
{
    half safeCuts = max(cuts, 1.0h);
    half cutWidth = 1.0h / safeCuts;
    half bandIndex = ceil(saturate(diffuseAmount) * safeCuts);
    half hardBand = clamp(bandIndex * cutWidth, 0.0h, 1.0h);

    if (gradientSize <= 0.0001h)
        return hardBand;

    half nearestK = floor(diffuseAmount / cutWidth + 0.5h);
    if (nearestK < 0.0h || nearestK > safeCuts)
        return hardBand;

    half threshold = nearestK * cutWidth;
    half halfWidth = 0.5h * cutWidth * gradientSize;
    half low = max(0.0h, threshold - halfWidth);
    half high = min(1.0h, threshold + halfWidth);
    half blend = high > low
        ? smoothstep(low, high, diffuseAmount)
        : step(threshold, diffuseAmount);
    half leftValue = threshold;
    half rightValue = min(threshold + cutWidth, 1.0h);
    return clamp(lerp(leftValue, rightValue, blend), 0.0h, 1.0h);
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
