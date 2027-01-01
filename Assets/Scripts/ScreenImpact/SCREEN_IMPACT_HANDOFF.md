# Screen Impact — conversation handoff / transcript

**Purpose:** Context dump for the next AI (or human) continuing Screen Impact work in Pixel_Pass — especially when switching machines.  
**Last updated:** 2026-08-30 (~15:45 UTC+8)  
**Branch:** `pixelpass-integrate` → `origin/pixelpass-integrate` (`https://github.com/RigelFrix/Pixel_Pass.git`)  
**Raw Cursor transcript (this machine):** [`Screen Impact / Vefects Port`](205b2ddb-87b9-4786-8edd-ac6b49744468)  
**Dev Log:** `Logs/dev-session.log` (gitignored; enable **Tools → Dev Log → Enabled**)

> At handoff time: large Screen Impact / Port / Dev Log / FlatColor change set was **staged** but **not yet committed or pushed**. User asked to save this transcript before finishing the push.

---

## 0. What to do next (priority)

> **There is only one flash path now.** The Vefects Port (key **G**) was deleted on 2026-08-30 after its
> behaviour was folded into the Director. Everything is **Screen Impact**, key **F**. If you find a stale
> reference to `VefectsImpactFramePort*`, it is dead — delete it.

1. **Object floor / silhouette mask** — implemented, confirmed working by the user (2026-08-30).  
   Per step in the preset: **Floor Objects / Mode / Tone Threshold / Rim (px)**.  
   **Mode** defaults to **Silhouette**: coverage alone decides, so every object floods with ink and only the
   background stays paper. **Tone** is the older behaviour where each object's albedo picks its pole — it keeps
   the scene's light/dark structure but makes light objects vanish into a light field, which reads as "the flash
   only affected the outlines" (§3a).  
   A material with no `_BaseColor`/`_BaseMap` reads as a solid black blob — give it `_ImpactSilhouetteTone` (§3a).

2. **Vefects Custom Data curves on the Director** — implemented, confirmed working (§3b).  
   `HitImpact_VefectsFrame.asset` is the Vefects-parity step; `HitImpact_BWFlash.asset` is the hand-tuned one.

3. **Next feature:** the user wants to import the rest of `Assets/Vefects/` and drive it as a **flash sequencer**
   in the hit impact preset. The step list on `ScreenImpactPreset` is already the sequencer spine — new effects
   should become step fields + curves there, not new renderer features.

4. Not done yet: **alpha-clipped materials** draw as full quads in the mask (no cutout), and the mask does **not** run PixelPass vertex effects, so a smeared mesh floors from its unsmeared shape. Both are invisible at Strength 1; revisit if partial-strength steps look ghosted.

---

## 1. Project constraints (do not violate)

- Art direction is a **frozen 3D pixel look**. Do not touch PixelPass core (grid, outline, cel Frag) unless the user asks to change the look.
- Rules: `.cursor/rules/pixelpass-core-visual.mdc`, `AGENTS.md`, `.cursor/rules/pixelpass-vertex-vfx.mdc`, `.cursor/rules/dev-log.mdc`.
- **Screen Impact is a sibling of PixelPass**, not inside it.
  - Runs at `AfterRenderingPostProcessing + 1`.
  - **Never** use `AfterRendering` — raced URP Z-binning jobs.
  - Do **not** fold impact into `OutlinedPixelate` / `PixelPerfectGrid` / lit Frag beyond the existing **skip gate**.
- **PixelPass mute during flash:** `OutlinedPixelateRendererFeature` returns early when `ScreenImpactFrameState.IsActive`. Grid/snap stay on; only the pixelate/outline blit is skipped so the flash grades the unpixelated frame.
- Camera zoom via `CameraZoomController` / `PixelPerfectGrid.SetRuntimeZoomMultiplier` only.
- Reference: `Assets/Vefects/Easy Impact Frames/` (Advanced Impact Frame + `VFX_Impact_Frame_01`).

---

## 2. The single path

| Key | What | Notes |
|-----|------|-------|
| **F** | Fire the preset (`ScreenImpactTestTrigger` → `ScreenImpactDirector`) | Polar warp; grade Boost→Contrast→Desat; per-object floor; optional **LUT Core**. Polarity via Screen Color + Polarity Curve. |
| **H** | `ScreenImpactDiagnostics.LogReport` | Pasteable state dump → Console + Dev Log. |

