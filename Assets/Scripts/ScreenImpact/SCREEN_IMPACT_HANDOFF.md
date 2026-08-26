# Screen Impact — conversation handoff / transcript

**Purpose:** Context dump for the next AI (or human) continuing Screen Impact work in Pixel_Pass — especially when switching machines.  
**Last updated:** 2026-08-27 (~01:15 UTC+8)  
**Branch:** `pixelpass-integrate` → `origin/pixelpass-integrate` (`https://github.com/RigelFrix/Pixel_Pass.git`)  
**Raw Cursor transcript (this machine):** [`Screen Impact / Vefects Port`](205b2ddb-87b9-4786-8edd-ac6b49744468)  
**Dev Log:** `Logs/dev-session.log` (gitignored; enable **Tools → Dev Log → Enabled**)

> At handoff time: large Screen Impact / Port / Dev Log / FlatColor change set was **staged** but **not yet committed or pushed**. User asked to save this transcript before finishing the push.

---

## 0. What to do next (priority)

1. **Open bug — white cube vanishes on black flash**  
   User has two Flat Color cubes (black + white). Flash “reads” the black cube, but when the screen flash is in its **black** phase, the **white cube disappears**.  
   Root cause: Port peak `Invert≈1` does `color = 1 - color`, so white→black and blends into a black field. Same class of issue for Screen Impact Smart Recolor when remapped ink matches the local flash field.  
   User intent (do **not** reinvent fold-to-same-ink):
   - Revert “both poles → ink” fold experiments (already reverted).
   - Flash should **smart-read screen colors** and **invert black↔white**, because the flash palette has **both** tones.
   - Still broken on black flash regions for white sources — next AI must fix that without losing invert polarity between black and white objects.
   Suggested direction discussed but **not implemented**: map objects from **pre-invert source luma** (white→black, black→white), keep a **dual-tone field** (noise / mid / paper-ink), do not let full-screen invert turn the whole field the same color as the remapped white cube.

2. Finish **commit + push** to `origin/pixelpass-integrate` if still pending (user interrupted push to save this handoff first).

3. Continue A/B: **F** = Screen Impact (default), **G** = Vefects Port.

---

## 1. Project constraints (do not violate)

- Art direction is a **frozen 3D pixel look**. Do not touch PixelPass core (grid, outline, cel Frag) unless the user asks to change the look.
- Rules: `.cursor/rules/pixelpass-core-visual.mdc`, `AGENTS.md`, `.cursor/rules/pixelpass-vertex-vfx.mdc`, `.cursor/rules/dev-log.mdc`.
- **Screen Impact / Vefects Port are siblings of PixelPass**, not inside it.
  - Both run at `AfterRenderingPostProcessing + 1`.
  - **Never** use `AfterRendering` — raced URP Z-binning jobs.
  - Do **not** fold impact into `OutlinedPixelate` / `PixelPerfectGrid` / lit Frag beyond the existing **skip gate**.
- **PixelPass mute during flash (current):** `OutlinedPixelateRendererFeature` returns early when `ScreenImpactFrameState.IsActive` **or** `VefectsImpactFramePortState.IsActive`. Grid/snap stay on; only the pixelate/outline blit is skipped so the flash grades the unpixelated frame.
- Camera zoom via `CameraZoomController` / `PixelPerfectGrid.SetRuntimeZoomMultiplier` only.
- Reference: `Assets/Vefects/Easy Impact Frames/` (Advanced Impact Frame + `VFX_Impact_Frame_01`).

---

## 2. Two paths (A/B)

| Key | System | Notes |
|-----|--------|--------|
| **F** | Screen Impact (`ScreenImpactDirector` + `ScreenImpactRendererFeature`) | Grade Boost→Contrast→Desat; Smart Recolor (Screen Color ink/paper); optional **LUT Core**. Invert grade param removed — polarity via Screen Color. |
| **G** | Vefects Port (`VefectsImpactFramePort*`) | Ground-up URP port. Boost→Contrast→**Invert**→Desat; solid BW while Invert up; **polar** warp; **no LUT Core**. G mutes Screen Impact while Port plays. |

Setup Port: **Tools → Screen Impact → Vefects Port → Apply Setup**.

SampleScene Player should already have both Director/Trigger (F) and Port Driver/Trigger (G), center on `PlayerModel`.

---

## 3. Screen Impact (F) — product intent

1. Optional **polar UV warp** (Vefects-style; aspect-corrected; mirror UV sample — no `saturate` cutoff).
2. Grade: Boost → Contrast → Desaturate.
3. **Smart recolor**: Screen Color = paper; ink = `1 - paper`. Current remap: `lerp(paper, ink, crushedLuma)` = **invert** into palette (dark→paper, light→ink).
4. Optional **LUT Core** from End LUT mask (`ImpactLutCoreMask.tga`). Modes: VefectsRadius (ring) vs RadialLines (experimental spokes — not preferred).
5. Epicenter UV **frozen** at Play; EffectTime = **elapsed** (not `_Time.y`) for consistent retriggers while moving.

**Rejected:** per-object layer masks; opaque tint lerp killing warp; inventing Effect 4 spokes without End LUT.

---

## 4. Vefects Port (G) — current design

- Event: `AfterRenderingPostProcessing + 1` (same slot as SI; PixelPass skipped while active).
- Earlier experiment put Port at `BeforeRenderingPostProcessing` so BW hit faces before outlines — **superseded** by PixelPass mute.
- Warp: **polar** noise restored (screen-space-only warp was rejected as “wrong”).
- Curves match VFX Impact Frame Custom Data (~1s); Size curve still dips (can look peaky).
- Solid silhouette only while **Invert** high (Desat=1 from t=0 must not binary-crush the whole flash alone).
- Telemetry: `VefectsImpactFramePortFeature` enqueue/record counts; **H** / auto dumps via `ScreenImpactDiagnostics` → Console + Dev Log.

---

## 5. Pipeline snippets

**Screen Impact**

```
UV → DistortUV → MirrorUV → sample
  → Grade (Boost→Contrast→Desat)
  → SmartRecolor(ScreenColor) if flash+grade
  → LutCore optional
```

**Port**

```
UV → polar DistortOffset → MirrorUV → sample
  → Boost→Contrast→Invert→Desat
  → SolidSilhouette while Invert
```

---

## 6. Key files

| Path | Role |
|------|------|
| `Assets/Scripts/ScreenImpact/ScreenImpactDirector.cs` | F — play preset, freeze center, publish state |
| `Assets/Scripts/ScreenImpact/ScreenImpactRendererFeature.cs` | F — blit after PP+1 |
| `Assets/Scripts/ScreenImpact/Shaders/ScreenImpactFrame.hlsl` | Distort, grade, smart recolor, LUT Core |
| `Assets/Scripts/ScreenImpact/VefectsPort/*` | G — driver, feature, state, trigger, hlsl/shader |
| `Assets/PixelPass/Runtime/OutlinedPixelateRendererFeature.cs` | Skip enqueue while F or G active |
| `Assets/Scripts/ScreenImpact/ScreenImpactDiagnostics.cs` | Fire/peak/mid dumps |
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
7. Invert still fails: on **black flash**, white cube not read — **open**, see §0.
8. User asked to push to remote, then paused to **save this handoff** first.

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
// F
director.Play(preset, impactCenter, impactCenterLocalOffset);

// G
portDriver.Play(centerTransform, localOffset);
```

Test: Play Mode, **F** / **G**, optional **H** for diag. Read `Logs/dev-session.log`.
