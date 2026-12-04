#ifndef STYLIZED_CHARACTER_LIT_INPUT_INCLUDED
#define STYLIZED_CHARACTER_LIT_INPUT_INCLUDED

// Shared UnityPerMaterial CBUFFER for Stylized/Character Lit.
// Included by every pass (ForwardLit, Outline, ShadowCaster, DepthOnly, DepthNormals) so the
// SRP Batcher sees an identical constant layout across all passes.

#include "../../PixelPass/ShaderLibrary/PixelPassVertexEffectProperties.hlsl"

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
half _OutlineEnabled;
float _OutlineWidthPx;
half _OutlineDarken;
float _OutlineZBias;
half _CloudShadeStrength;
PIXELPASS_VERTEX_EFFECT_PROPERTIES
CBUFFER_END

#endif