Setup: **Tools → Screen Impact → Apply Setup** (material, silhouette material, renderer feature, preset),
then **Tools → Screen Impact → Add Director + Test Trigger To Selection** on the Player.

**Removed 2026-08-30:** the Vefects Port A/B (`VefectsPort/`, its renderer feature on both
`PC_Renderer`/`Mobile_Renderer`, the `G` trigger + driver on the SampleScene Player, `VefectsImpactFramePort.mat`,
and the Port half of the PixelPass skip gate and diagnostics). Its behaviour lives in §3b.

---

## 3. Screen Impact (F) — product intent

1. Optional **polar UV warp** (Vefects-style; aspect-corrected; mirror UV sample — no `saturate` cutoff).
2. Grade: Boost → Contrast → Desaturate.
3. **Smart recolor**: Screen Color = paper; ink = `1 - paper`. Remap is **dark → ink, light → paper, background → paper**. Screen Color owns polarity, so a black Screen Color swaps the poles (that is the "invert" look).
4. Optional **LUT Core** from End LUT mask (`ImpactLutCoreMask.tga`). Modes: VefectsRadius (ring) vs RadialLines (experimental spokes — not preferred).
5. Epicenter UV **frozen** at Play; EffectTime = **elapsed** (not `_Time.y`) for consistent retriggers while moving.

**Rejected:** per-object layer masks; opaque tint lerp killing warp; inventing Effect 4 spokes without End LUT.

### 3a. Object floor (silhouette mask) — why the reference "reacts to colours"

The Vefects Advanced frame does `saturate(Contrast(grabbedScreen * Boost, Contrast))`. With Boost ≈ 10 that
is a **luminance threshold at roughly 5% luma**, so in their demo scene (dark grid background, lit character)
everything except the background clips to white. Drop that same maths on a scene with light objects on a light
background and both sides clip to the same pole — that is why the white cube and the player "were not affected".
Per-pixel classification also splits a textured or cel-banded object across both poles, which read as blending.

So Screen Impact classifies **per object**, not per pixel:

- `ScreenImpactSilhouette.shader` is drawn as a `DrawingSettings.overrideShader` over all opaque renderers into
  its own colour+depth target. Override shaders keep each material's own `_BaseColor` / `_BaseMap` values.
- Tone = luma of `_BaseColor × averaged _BaseMap`, where the map is averaged over a **fixed 9-tap grid at a
  coarse mip**. The taps ignore the fragment UV, so every pixel of the object resolves to the same number —
  textures and detailed meshes cannot speckle. Compared in sRGB so the threshold matches the colour picker.
- Buffer layout: `R` tone, `G` coverage, `BA` 16-bit hash of the object transform.
- The filter floors from that mask at the **warped** UV, so the radial distortion still shows.
- **Mode** picks what a covered pixel resolves to, and this is the difference between a flash that
  reads and one that looks like it only touched the outlines:
  - **Silhouette** (default) — coverage alone decides. Every object floods with ink, only the
    background stays paper. This is the solid impact frame: the whole visible scene becomes one
    shape against the sky.
  - **Tone** — the object's own albedo luma picks its pole against **Tone Threshold**, so the
    scene keeps its light/dark structure. The trap: a light object floors to `paper`, the same
    pole as the background, so its interior vanishes and only the rim survives. A mostly-light
    scene in Tone mode therefore looks like the flash only affected outlines.
- **Rim (px)** cuts object boundaries in the **opposite pole to the surface it lands on**
  (`1 - solid`), which is what keeps touching forms apart once they floor to the same tone — in
  Silhouette mode that means paper lines separating ink shapes. It only fires where **both sides
  floored the same way**: a shape already sitting against the other pole (an ink object against the
  paper sky) needs no help, and rimming it would only erode the silhouette. Boundaries come from the
  object id, not depth: a white cube on a white floor has no coverage break, only a different
  transform.
- Escape hatch: add a `_ImpactSilhouetteTone` float to a material (0 = auto, >0 = forced tone).
  Only matters in Tone mode.
- Cost: one extra geometry pass with no SRP Batcher, only on flash frames. Falls back to the old per-pixel
  luma path when **Floor Objects** is off.

### 3b. Vefects Custom Data curves on a Director step

The Port animated every grade channel from its own `AnimationCurve` (VFX Impact Frame Custom Data, 1s
lifetime). The Director only had **one** fade envelope multiplying flat values, i.e. `intensity * envelope`,
which flattened the reference's peak-then-settle shape into a linear ramp. That, not the shader, was the
"distortion behaviour we had not copied".

