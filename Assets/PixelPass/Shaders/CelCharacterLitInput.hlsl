#ifndef PIXELPASS_CEL_CHARACTER_LIT_INPUT_INCLUDED
#define PIXELPASS_CEL_CHARACTER_LIT_INPUT_INCLUDED

// Single definition of this shader's material constants. Every pass includes this file so the
// UnityPerMaterial layout stays byte-identical across them, which is what the SRP Batcher
// requires. Textures come from URP SurfaceInput.hlsl and are deliberately not redeclared here.
//
// Include after URP Core.hlsl.

#include "../ShaderLibrary/PixelPassVertexEffectProperties.hlsl"

CBUFFER_START(UnityPerMaterial)
float4 _BaseMap_ST;
half4 _BaseColor;
half4 _EmissionColor;
half4 _HighlightColor;
half4 _ShadowColor;
half4 _SpecularColor;
half4 _RimColor;
half _Cutoff;
half _Smoothness;
half _ShadeSteps;
half _AmbientStrength;
half _BandSoftness;
half _SpecularThreshold;
half _SpecularStrength;
half _RimPower;
half _RimStrength;
PIXELPASS_VERTEX_EFFECT_PROPERTIES
CBUFFER_END

#endif
