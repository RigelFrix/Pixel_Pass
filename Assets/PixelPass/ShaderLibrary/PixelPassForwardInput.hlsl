#ifndef PIXELPASS_FORWARD_INPUT_INCLUDED
#define PIXELPASS_FORWARD_INPUT_INCLUDED

// Cluster lighting (URP 17 `_CLUSTER_LIGHT_LOOP`) compiles LIGHT_LOOP_BEGIN into both
// vertex and fragment programs. That macro reads inputData.positionWS and
// inputData.normalizedScreenSpaceUV. Leaving it undeclared pinks every PixelPass lit material.
//
// Include after URP Lighting.hlsl. Call once at the top of Frag, before any light loop.

void PixelPassInitForwardInputData(float3 positionWS, float4 positionCS, out InputData inputData)
{
    inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
}

#endif
