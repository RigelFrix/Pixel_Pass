#ifndef PIXELPASS_VERTEX_EFFECTS_INCLUDED
#define PIXELPASS_VERTEX_EFFECTS_INCLUDED

// Single entry point for every vertex-stage VFX in PixelPass.
//
// Every pass of every PixelPass lit shader runs its object-space position through this function,
// including ShadowCaster, DepthOnly and DepthNormals. That is what keeps cast shadows and the
// depth/normal driven outlines locked to the same silhouette the ForwardLit pass draws.
//
// To add a VFX: give it its own header next to this one, declare its material constants in
// PixelPassVertexEffectProperties.hlsl, copy matching HideInInspector Properties into both
// lit shaders, include the header below, and add one line to PixelPassApplyVertexEffects.
// Do not edit Cel/Toon Frag, OutlinedPixelate, or PixelPerfectGrid for a vertex VFX.
// See .cursor/rules/pixelpass-vertex-vfx.mdc.

#include "PixelPassSmear.hlsl"

float3 PixelPassApplyVertexEffects(float3 positionOS)
{
    positionOS = PixelPassApplySmear(positionOS);

    return positionOS;
}

#endif
