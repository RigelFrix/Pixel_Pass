# PixelPass agent notes

This repo’s art direction is a stable 3D pixel look. Follow `.cursor/rules/pixelpass-core-visual.mdc` on every task, and `.cursor/rules/pixelpass-vertex-vfx.mdc` when editing `Assets/PixelPass`.

**Vertex VFX** (smear and anything after it) goes through `PixelPassApplyVertexEffects` only. Do not edit cel/toon fragment lighting, the pixel grid, or the outline pass to add an effect unless the user asked to change the core look.

**Camera zoom** goes through `CameraZoomController` / `PixelPerfectGrid.SetRuntimeZoomMultiplier`, never by writing `orthographicSize` while the grid drives size — otherwise snap and pixelation desync from framing.

**Screen impact** is a **sibling** of PixelPass (not inside it): `ScreenImpactDirector` + `ScreenImpactRendererFeature` run just after PixelPass (`AfterRenderingPostProcessing + 1`). Optional solid fullscreen tint and/or Vefects-style radial distort + fullscreen grade (Boost → Contrast → Desaturate) with Screen Color ink/paper polarity — no per-object layer masks. See `Assets/Scripts/ScreenImpact/SCREEN_IMPACT_HANDOFF.md` for full conversation context. Do not fold impact into PixelPass. Shake is a separate future channel.
