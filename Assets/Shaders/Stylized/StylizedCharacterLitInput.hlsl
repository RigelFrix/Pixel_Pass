#ifndef STYLIZED_CHARACTER_LIT_INPUT_INCLUDED
#define STYLIZED_CHARACTER_LIT_INPUT_INCLUDED

// Shared UnityPerMaterial CBUFFER for Stylized/Character Lit.
// Included by every pass (ForwardLit, Outline, ShadowCaster, DepthOnly, DepthNormals) so the
// SRP Batcher sees an identical constant layout across all passes.

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
half4 _BaseColor;
half4 _EmissionColor;
half4 _CharAmbientColor;
half4 _ShadowBiasColor;
half4 _CharKeyColor;
float4 _CharKeyDir;
half4 _SssColor;
half4 _FaceSssColor;
half4 _RimColor;
half4 _HairSheenColor;
half4 _HairInkColor;
half _Cutoff;
half _CelThresholdLow;
half _CelThresholdHigh;
half _DirectDiffuseFill;
half _AmbientSHStrength;
half _SssCenter;
half _SssWidth;
half _IsFace;
half _FaceLightBoost;
half _RimLow;
half _RimHigh;
half _RimStrength;
half _IsHair;
half _HairSheenStrength;
half _HairCreaseStrength;
half _HairCreaseThreshold;
half _HairBackfaceDarken;
half _HairTipGradient;
half _OutlineEnabled;
float _OutlineWidthPx;
half _OutlineDarken;
float _OutlineZBias;
half _UseOutlineVertexColorAlpha;
half _CloudShadeStrength;
// RigelFrix per-bone Quadratic-Bezier skinned smear properties (world-smear.js)
float _SmearStretch;
float _SmearNoiseScale;
float _SmearNoisePower;
half4 _SmearSheenColor;
// Colorized manga motion deformation & outline smearing (0 intensity = untouched)
float4 _MangaDeformPivotWS;
float4 _MangaDeformDirWS;
float4 _MangaDeformParams;
float4 _MangaSmearParams;
half4 _MangaAccentColor;
CBUFFER_END

// Optional scene-wide climate globals published by StylizedSceneLighting (0 = use per-material defaults)
half _StylizedCharLightActive;
half4 _StylizedCharAmbientGlobal;
half4 _StylizedCharKeyGlobal;
half _StylizedCharFaceLiftGlobal;
half _StylizedWeatherWet;
half _StylizedWeatherFog;
half4 _StylizedWeatherFogColor;
float4 _StylizedSkyParams; // (dawn, storm, heat, gold)

#endif
