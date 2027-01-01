#ifndef PIXELPASS_VERTEX_EFFECT_PROPERTIES_INCLUDED
#define PIXELPASS_VERTEX_EFFECT_PROPERTIES_INCLUDED

// Material constants for every vertex-stage VFX, expanded inside each shader's UnityPerMaterial
// block. They live in one macro so both lit shaders and all four of their passes declare them in
// the same order, which is what the SRP Batcher requires.
//
// This has to be a macro rather than its own CBUFFER because the constants must sit inside
// UnityPerMaterial for MaterialPropertyBlock overrides to reach them.
//
// When adding a VFX, append its constants here and read them from that VFX's own header.

#define PIXELPASS_VERTEX_EFFECT_PROPERTIES \
    float4 _SmearCurrentPositionWS;        \
    float4 _SmearPreviousPositionWS;       \
    float _SmearStrength;                  \
    float _SmearMaxDistance;               \
    float _SmearNoiseScale;

#endif