A step now carries one curve per channel — **Intensity / Contrast / Boost / Desaturate / Warp Size** — read as
`authored value × curve(normalizedTime)`, the same way the particle multiplied its material constant by Custom
Data. Defaults are the reference keyframes verbatim, flat tangents included
(`ScreenImpactTintFlash.Default*Curve`).

- The **fade envelope now only scales Screen Color strength.** Presets with Fade In/Out at 0 are unaffected.
- An **empty curve means "hold at full"**, so steps authored before this keep behaving as flat values.
  `ScreenImpactPreset.OnValidate` fills empty curves on graded steps with the reference shape.
- Vefects **Invert** comes back as a **Polarity Curve**, not as a grade stage: `y ≥ 0.5` swaps ink and paper
  for that slice of the step, resolved on the CPU in the Director by inverting the published tint. It flips
  **hard** — a half-blended flip would drive paper and ink to the same grey and blank the frame. Polarity is
  the one curve `OnValidate` will *not* auto-fill, since empty = the current no-Invert behaviour.
- **Tools → Screen Impact → Create Vefects Frame Preset** writes `HitImpact_VefectsFrame.asset`: one 1s step,
  Intensity 4 / Boost 2 / Contrast 10 / Desat 1 / Size 1, all six reference curves. Separate asset so
  hand-tuned values in `HitImpact_BWFlash` survive.

---

## 4. Lessons from the deleted Port (do not re-learn these)

The Port existed as an A/B while the reference look was being reverse-engineered. It is gone; these are the
findings worth keeping.

- **Polar** noise warp is correct. A screen-space-only warp was tried and rejected as "wrong".
- Running the flash at `BeforeRenderingPostProcessing` (so BW hit faces before outlines) is **superseded** by
  the PixelPass skip gate. Do not move the event again.
- Desaturate sits at 1 from t=0, so it cannot be the thing that binary-crushes the frame. In the Port that job
  fell to Invert; here it is the object floor.
- Two parallel flash paths cost a whole debugging session — the user was pressing **G** while fixes landed on
  **F**. If a new effect needs a trial run, put it behind a preset step, not a second renderer feature.

---

## 5. Pipeline

```
Step time t → per-channel Custom Data curves → Intensity / Contrast / Boost / Desat / Size
             → Polarity curve ≥ 0.5 → publish inverted tint

Silhouette pass (only while flash+grade+Floor Objects)
  all opaque renderers → overrideShader → R tone, G coverage, BA objectId

UV → DistortUV → MirrorUV → sample
  → Grade (Boost→Contrast→Desat)
  → Floor to ink/paper from the mask at the warped UV
       Silhouette mode: covered → ink, background → paper
       Tone mode:       covered → albedo luma vs threshold, background → paper
       + rim in the opposite pole on id/coverage breaks
     …or per-pixel identity luma when Floor Objects is off
  → LutCore optional
```

---

## 6. Key files

| Path | Role |
|------|------|
| `Assets/Scripts/ScreenImpact/ScreenImpactDirector.cs` | Play preset, freeze center, evaluate curves, publish state |
| `Assets/Scripts/ScreenImpact/ScreenImpactTintFlash.cs` | One step: values, Custom Data curves, polarity, floor settings |
| `Assets/Scripts/ScreenImpact/Presets/HitImpact_VefectsFrame.asset` | Vefects-parity step (create via Tools menu) |
| `Assets/Scripts/ScreenImpact/Presets/HitImpact_BWFlash.asset` | Hand-tuned step |
| `Assets/Scripts/ScreenImpact/ScreenImpactRendererFeature.cs` | Silhouette mask pass + blit after PP+1 |
| `Assets/Scripts/ScreenImpact/Shaders/ScreenImpactSilhouette.shader` | Per-object tone / coverage / id mask (override shader) |
| `Assets/Scripts/ScreenImpact/Shaders/ScreenImpactFrame.hlsl` | Distort, grade, object floor + ink rim, LUT Core |
| `Assets/PixelPass/Runtime/OutlinedPixelateRendererFeature.cs` | Skip enqueue while the flash is active |
| `Assets/Scripts/ScreenImpact/ScreenImpactDiagnostics.cs` | H dump: state, curve-driven channels, scene, features |
| `Assets/Scripts/DevLog/*` | Session log API + Tools menu |
| `Assets/PixelPass/Shaders/FlatColor.shader` + `Materials/FlatColor.mat` | Unlit adjustable color (cube tests) |
| `Assets/Scenes/flat.mat`, `flat 1.mat` | Scene cube colors |
| `SCREEN_IMPACT_HANDOFF.md` | This file |

