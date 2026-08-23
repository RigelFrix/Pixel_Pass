# Screen Impact — conversation handoff / transcript

**Purpose:** Context dump for the next AI (or human) continuing Screen Impact work in Pixel_Pass.  
**Last updated:** 2026-08-24  
**Prior chat transcript (raw):** `C:\Users\Rigel\.cursor\projects\c-Users-Rigel-Documents-PersonalGitHub-Pixel-Pass\agent-transcripts\5663a71e-94f0-46d1-96ad-029d8fa0ee5b\5663a71e-94f0-46d1-96ad-029d8fa0ee5b.jsonl`

---

## 1. Project constraints (do not violate)

- Art direction is a **frozen 3D pixel look**. Do not touch PixelPass core (grid, outline, cel Frag) unless the user asks to change the look.
- Rules: `.cursor/rules/pixelpass-core-visual.mdc`, `AGENTS.md`, and `.cursor/rules/pixelpass-vertex-vfx.mdc` when editing `Assets/PixelPass`.
- **Screen Impact is a sibling of PixelPass**, not inside it.
  - Runs at `AfterRenderingPostProcessing + 1` (right after pixelation).
  - **Never** use `AfterRendering` — that raced URP Z-binning jobs.
  - Do **not** fold impact into `OutlinedPixelate`, `PixelPerfectGrid`, or lit Frag.
- Camera zoom must go through `CameraZoomController` / `PixelPerfectGrid.SetRuntimeZoomMultiplier`, never raw `orthographicSize` while the grid drives size.
- Reference package: `Assets/Vefects/Easy Impact Frames/` (especially Advanced Impact Frame shader + `VFX_Impact_Frame_01`).

---

## 2. What Screen Impact is (current product intent)

Fullscreen hit-flash filter after the pixelated frame:

1. Optional **radial UV warp** (Vefects-style polar noise).
2. Optional **grade**: Boost → Contrast → Desaturate (Invert was removed).
3. **Smart recolor** via **Screen Color** (ink/paper remap). Screen Color is the **paper** (bright end); ink = `1 - paper`.
   - White paper → dark objects read black on white.
   - Black paper → flipped plate (white objects on black).
4. Without Screen Distort: Screen Color + Strength = **solid fullscreen fill** (bookend flashes).

**Explicitly removed / rejected directions:**

| Removed | Why |
|--------|-----|
| Per-object / layer-mask “Invert Target Tint” | Vefects does **fullscreen** grab + grade, not object filtering. User asked to drop layer targeting. |
| `noTint` toggle | Blocked Screen Color on distort steps; replaced by always-available Screen Color. |
| Opaque `lerp(graded, tint, strength)` on top of distort | Strength 1 killed warp; 0.5 made creamy white. |
| `tint * luma` colorize | Black Screen Color zeroed the whole screen. |
| **Invert** grade parameter | Redundant with Screen Color polarity; removed entirely. |

---

## 3. Conversation arc (what we did, in order)

### A. Epicenter offset upward
- Problem: distort center sat too high on the character.
- Causes discussed: combined tint-layer AABB, root vs body, wrong camera vs PixelPerfect grid cam.
- Fix direction: prefer **Impact Center transform + local offset**; project with **PixelPerfectGrid.TargetCamera** first; sub-pixel remainder matches PixelPass (`uv -= SubPixelOffset / gridSize`).
- Test trigger fields: `impactCenter`, `impactCenterLocalOffset` (raise Y from feet to chest if needed).

### B. Fade in / fade out
- Per step: `fadeIn` / `fadeOut` toggles + separate `AnimationCurve`s.
- Envelope multiplies tint strength and distort/grade params over normalized step time `0→1`.

### C. Vefects = smart screen coloring, not layers
- User asked if Vefects uses smart BW coloring vs layer masks.
- Answer: **fullscreen** Boost → Contrast → Invert → Desaturate on grab.
- We removed Invert Target Tint / Tint Layers / target mask pass entirely.

