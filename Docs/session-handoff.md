# Pixel_Pass Migration — Session Export & Machine Handoff

- **Updated:** 2026-12-20
- **Repository:** `Pixel_Pass` (`https://github.com/RigelFrix/Pixel_Pass.git`), branch `main`
- **Source Reference Repo:** sibling folder `../RigelFrix.github.io` (Three.js Niko game prototype)
- **Unity Version:** `6000.3.10f1` (URP `17.5.0`, Cinemachine `3.1.7`, Input System `1.20.0`, Test Framework `1.7.0`)
- **Blender Version (Authoring & Audit Pipeline):** Blender `5.2.3 LTS` (`C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`)

---

## 1. Quick-Start Prompt for the Next Agent

When starting the next session or switching machines, read:

> Read `.agents/rules/core-memory.md`, `.agents/rules/anim-migration-memory.md`, `Docs/animation-direction.md`, and `Docs/session-handoff.md`. Open `Assets/Scenes/MovementGym.unity` (or `Assets/Scenes/Island.unity`), run EditMode tests (`PunchImpactVfxTests`, `ColossusBossTests`, `MangaMotionDeformTests`, `PerfectDodgeVfxTests`, `LocomotionSystemTests`, `CameraSystemTests`, `TestMissileDroneTests`), and continue from the active Nuke Punch hit-impact (`LMB` confirmed-hit test trigger, `M` cycles `AnimeVefectsHybrid` / `OriginalAnime` / `VefectsOverview`, `J` plain punch, `U` Tornado Kick) & the Boss's dedicated knockback directional motion blur + spiky streak character smear (`BossKnockback_SpikyStreakSmear.asset`).

---

## 2. Latest Local Update Summary (2026-12-20 — Where We Left Off)

### A. Confirmed-Hit Nuke Punch & 3-Style Screen Impact System (`AfterRenderingPostProcessing + 1`, Single Feature)
1. **3-Pass Single-Blit `ScreenImpactFilter.shader` + `ScreenImpactFrame.hlsl`** (`Assets/Scripts/ScreenImpact/`):
   - **Unified Hybrid (`HitImpact_AnimeVefectsHybrid.asset`, active default in `MovementGym.unity` & `Island.unity`):**
     - **Phase 1 (`0 → ~0.135`):** Directional wedge and crisp hollow jagged energy corona composite strictly **behind** Niko and the Boss (`bgOnly`) while Niko (sharp punching pose + contact-facing gold/ember rim) and the Boss (negative-film hit flash + Vefects radial streaks) stay unobstructed in front, anchored by a tight fist-sized pinpoint contact spark (`r = 0.012 → 0.032`), thin hollow shock ring, and translucent 4-way white cross flash (`beamAlong + beamCross`).
     - **Beat 2A (`~0.135 → ~0.275`):** Vefects-readable warped color-inverted live 3D scene and color-inverted 3D characters (`SiInvertReadableCharacter`, tight recoil/kinetic UVs inside solid silhouettes) framed by Original Anime fracture lines and Vefects polar torn outer silhouette streaks with cyan tip glints.
     - **Beat 2B (`~0.275 → ~0.445`, ~51 ms):** Brief stark high-contrast **Black & White** manga impact frame (`isBwBeat`, pure ink `#080A12` & pure paper `#FBFBFF`) with crisp 2-tone etched arena edges, 2-tone B&W cel lighting on Niko & Boss so poses stay readable, pure-white cracks/pin/rims, and bold B&W torn Vefects streaks.
     - **Beat 3 (`~0.445 → 0.685+`):** Jagged pure-white shock-wipe tears open from the fist back to full-color 3D gameplay with lingering Vefects radial edge scratches and clean release.
   - **Original Anime (`HitImpact_AnimePunch.asset`, `OriginalAnime`):** Pure Stage 6 Kinetic Ink Fracture preserved verbatim (`animeCharStreakWarp = 0`, `animeHybridSceneReadability = 0`).
   - **Vefects Overview (`HitImpact_VefectsOverview.asset`, `VefectsOverview`):** Dedicated Stage 7 Pass 2 (`ScreenImpactVefectsOverview`) inspired by `Assets/Vefects/Easy Impact Frames/Demo/Scene/Vefects Easy Impact Frames Overview Scene.unity` (`Assets/Vefects/` left untouched).
   - **Live Comparison & Input Routing (`NikoPunchImpactVfxDriver`):** `M` cycles live between `AnimeVefectsHybrid` → `OriginalAnime` → `VefectsOverview`; `testLmbAnimeImpactPunch` routes grounded `LMB` to `DekuSmashPunch` + active impact preset without triggering the 3-hit kick combo (`J` = plain punch, `U` = Tornado Kick; disabling toggle restores normal `LMB` kick combo).
