#ifndef STYLIZED_WIND_FIELD_INCLUDED
#define STYLIZED_WIND_FIELD_INCLUDED

// Unified GPU Wind Field shared by Island Grass, Tree/Bush Foliage, and Leaf Cards.
// Published exclusively by StylizedSceneLighting (single source of truth):
//   _StylizedWindMap    : 256x256 seamless linear RGBA wind-wave map (R=wave, G=swell, B=shimmer, A=crest)
//   _StylizedWindDir    : xy = normalized wind XZ dir, zw = perpendicular XZ dir
//   _StylizedWindParams : x = windPhase, y = windStrength, z = gustStrength, w = rainAmount

TEXTURE2D(_StylizedWindMap);
SAMPLER(sampler_StylizedWindMap);

float4 _StylizedWindDir;
float4 _StylizedWindParams;

struct StylizedWindSample
{
    float wave;     // 0..1 broad rolling meadow wave
    float gust;     // 0..1 shaped gust crest (drives sunlit wave sheen + strong lean)
    float flutter;  // -1..+1 organic cross-eddy / blade breathing
    float2 dir;     // normalized horizontal wind direction XZ
    float2 perp;    // perpendicular horizontal axis XZ
    float strength; // effective wind scalar (0.25..3.5)
    float rain;     // 0..1 rain intensity
};

StylizedWindSample StylizedSampleWind(float2 worldXZ)
{
    StylizedWindSample s;

    bool hasPublished = (dot(_StylizedWindDir.xy, _StylizedWindDir.xy) > 0.01);
    s.dir = hasPublished ? _StylizedWindDir.xy : float2(-0.5708, 0.8211);
    s.perp = hasPublished ? _StylizedWindDir.zw : float2(-0.8211, -0.5708);

    float t = hasPublished ? _StylizedWindParams.x : _Time.y;
    float baseStrength = hasPublished ? _StylizedWindParams.y : 1.0;
    float gustAmp = hasPublished ? _StylizedWindParams.z : 0.35;
    s.rain = hasPublished ? _StylizedWindParams.w : 0.0;
    s.strength = clamp(baseStrength, 0.15, 3.5);

    float along = dot(worldXZ, s.dir);
    float across = dot(worldXZ, s.perp);

    // 2 hardware bilinear taps on the seamless 256x256 wind map — zero per-vertex hash noise!
    // Primary broad sweeping meadow wave (~26m period scrolling smoothly downwind)
    float2 uvPrimary = float2(along * 0.038 - t * 0.135, across * 0.024 + sin(t * 0.18) * 0.04);
    float4 w1 = SAMPLE_TEXTURE2D_LOD(_StylizedWindMap, sampler_StylizedWindMap, uvPrimary, 0);

    // Secondary faster diagonal cross-swell & organic eddy turbulence (~13m period)
    float2 uvSecondary = float2(along * 0.072 - t * 0.24, across * 0.058 + t * 0.035);
    float4 w2 = SAMPLE_TEXTURE2D_LOD(_StylizedWindMap, sampler_StylizedWindMap, uvSecondary, 0);

    // Graceful fallback if _StylizedWindMap has not yet been bound (e.g., fresh Edit Mode shader reload)
    float mapReady = step(0.001, w1.r + w1.g + w1.b + w1.a);
    float analyticWave = 0.5 + 0.5 * sin(along * 0.24 - t * 1.45 + sin(across * 0.14) * 1.2);
    float analyticSwell = 0.5 + 0.5 * sin(along * 0.45 - t * 2.1 + across * 0.28);

    float primary = lerp(analyticWave, w1.r, mapReady);
    float swell = lerp(analyticSwell, w2.g, mapReady);
    float shimmer = lerp(0.5, w2.b, mapReady);
    float crest = lerp(smoothstep(0.35, 0.85, primary), w1.a, mapReady);

    // Blend broad rolling wave with cross-swell so waves rise, merge, and roll naturally
    s.wave = saturate(primary * 0.65 + swell * 0.35);
    s.gust = saturate(crest * (0.55 + 0.45 * swell) * (0.65 + gustAmp * 0.85));
    s.flutter = (shimmer - 0.5) * 2.0;

    return s;
}

#endif