### D. Screen Color as choosable flash / paper color
- Goal: not stuck with black; need white (and other colors).
- Evolved through several wrong compositing models into:
  - **No distort:** solid fill toward Screen Color.
  - **With distort:** ink/paper remap from luma (`lerp(ink, paper, luma)`), Screen Color = paper.

### E. Distort vs color dominance
- User: distort params should own the look; color shouldn’t bury warp.
- Intermediate attempt ignored color while distort on — **rejected** (killed color flexibility).
- Current: distort warps + grades first; Screen Color remaps graded luma to ink/paper (doesn’t opaque-over the warp).

### F. Distortion only in screen center
- Soft radial gate `saturate(1 - rad)` limited warp to epicenter (player).
- Added **`distortRadius`** (default ~4 = whole screen). Gate: `saturate(1 - rad / radius)`.

### G. Size too strong vs Vefects reference
- Size used to only affect noise UV frequency; warp still driven by Amount × Intensity.
- Fix: Size also scales **warp amplitude** (`warp *= sizeMul`) and both noise axes.
- Softer defaults discussed (~0.15). User may have retuned the preset in-editor since.

### H. Invert removed + texture bleed on PixelPass meshes
- Invert parameter removed from flash API / grade / editor / preset.
- Problem: flat default cube looked clean; textured PixelPass player/cube still showed albedo midtones in the flash (“blending”).
- Fix in `ScreenImpactSmartRecolor`: crush luma with Contrast, then `smoothstep` soft-binarize to ink vs paper so textured meshes closer to flat cubes.

---

## 4. Current pipeline (shader)

File: `Assets/Scripts/ScreenImpact/Shaders/ScreenImpactFilter.shader` + `ScreenImpactFrame.hlsl`

```
UV → ScreenImpactDistortUV (if distort)
  → sample camera color
  → ScreenImpactGradeColor: Boost → Contrast → Desaturate
  → if FlashAmount > 0:
       if distort: ScreenImpactSmartRecolor(graded, ScreenColor, amount)
       else: lerp(color, ScreenColor, amount)
```

**Warp packing (approx):**

- `_ImpactDistortParams`: enable, Amount, Size.x base, Size.y base  
- `_ImpactDistortMotion`: Speed.xy, Intensity, Size (Custom2)  
- `_ImpactDistortGrade`: Boost, Contrast, Desaturate, (w unused)  
- `_ImpactDistortGradeBase`: material Boost (10), **Radius**

**Smart recolor (current):**

```hlsl
luma = luminance(graded);
crush = max(4, Contrast);
luma = saturate((luma - 0.5) * crush + 0.5);
luma = smoothstep(0.45, 0.55, luma);
remapped = lerp(1 - paper, paper, luma);
return lerp(graded, remapped, amount);
```

---

## 5. Key files

| Path | Role |
|------|------|
| `Assets/Scripts/ScreenImpact/ScreenImpactDirector.cs` | Plays preset; LateUpdate publishes frame state; epicenter UV |
| `Assets/Scripts/ScreenImpact/ScreenImpactFrameState.cs` | Per-frame values for renderer feature |
| `Assets/Scripts/ScreenImpact/ScreenImpactTintFlash.cs` | One step (Screen Color, fades, distort params) — **no Invert** |
| `Assets/Scripts/ScreenImpact/ScreenImpactPreset.cs` | ScriptableObject list of steps |
| `Assets/Scripts/ScreenImpact/ScreenImpactRequest.cs` | Runtime request (center + local offset) |
| `Assets/Scripts/ScreenImpact/ScreenImpactTestTrigger.cs` | Play Mode fire (key F); Impact Center + local offset |
| `Assets/Scripts/ScreenImpact/ScreenImpactRendererFeature.cs` | URP feature after pixelate |
| `Assets/Scripts/ScreenImpact/Shaders/ScreenImpactFrame.hlsl` | Distort + grade + smart recolor |
| `Assets/Scripts/ScreenImpact/Shaders/ScreenImpactFilter.shader` | Fullscreen blit Frag |
| `Assets/Scripts/ScreenImpact/Editor/ScreenImpactPresetEditor.cs` | Foldout step cards |
| `Assets/Scripts/ScreenImpact/Editor/ScreenImpactProjectSetup.cs` | Tools menu: wire feature + preset + test rig |
| `Assets/Scripts/ScreenImpact/Presets/HitImpact_BWFlash.asset` | User-authored preset (may differ from code defaults) |