---

## 7. Dev Log (for other-machine debugging)

- Enable: **Tools → Dev Log → Enabled** → writes `Logs/dev-session.log`.
- Agents should **read the log** instead of asking for Console pastebacks (`.cursor/rules/dev-log.mdc`).
- API: `DevLog.Event/Action/Info/Warn/Section/Block` (no-op when off).

---

## 8. Conversation arc (this session, condensed)

1. Stabilized Screen Impact / Port across Play restarts; freeze epicenter; EffectTime = elapsed.
2. Fixed disc/cutoff (`saturate` → mirror UV); aspect-correct warp.
3. Removed LUT Core radial wave from Port; tried Port-before-PixelPass for full-face BW.
4. User: flash/distortion wrong → restored **polar** warp; **mute PixelPass** during F/G so default flash works on unpixelated frame.
5. Added **Flat Color** shader/material; user tested black + white cubes.
6. Smart recolor / solid: tried luma-fold (both poles→ink) — user rejected; wanted **invert** black↔white because flash has both colors.
7. Removed the Invert grade parameter entirely — Screen Color already owns polarity.
8. User asked to push to remote, then paused to **save this handoff** first.
9. Light objects still would not read, and textured / detailed meshes blended during the flash. Read the
   Vefects reference (`SH_Vefects_Impact_Frame_Advanced_01_Always_BIRP`) and found their "reacts to colours"
   is really Boost-as-threshold on a demo scene with strong dark/light separation — see §3a.
10. Replaced per-pixel classification with the **per-object silhouette mask** (§3a) and added the ink rim so a
    light object on a light field still reads. Both assemblies compile; Play Mode check is outstanding (§0).
11. User reported "still does not work". `Logs/dev-session.log` showed only `VefectsPort | Fire` — they were
    pressing **G**, so none of step 10 was running. Nothing was wrong with the fix; it was on the other path.
12. Rather than duplicate the floor into the Port, ported the Port's remaining behaviour **into** the Director:
    per-channel **Vefects Custom Data curves** + **Polarity Curve** for Invert, plus a Vefects-parity preset
    (§3b).
13. User confirmed the flash now works. **Deleted the Vefects Port** entirely (§2) — folder, renderer feature
    on both renderers, scene driver/trigger, material, and every reference in the skip gate, test trigger and
    diagnostics. Moved the **H** diagnostics key onto `ScreenImpactTestTrigger` since it used to live on the
    Port trigger. `Assets/Vefects/` (the source package) is untouched — it is still the reference for the
    effects the user wants to import next.
14. Detour into PixelPass: adaptive **outline** polarity so outlines stay readable on dark objects in unlit
    scenes — see `.cursor/rules/pixelpass-core-visual.mdc`, not this file.
15. User: "make the flash affect the object at full Silhouette color and not just its outline." The floor was
    still tone-driven, so in a light scene objects and background both floored to `paper` and the only surviving
    structure was the ink rim. Added **Floor Mode** (`ScreenImpactFloorMode`) with **Silhouette** as the default
    — coverage alone decides, so objects flood solid — and made the rim draw in the opposite pole to whatever
    it lands on so touching forms still separate (§3a).

---

## 9. Git status at handoff

- Branch: `pixelpass-integrate` (tracking `origin/pixelpass-integrate`).
- Many Screen Impact / Port / Dev Log / FlatColor / renderer / SampleScene files **staged**.
- Left unstaged (likely unrelated / local): `PixelPass_Box.mat`, `CelCharacterLit.shader`, `StylizedToonLit.shader`, `.vsconfig`.
- Commit was attempted then aborted (shell HEREDOC on Windows); push **not** done.
- When resuming push: commit staged set with a message covering Port A/B, Dev Log, PixelPass mute, polar warp, FlatColor; then `git push -u origin HEAD`.

---

## 10. Quick API

```csharp
director.Play(preset, impactCenter, impactCenterLocalOffset);
```

Test: Play Mode, **F** to fire, **H** for the diag dump. Read `Logs/dev-session.log`.
