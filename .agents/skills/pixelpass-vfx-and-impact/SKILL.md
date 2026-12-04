---
name: pixelpass-vfx-and-impact
description: >-
  Adds or updates combat and movement visual effects in Pixel_Pass—vertex smear,
  squash/stretch, hit flash, Screen Impact hit-stop frames, camera zoom punches,
  world lighting/weather, and grass displacement—without violating PixelPass's
  frozen 3D pixel visual pipeline. Use whenever adding VFX, smear, impact frames,
  camera zoom effects, or weather/grass hooks.
---

# PixelPass VFX, Impact & Zoom Runbook

Every visual effect in `Pixel_Pass` has one sanctioned integration path. Do not improvise shortcuts in cel/toon `Frag`, `OutlinedPixelate`, or `Camera.orthographicSize`.

## 1. Vertex VFX (Arm/Blade Smear, Punch Squash/Stretch, Hit Flash, Wind)

Read `.cursor/rules/pixelpass-vertex-vfx.mdc` first. Every PixelPass lit pass (`ForwardLit`, `ShadowCaster`, `DepthOnly`, `DepthNormals`) runs object-space position through `PixelPassApplyVertexEffects` so shadows and outlines deform in lockstep with the mesh.

### Required 5-file recipe for any new vertex effect
1. Add math in a new header `Assets/PixelPass/ShaderLibrary/PixelPass<Effect>.hlsl` (`strength == 0` must be an exact no-op).
2. Append uniforms to `PIXELPASS_VERTEX_EFFECT_PROPERTIES` in `Assets/PixelPass/ShaderLibrary/PixelPassVertexEffectProperties.hlsl` (stays inside `UnityPerMaterial` in identical order for SRP Batcher).
3. Call it once inside `PixelPassApplyVertexEffects` (`Assets/PixelPass/ShaderLibrary/PixelPassVertexEffects.hlsl`).
4. Copy matching `[HideInInspector]` Properties into **both** `Assets/PixelPass/Shaders/CelCharacterLit.shader` and `Assets/PixelPass/Shaders/StylizedToonLit.shader` (otherwise `HasProperty` / MPB overrides fail).
5. Drive per renderer with a `MaterialPropertyBlock` created in `Awake()` (never a field initializer — throws `CreateImpl`). Include child `SkinnedMeshRenderer`s when the mesh is not on the moving root.

### Smear-specific rules (from RigelFrix + PixelPass)
- Existing mover smear: `Assets/PixelPass/Runtime/PixelPassSmearEffect.cs` + `PixelPassSmear.hlsl`.
- For Niko's Flying Knee (`f33–42`), One Punch (`f14–22`), and boss swings: activate smear **only** during active swing + follow-through and reset cleanly to `0` before recovery or alternating arms.
- Never `UsePass "Universal Render Pipeline/Lit/ShadowCaster"` (skips `PixelPassApplyVertexEffects` and desyncs shadows/outlines).
- Never clone or deform `sharedMesh` on CPU.
- Never drop `PixelPassInitForwardInputData` at the top of lit `Frag` (URP 17 `_CLUSTER_LIGHT_LOOP` turns shaders pink without it).

## 2. Screen Impact Hit-Stop / Flash Frames (Sibling Path)

Read `Assets/Scripts/ScreenImpact/SCREEN_IMPACT_HANDOFF.md` before modifying Screen Impact.

- **Single path only:** `ScreenImpactDirector` + `ScreenImpactRendererFeature` running at `AfterRenderingPostProcessing + 1`. Never move to `AfterRendering` (races URP Z-binning jobs) and never create a second impact renderer feature.
- **Trigger API:**
  ```csharp
  director.Play(preset, impactCenterTransform, impactCenterLocalOffset);
  ```
- **Adding new impact looks:** Add `ScreenImpactTintFlash` step fields + `AnimationCurve` channels (Intensity, Contrast, Boost, Desaturate, Warp Size, Polarity Curve) on a `ScreenImpactPreset` asset — e.g., copy `HitImpact_VefectsFrame.asset` or `HitImpact_BWFlash.asset`.
- **Floor Mode:** Default is **Silhouette** (every opaque object floods ink, sky stays paper, opposite-pole rim separates touching forms). Use **Tone** only when albedo brightness should choose poles; light objects on light backgrounds vanish into paper in Tone mode.
- **PixelPass skip gate:** Already wired in `OutlinedPixelateRendererFeature` while `ScreenImpactFrameState.IsActive` so impact grades the unpixelated frame while keeping grid/snap untouched. Do not duplicate or alter grid/snap for flashes.
- **Screen shake:** Keep separate from PixelPass snapping (future unsnapped camera offset channel).

## 3. Gameplay Camera Zoom Punches (Combat, Lock-On, Specials)

- Always route through `CameraZoomController`:
  ```csharp
  CameraZoomController.Active?.PushZoom(this, multiplier, priority);
  // ...when done:
  CameraZoomController.Active?.ClearZoom(this);
  ```
- **Never** write `Camera.orthographicSize` directly while `PixelPerfectGrid` drives size (desyncs pixel snap from framing).

## 4. World Lighting, Weather & Grass Interaction

- **Sun, clouds, weather presets, god rays:** Extend `Assets/PixelPass/World/PixelPassWorldLighting.cs` / `PixelPassWorldWind.cs` (`Assets/PixelPass/World/WORLD_LIGHTING.md`). Never fold clouds into `OutlinedPixelate` or `ScreenImpact`.
- **Grass trampling / impact bend:** Drive via `Assets/PixelPass/Grass/Runtime/PixelPassGrassCharacterDriver.cs` / `PixelPassGrassDisplacementRegistry.cs`. Never route grass through `PixelPassApplyVertexEffects` or cel/toon lit shaders.
- **Dust & landing particles:** Keep regular movement/jump dust subtle; reserve heavier dust bursts and impact streaks for medium/hard falls and combat hits.

## 5. Verification

1. Run `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`.
2. In Play Mode, test with `DevLog` enabled and press **H** (`ScreenImpactDiagnostics.LogReport`) when debugging Screen Impact; read `Logs/dev-session.log`.
3. Verify silhouettes, shadows, outlines, and post-flash restoration stay intact with zero pink shaders or console errors.
4. Patch `.agents/rules/core-memory.md` and `.cursor/rules/core-memory.mdc` if new presets, shader properties, or effects landed.