2. **Confirmed-Hit-Only Gating, Niko Post-Impact Fall & Coordinated 3D Impact VFX:**
   - `NikoAttackController.OnAttackConfirmedHit` / `OnAttackMissed` + `CombatImpactTargetResolver` + `CombatImpactContract` (`ICombatImpactReceiver`, `ConfirmedCombatHit`, `CombatImpactDummyResponder` on `TrainingDummy_Hub`) guarantee missed punches never trigger Screen Impact, radial waves, wind, or stagger.
   - On confirmed hit, Niko holds briefly near impact (`f48..f56`) → transitions into a controlled downward fall → stationary `HardLand` collapse rather than rolling forward.
   - Coordinated world-space VFX staggered cleanly behind the Screen Impact peak: contact-centered open radial smoke burst (`PunchImpactReleaseVfx` / `Stylized/Impact Smoke Burst`), slow circular radial pressure wave (`Stylized/Impact Ring` Mode 1, `0.68s`), and 12-slot bilateral 3D pressure wind (`CombatRadialWindVfx` / `Stylized/Radial Pressure Ribbon`: forward boss barrier/peel ribbons + rear behind-Niko backblast ribbons).

### B. Colossus Boss Heavy Stagger Override, Giant Knockback, Ground Gouges, Directional Motion Blur & Dedicated Spiky Streak Smear
1. **Heavy Stagger Override & Giant Knockback (`ColossusBossController`, `ColossusBossAnimator`, `ColossusBossConfig`, `DefaultColossusBossConfig.asset`):**
   - Confirmed Nuke Punch (`ForceHeavyStaggerOverride`) decisively interrupts idle, pursuit, or active swings into a frame-0 backward shock stagger (`allowHeavyStaggerInterruptDuringSwing = true`, `impactPushbackDistance = 8.2m`, `impactPushbackDecay = 2.65`, `staggerDuration = 1.75s`) while preserving AI recovery afterward.
   - `BossGroundSkidVfx` (`Stylized/Boss Ground Gouge`) carves twin terrain trenches along both sliding feet and launches up to 48 ballistic chiseled rocks + low skid dust coupled to live knockback speed.
