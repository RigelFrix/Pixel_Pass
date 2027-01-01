#ifndef STYLIZED_MANGA_MOTION_DEFORM_INCLUDED
#define STYLIZED_MANGA_MOTION_DEFORM_INCLUDED

// Reusable colorized manga-style character motion deformation & outline smearing.
// Applied in world space AFTER skinning (and after optional RigelFrix arm smear),
// strictly non-destructive to the character's rig, animations, and gameplay collision.
//
// Zero GPU cost when _MangaDeformParams.x <= 0.001.
//
// Expected per-material / MaterialPropertyBlock uniforms:
//   float4 _MangaDeformPivotWS;  // xyz = torso/COM world pivot, w = character height (m)
//   float4 _MangaDeformDirWS;    // xyz = normalized 3D motion/strike axis, w = whip-bend amount
//   float4 _MangaDeformParams;   // x = intensity (0..1), y = directionalStretch, z = lateralSquash, w = verticalSquash
//   float4 _MangaSmearParams;    // x = contourSpikeAmp (m), y = outlineThickBoost, z = accentColorBlend, w = animPhase
//   half4  _MangaAccentColor;    // rgb = colorized manga rim/ink tint, a = manga hatch strength

float StylizedMangaHash21(float2 p)
{
    p = frac(p * float2(127.1, 311.7));
    p += dot(p, p + 19.19);
    return frac(p.x * p.y);
}

