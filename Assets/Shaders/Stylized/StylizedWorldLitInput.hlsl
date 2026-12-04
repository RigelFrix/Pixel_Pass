#ifndef STYLIZED_WORLD_LIT_INPUT_INCLUDED
#define STYLIZED_WORLD_LIT_INPUT_INCLUDED

// Shared UnityPerMaterial CBUFFER for Stylized/World Toon Lit.
// Included by every pass (ForwardLit, ShadowCaster, DepthOnly, DepthNormals) for SRP Batcher parity.

#include "../../PixelPass/ShaderLibrary/PixelPassVertexEffectProperties.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
half4 _BaseColor;
half4 _EmissionColor;
half4 _ShadowTint;
half4 _RimColor;
half4 _LowTintColor;
half4 _AerialColor;
half _Cutoff;
half _UseVertexColor;
half _BandLevel0;
half _BandLevel1;
half _BandLevel2;
half _BandEdge1;
half _BandEdge2;
half _BandSoftness;
half _AmbientStrength;
half _RimPower;
half _RimStrength;
half _CloudShadeStrength;
half _EnableLowElevationTint;
float _LowTintMinY;
float _LowTintMaxY;
half _LowTintStrength;
half _EnableAerialHaze;
float _AerialStartDist;
float _AerialEndDist;
half _AerialStrength;
half _EnableSeeThroughDither;
PIXELPASS_VERTEX_EFFECT_PROPERTIES
CBUFFER_END

#endif