2. **Dedicated Boss Knockback Spiky Streak Character Smear + One-Sided Directional Motion Blur (`BossKnockbackSmearVfx`, `BossKnockbackSmearPreset`, `BossKnockback_SpikyStreakSmear.asset`, `Stylized/Boss Knockback Motion Blur`, `Stylized/Boss Knockback Speedline Smear`):**
   - Permanently saved & dedicated as `Assets/Characters/Boss/BossKnockback_SpikyStreakSmear.asset` wired onto `DefaultColossusBossConfig.asset` (reusable across future heavy bosses/enemies; zero draw calls & zero GC at rest; ~0.25–0.50 ms/frame total active across both passes on the Boss's `12,461` verts / `22` bones).
   - **Pass A — One-Sided Directional Motion Blur (`Stylized/Boss Knockback Motion Blur`, `Queue = Transparent+4`):** Reuses `_SmearCurrBoneTex` and `annotatedSkinnedMesh` with zero extra CPU bone work; stays off during frame-0 hitstop so Screen Impact silhouettes stay crisp, then gathers 10 IGN-jittered bilinear taps from URP's `_CameraOpaqueTexture` along `+knockbackDir` so the Boss's cel-shaded armor, rims, outlines, and camera-plane-projected trailing skirt (`wakePerp`) smear back toward `-knockbackDir` (where the knockback came from) while keeping the leading silhouette crisp. Protected by ortho+perspective `_CameraDepthTexture` rejection (zero ground/sky/Niko bleed) and URP user stencil bit 3 (`Ref 8`, zero limb-overlap overdraw).
   - **Pass B — Spiky Streak Character Smear (`Stylized/Boss Knockback Speedline Smear`, `Queue = Transparent+5`):** Single-pass anchored GPU-skinned character smear (`ZTest LEqual`, zero detached afterimage slices, zero separate speedline quads) borrowing `StylizedSkinnedSmear`'s 4×80 `Curr/Mid/Lag` Quadratic-Bezier bone-matrix skinning, ridged 3D multifractal spike deformation (`noiseScale=9.2`, `noisePower=2.85`, `stretch=1.48`), 3-layer `max()` spiky streak carving (65–75% open gaps), 22 fps stepped sakuga jitter, cel-matched `_BaseMap` Boss colors, charcoal ink edges, and 360° camera-facing interior protection.

### C. Perfect Dodge VFX Refinements & Opt-In Manga Motion Deformation
1. **Perfect Dodge VFX (`PerfectDodgeVfxDirector`, `StylizedWindRibbons`, `NikoSkidFootTrailVfx`):**
   - Removed Perfect Dodge shockwave modules (`PerfectDodgeSmokeBurstModule.cs` & `StylizedPerfectDodgeSmoke.shader` deleted).
   - Restricted progressive world-space silhouette wind lines (`StylizedWindRibbons`) strictly to aerial dodges (fixed mid-air Perfect Dodge recognition; never fires on grounded dodges).
   - Refined `NikoSkidFootTrailVfx` / `StylizedGroundSkidMark.shader` to subtle, readable human-shoe-scale friction scuffs with per-foot contact width/opacity variation.
2. **Opt-In Colorized Manga Motion Deformation (`NikoMangaMotionDeformController`, `MangaMotionDeformConfig`, `MangaContourEchoRenderer`, `StylizedMangaMotionDeform.hlsl`, `StylizedMangaContourEcho.shader`):**
   - Strictly opt-in (`allowAutoLocomotionTriggers = false`); currently enabled exclusively during Niko's projectile counterattack spin-and-swing (`NikoPerfectCounterController.IsSpinning`), tapering smoothly before release.

---

## 3. Verification Status at Handoff

### Already Verified (Passed)
- **`powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`:**
  - `Assembly-CSharp-check OK` (**123 files**, 0 errors, 0 warnings across touched files)
  - `Assembly-CSharp-Editor-check OK` (**32 files**, 0 errors)
- **HLSL (`d3dcompiler_47.dll`, `-O3`, 512 KB stack):**
  - `StylizedBossKnockbackMotionBlur.shader`: `VertBlur [vs_4_0]` (`8.7 KB`), `FragBlur [ps_4_0]` (`14.9 KB`) — `hr=0x00000000`, `0` warnings.
  - `StylizedBossKnockbackSmear.shader`: `VertSkinned [vs_4_0]` (`30.5 KB`), `FragSkinned [ps_4_0]` (`22.7 KB`) — `hr=0x00000000`, `0` warnings.
  - `ScreenImpactFilter.shader` / `ScreenImpactFrame.hlsl`: `Pass0_Filter [ps_4_0]` (`63.6 KB`), `Pass1_ProceduralAnime [ps_5_0]` (`114.3 KB`), `Pass2_VefectsOverview [ps_5_0]` (`47.8 KB`) — all `hr=0x00000000`, `0` warnings.
  - `StylizedCharacterDodgeSmear.shader`: `vert [vs_4_0]` (`4.7 KB`), `frag [ps_4_0]` (`12.6 KB`) — `hr=0x00000000`, `0` warnings.
  - `StylizedDodgeSpeedLine.shader`: `vert [vs_4_0]` (`0.9 KB`), `frag [ps_4_0]` (`9.3 KB`) — `hr=0x00000000`, `0` warnings.
- **`Assets/Vefects/` hygiene:** Completely untouched (`git status -s Assets/Vefects` empty).
- **Unit tests expanded:** `PunchImpactVfxTests.cs`, `ColossusBossTests.cs` (preset asset wiring + spiky smear + directional motion blur launch/taper/reset), `MangaMotionDeformTests.cs`, and `PerfectDodgeVfxTests.cs`.

### Pending in Unity Editor (First Check for Next Session)
1. Open **Window → General → Test Runner → EditMode** and run `PunchImpactVfxTests`, `ColossusBossTests`, `MangaMotionDeformTests`, `PerfectDodgeVfxTests`, `LocomotionSystemTests`, `CameraSystemTests`, and `TestMissileDroneTests`.
2. Play Mode visual pass in `Assets/Scenes/MovementGym.unity` & `Assets/Scenes/Island.unity`:
   - Land locked-on and unlocked Nuke Punches (**LMB**) on `ColossusBoss` and `TrainingDummy_Hub` (compare `AnimeVefectsHybrid` / `OriginalAnime` / `VefectsOverview` live with **`M`**, and plain punch on **`J`**).
   - Inspect Phase 1 behind-character burst + pinpoint fist spark, Beat 2A inverted readability, Beat 2B brief stark B&W punch, and the Boss's one-sided directional knockback motion blur + dedicated spiky streak character smear (`BossKnockback_SpikyStreakSmear.asset`) from multiple camera angles.

---

## 4. Next Milestones (Where to Pick Up)
1. **Hit-Impact & Knockback Visual Polish:** Tune Hybrid timing/contrast (`HitImpact_AnimeVefectsHybrid.asset`) and Boss directional motion blur / spiky smear parameters (`BossKnockback_SpikyStreakSmear.asset`) from Play Mode eye-checks, and optionally reuse `BossKnockbackSmearPreset` + `BossKnockbackSmearVfx` on future heavy enemies/bosses.
2. **Player Combat & Weapons:** Import remaining `punch*` clips, Xiphos + Longsword grips, arm/blade smear, `CameraImpulseFeedback.AddShake`, and wire player attack damage/HP reactions into `ColossusBossController`.
3. **Wardrobe UI & Audio Polish:** Runtime uGUI wardrobe switcher on `NikoWardrobe`, footsteps/skid scrape SFX, shockwave/wind ambience, and combat impact SFX.