**Reference:** `Assets/Vefects/Easy Impact Frames/VFX/Impact Frames/`

---

## 6. Current preset note (`HitImpact_BWFlash`)

As of this handoff the asset on disk is **not** the original 3-step black–peak–black bookend. It appears user-edited to roughly:

- Single (or primary) step: Screen Color **white**, Strength 1, **Screen Distort on**
- Duration ~1s (likely for tuning in Play Mode)
- Intensity ~4.29, Size ~0.42, Radius 4, Amount 0.01, Boost 2, Contrast 10, Desaturate 1

Code defaults / ProjectSetup still describe a classic short bookend sequence; **trust the asset + Inspector** for what the user is actually testing.

Test rig (typical):

- `ScreenImpactDirector` on Player (or dedicated host)
- `ScreenImpactTestTrigger`: Preset = HitImpact_BWFlash, Director, Impact Center = Player, Fire Key = F

---

## 7. Open issues / good next work

1. **Smart recolor vs textured PixelPass meshes** — crush/smoothstep was the last fix; user may still want harder `step()`, art-grid quantized luma, or different crush. Re-compare default cube vs PixelPass textured cube/player after any change.
2. **Distort strength vs Vefects** — Size now affects amplitude; may need further retune so Size ~0.3 matches reference without feeling too strong.
3. **AGENTS.md / core-visual rule** — may still mention Invert in grade wording; keep docs aligned with “Boost → Contrast → Desaturate + Screen Color polarity”.
4. **Preset restore** — if bookends are desired again, re-author HitImpact as black fill → white+distort peak → black fill (short durations), without Invert Target / Invert param.
5. **Shake** — explicitly out of scope (future unsnapped camera channel).
6. **Impact center** — if still high/low, use Local Offset or a chest bone; ensure grid camera is used for UV projection.

---

## 8. User preferences distilled

- Match **Vefects** fullscreen smart coloring, not object masks.
- **Screen Color must be flexible** (especially white), and drive polarity of the flash.
- **Distort must stay visible**; don’t bury it under opaque white/black lerp.
- Warp should be able to cover the **whole screen** (Radius).
- Size should be able to **soften** distortion toward the reference.
- Textured / detailed meshes should not leave **albedo blending** in the flash — aim for solid ink/paper silhouette like an untextured cube.
- Invert slider is unwanted; Screen Color does that job.

---

## 9. How to continue (checklist for next AI)

1. Read this file + `.cursor/rules/pixelpass-core-visual.mdc`.
2. Skim `ScreenImpactFrame.hlsl` and `ScreenImpactTintFlash.cs` (source of truth).
3. Open `HitImpact_BWFlash` in Unity Inspector — don’t assume old 3-step defaults.
4. Ask / verify with user: is texture crush good enough, or still bleeding?
5. Only touch PixelPass core if they ask to change the locked look.
6. Prefer editing Screen Impact sibling path under `Assets/Scripts/ScreenImpact/`.

---

## 10. Quick API reminder

```csharp
// Test / gameplay
director.Play(preset, impactCenter, impactCenterLocalOffset);

// Step fields (ScreenImpactTintFlash)
// tint, duration, strength, fadeIn/Out + curves
// screenDistort, distortIntensity, distortSize, distortRadius, distortAmount
// distortBoost, distortContrast, distortDesaturate
// (no distortInvert)
```

Fire in Play Mode: **F** on object with `ScreenImpactTestTrigger`.
