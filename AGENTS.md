# PixelPass agent notes

This repo’s art direction is a stable 3D pixel look. Follow `.cursor/rules/pixelpass-core-visual.mdc` on every task, and `.cursor/rules/pixelpass-vertex-vfx.mdc` when editing `Assets/PixelPass`.

**Vertex VFX** (smear and anything after it) goes through `PixelPassApplyVertexEffects` only. Do not edit cel/toon fragment lighting, the pixel grid, or the outline pass to add an effect unless the user asked to change the core look.

**Camera zoom** goes through `CameraZoomController` / `PixelPerfectGrid.SetRuntimeZoomMultiplier`, never by writing `orthographicSize` while the grid drives size — otherwise snap and pixelation desync from framing.

**Screen impact** is a **sibling** of PixelPass (not inside it): `ScreenImpactDirector` + `ScreenImpactRendererFeature` (key **F**) and Vefects Port (key **G**) both run at `AfterRenderingPostProcessing + 1`. While either is active, `OutlinedPixelate` **skips** so the flash grades the unpixelated frame (grid/snap untouched). Optional solid fullscreen tint and/or Vefects-style radial distort + fullscreen grade (Boost → Contrast → Desaturate) with Screen Color ink/paper polarity, plus optional **LUT Core** radial spikes on Screen Impact only. Port has **no LUT Core**. No per-object layer masks. See `Assets/Scripts/ScreenImpact/SCREEN_IMPACT_HANDOFF.md`. Do not fold impact into PixelPass. Shake is a separate future channel.

**Dev Log:** optional session file at `Logs/dev-session.log` (**Tools → Dev Log → Enabled**). When debugging Play Mode / editor actions, agents should read that file instead of asking for Console pastebacks. API: `DevLog.Event/Action/Info/...` (no-op when off).

