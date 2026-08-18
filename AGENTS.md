# PixelPass agent notes

This repo’s art direction is a stable 3D pixel look. Follow `.cursor/rules/pixelpass-core-visual.mdc` on every task, and `.cursor/rules/pixelpass-vertex-vfx.mdc` when editing `Assets/PixelPass`.

**Vertex VFX** (smear and anything after it) goes through `PixelPassApplyVertexEffects` only. Do not edit cel/toon fragment lighting, the pixel grid, or the outline pass to add an effect unless the user asked to change the core look.