float StylizedMangaNoise2D(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float a = StylizedMangaHash21(i);
    float b = StylizedMangaHash21(i + float2(1.0, 0.0));
    float c = StylizedMangaHash21(i + float2(0.0, 1.0));
    float d = StylizedMangaHash21(i + float2(1.0, 1.0));
    float2 u = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

/// Computes an orthonormal frame around the motion axis (dirWS, latAxis, upAxis).
void StylizedMangaBuildMotionFrame(float3 rawDir, out float3 dirWS, out float3 latAxis, out float3 upAxis)
{
    float lenSq = dot(rawDir, rawDir);
    dirWS = lenSq > 1e-5 ? (rawDir * rsqrt(lenSq)) : float3(0.0, 0.0, 1.0);
    float3 refUp = abs(dirWS.y) > 0.90 ? float3(1.0, 0.0, 0.0) : float3(0.0, 1.0, 0.0);
    latAxis = normalize(cross(refUp, dirWS));
    upAxis = normalize(cross(dirWS, latAxis));
}

/// Evaluates stepped sakuga-style irregular jagged spike height (0..1) on the trailing contour.
float StylizedMangaSpikeField(float3 relPos, float3 latAxis, float3 upAxis, float animPhase)
{
    // Quantize phase at ~20 fps so contour spikes crackle like hand-drawn manga sakuga frames
    float stepped = floor(animPhase * 20.0);
    float2 perpCoord = float2(dot(relPos, latAxis), dot(relPos, upAxis));
    float coarse = StylizedMangaNoise2D(perpCoord * 4.4 + float2(stepped * 2.37, -stepped * 1.71));
    float fine = StylizedMangaNoise2D(perpCoord * 11.2 + float2(-stepped * 3.13, stepped * 2.89));
    float combined = saturate(coarse * 0.62 + fine * 0.38);
    // Sharp sawtooth/spear peaks rather than uniform smooth swelling
    float spike = smoothstep(0.32, 0.94, combined);
    return spike * spike;
}

/// Core 3D anisotropic body deformation + optional trailing manga-contour spikes.
///   allowContourSpikes = false for face/eyes so facial features deform cleanly with the head without tearing.
///   regionSpikeScale   = 1.0 body/clothes, 1.35 hair (whipping spiky hair trails!).
float3 StylizedApplyMangaDeformWS(
    float3 positionWS,
    float3 normalWS,
    float allowContourSpikes,
    float regionSpikeScale,
    out half mangaSmearT,
    out half mangaTrailMask)
{
    mangaSmearT = 0.0h;
    mangaTrailMask = 0.0h;

    float intensity = saturate(_MangaDeformParams.x);
    if (intensity <= 0.001)
    {
        return positionWS;
    }

    float3 dirWS;
    float3 latAxis;
    float3 upAxis;
    StylizedMangaBuildMotionFrame(_MangaDeformDirWS.xyz, dirWS, latAxis, upAxis);

    float3 pivotWS = _MangaDeformPivotWS.xyz;
    float charH = max(_MangaDeformPivotWS.w, 0.65);
    float feetY = pivotWS.y - charH * 0.48;
    float3 rel = positionWS - pivotWS;
    float relH = saturate((positionWS.y - feetY) / charH);

    // 1. Decompose relative vertex offset into motion-aligned coordinates
    float along = dot(rel, dirWS);
    float vert = dot(rel, upAxis);
    float lat = dot(rel, latAxis);

    // Regional deformation weighting: outer limbs/shoulders/hair exaggerate further than core pelvis;
    // planted soles stay anchored near the ground so feet never clip underground on horizontal dodges.
    float radialOut = saturate(length(float2(lat, vert)) / (charH * 0.32));
    float heightWeight = lerp(0.55, 1.18, smoothstep(0.06, 0.85, relH));
    float regionWeight = lerp(0.84, 1.24, radialOut * 0.55 + (heightWeight - 0.55) * 0.45);
    if (allowContourSpikes < 0.5)
    {
        // Keep head/face/eyes coherent and recognizable with restrained stretch
        regionWeight = min(regionWeight, 0.96);
    }

    // 2. Asymmetric directional stretch (crisp lead pull + longer anime drag on trailing side)
    float stretchAlong = _MangaDeformParams.y * intensity * regionWeight;
    float leadScale = 1.0 + stretchAlong * 0.72;
    float trailScale = 1.0 + stretchAlong * 1.38;
    float stretchedAlong = along >= 0.0 ? (along * leadScale) : (along * trailScale);

    // 3. Volume-preserving lateral & vertical squash (vertical squash can also be negative to elongate upward)
    float latScale = clamp(1.0 - _MangaDeformParams.z * intensity * lerp(0.65, 1.15, heightWeight), 0.52, 1.48);
    float vertScale = clamp(1.0 - _MangaDeformParams.w * intensity * lerp(0.50, 1.10, smoothstep(0.08, 0.90, relH)), 0.55, 1.48);

    float3 deformedWS = pivotWS
                      + dirWS * stretchedAlong
                      + latAxis * (lat * latScale)
                      + upAxis * (vert * vertScale);

    // 4. Dynamic whip-bend along motion arc (upper torso & shoulders lean into acceleration)
    float bend = _MangaDeformDirWS.w * intensity;
    if (abs(bend) > 0.001)
    {
        float bendFactor = (relH - 0.32) * smoothstep(0.05, 0.40, relH);
        deformedWS += dirWS * (bend * bendFactor * charH * 0.55);
    }

    // Prevent grounded soles from being squashed below the original floor height
    if (relH < 0.14)
    {
        deformedWS.y = lerp(max(deformedWS.y, positionWS.y - 0.02), deformedWS.y, smoothstep(0.02, 0.14, relH));
    }

    // 5. Trailing asymmetric jagged manga contour spikes (One Piece / Black Clover / Mob Psycho contour fray!)
    float3 nWS = SafeNormalize(normalWS);
    float backDot = dot(nWS, -dirWS);
    float backAlign = smoothstep(-0.08, 0.68, backDot);
    float trailingPosMask = smoothstep(0.18, -0.24, along / max(charH * 0.35, 0.25));
    float trailMask = saturate(max(backAlign, trailingPosMask * 0.65));

    float spikeAmp = _MangaSmearParams.x * intensity * allowContourSpikes * regionSpikeScale;
    float spikeVal = 0.0;
    if (spikeAmp > 0.001 && backAlign > 0.01)
    {
        spikeVal = StylizedMangaSpikeField(rel, latAxis, upAxis, _MangaSmearParams.w);
        // Add subtle perpendicular flutter so spikes look hand-drawn rather than parallel combs
        float flutter = (StylizedMangaNoise2D(float2(relH * 9.0, floor(_MangaSmearParams.w * 20.0) * 1.7)) - 0.5) * 0.28;
        float3 spikeDir = normalize(-dirWS + upAxis * flutter);
        float spikeLen = spikeAmp * backAlign * (0.18 + 0.98 * spikeVal) * lerp(0.55, 1.25, smoothstep(0.08, 0.85, relH));
        deformedWS += spikeDir * spikeLen;
    }

    mangaTrailMask = (half)trailMask;
    mangaSmearT = (half)saturate(intensity * trailMask * (0.35 + 0.65 * max(spikeVal, trailingPosMask)));
    return deformedWS;
}

/// Evaluates directional manga-style ink hatching + colorized rim bleed on stretched trailing regions.
/// Preserves Niko's original cel-shaded colors and lighting cleanly.
half3 StylizedApplyMangaFragmentShading(
    half3 color,
    float3 positionWS,
    half3 normalWS,
    half3 viewDirWS,
    half mangaSmearT)
{
    half intensity = saturate((half)_MangaDeformParams.x);
    if (intensity <= 0.005h || mangaSmearT <= 0.01h)
    {
        return color;
    }

    float3 dirWS;
    float3 latAxis;
    float3 upAxis;
    StylizedMangaBuildMotionFrame(_MangaDeformDirWS.xyz, dirWS, latAxis, upAxis);

    float3 rel = positionWS - _MangaDeformPivotWS.xyz;
    float stepped = floor(_MangaSmearParams.w * 20.0);

    // Directional hand-drawn manga hatching ticks aligned strictly to the motion axis
    half hatchStrength = saturate(_MangaAccentColor.a);
    if (hatchStrength > 0.01h)
    {
        float perpU = dot(rel, latAxis) * 26.0 + dot(rel, upAxis) * 22.0;
        float alongV = dot(rel, dirWS) * 4.5 + stepped * 1.37;
        float lineWave = StylizedMangaNoise2D(float2(perpU, floor(alongV * 0.65) + stepped * 0.7));
        float hatchStroke = smoothstep(0.66, 0.88, lineWave) * smoothstep(0.24, 0.78, (float)mangaSmearT);
        half3 inkDark = color * half3(0.24h, 0.26h, 0.36h);
        color = lerp(color, inkDark, (half)(hatchStroke * (float)hatchStrength * 0.58 * (float)intensity));
    }

    // Colorized anime silhouette rim bleed on stretched trailing edge (preserving character colors!)
    half colorBlend = saturate((half)_MangaSmearParams.z);
    if (colorBlend > 0.005h)
    {
        half ndotv = saturate(dot(normalWS, viewDirWS));
        half rim = smoothstep(0.22h, 0.82h, 1.0h - ndotv);
        half tintMask = saturate(mangaSmearT * (0.28h + 0.72h * rim)) * colorBlend * intensity;
        half3 vibrance = lerp(color, _MangaAccentColor.rgb * max(color * 1.15h + 0.14h, 0.35h), 0.78h);
        color = lerp(color, vibrance + _MangaAccentColor.rgb * (rim * 0.22h), tintMask);
    }

    return color;
}

/// Computes asymmetric variable manga outline thickness multiplier & directional trailing ink smear offset.
float StylizedComputeMangaOutlineMod(
    float3 positionWS,
    float3 normalWS,
    out float3 extraInkPullWS,
    out half trailOutlineMask)
{
    extraInkPullWS = float3(0.0, 0.0, 0.0);
    trailOutlineMask = 0.0h;

    float intensity = saturate(_MangaDeformParams.x);
    if (intensity <= 0.001)
    {
        return 1.0;
    }

    float3 dirWS;
    float3 latAxis;
    float3 upAxis;
    StylizedMangaBuildMotionFrame(_MangaDeformDirWS.xyz, dirWS, latAxis, upAxis);

    float3 rel = positionWS - _MangaDeformPivotWS.xyz;
    float backAlign = smoothstep(-0.15, 0.65, dot(SafeNormalize(normalWS), -dirWS));
    float spike = StylizedMangaSpikeField(rel, latAxis, upAxis, _MangaSmearParams.w);

    // Variable outline thickness: crisp leading edge (1.0x), bold jagged ink smear on trailing contour
    float thickBoost = max(_MangaSmearParams.y, 0.0) * intensity;
    float widthMul = 1.0 + thickBoost * backAlign * (0.42 + 0.95 * spike);

    // Extra trailing ink-contour pull so the outline visibly shears past the deformed trailing mesh edge
    float pullAmt = _MangaSmearParams.x * 0.42 * intensity * backAlign * (0.25 + 0.85 * spike);
    extraInkPullWS = -dirWS * pullAmt;

    trailOutlineMask = (half)saturate(backAlign * intensity);
    return widthMul;
}

#endif
