# PixelPass agent notes

This repo’s art direction is a stable 3D pixel look. Follow `.cursor/rules/pixelpass-core-visual.mdc` on every task, and `.cursor/rules/pixelpass-vertex-vfx.mdc` when editing `Assets/PixelPass`.

**Vertex VFX** (smear and anything after it) goes through `PixelPassApplyVertexEffects` only. Do not edit cel/toon fragment lighting, the pixel grid, or the outline pass to add an effect unless the user asked to change the core look.

**Camera zoom** goes through `CameraZoomController` / `PixelPerfectGrid.SetRuntimeZoomMultiplier`, never by writing `orthographicSize` while the grid drives size — otherwise snap and pixelation desync from framing.

**World lighting** is a dedicated handler (`PixelPassWorldLighting` under `Assets/PixelPass/World/`): Dylearn cloudy daylight sun + projected cloud shade on the **main light band only**. Weather presets belong here later. See `Assets/PixelPass/World/WORLD_LIGHTING.md`. Do not fold cloud shade into Screen Impact or the pixel grid.

**Grass** is a dedicated module under `Assets/PixelPass/Grass/`: Dylearn instanced billboards, wind, patch colours, character displacement. Uses the same cloud globals as world lighting. Setup: **Tools → Pixel Pass → Grass → Apply Setup**. Do not route grass through `PixelPassApplyVertexEffects` or cel/toon lit shaders.

**Screen impact** is a **sibling** of PixelPass (not inside it): `ScreenImpactDirector` + `ScreenImpactRendererFeature` (key **F**) run at `AfterRenderingPostProcessing + 1`. While active, `OutlinedPixelate` **skips** so the flash grades the unpixelated frame (grid/snap untouched). Optional solid fullscreen tint and/or Vefects-style radial distort + fullscreen grade (Boost → Contrast → Desaturate), a **per-object silhouette floor** that resolves each object to one tone (**Silhouette** mode floods every object with ink and is the default; **Tone** mode lets albedo pick the pole, which hides light objects in a light field), Screen Color ink/paper polarity with an optional Polarity Curve, and optional **LUT Core** radial spikes. Every grade channel is driven by a Vefects Custom Data curve on the preset step. No per-object layer masks. The old Vefects Port A/B (key **G**) was deleted — one flash path only; new effects become preset step fields, not new renderer features. See `Assets/Scripts/ScreenImpact/SCREEN_IMPACT_HANDOFF.md`. Do not fold impact into PixelPass. Shake is a separate future channel.

**Dev Log:** optional session file at `Logs/dev-session.log` (**Tools → Dev Log → Enabled**). When debugging Play Mode / editor actions, agents should read that file instead of asking for Console pastebacks. API: `DevLog.Event/Action/Info/...` (no-op when off).

**Project Memory & Skills:** Read `.agents/rules/core-memory.md` (the single canonical core-memory file shared across all agents) and `.agents/rules/anim-migration-memory.md` for active project state, ownership map, migration roadmap from `../RigelFrix.github.io`, and standing constraints. Deep on-demand references live in `Docs/` (`Docs/migration-reference.md`, `Docs/pixelpass-architecture.md`), and project runbooks live in `.agents/skills/`. Only patch `.agents/rules/core-memory.md` in-place when a lasting architectural change lands; do not modify handoff `.md` files unless explicitly requested.


