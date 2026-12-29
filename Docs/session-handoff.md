# Pixel_Pass Migration — Session Export & Machine Handoff

- **Updated** 2026-12-29 (Merged handoff across threads `b287d30d-1c71-45e8-9bac-8580a380f739` & `f8cf58d2-a6af-44b9-b7b0-2b9203125d7d`)
- **Repository:** `Pixel_Pass` (`https://github.com/RigelFrix/Pixel_Pass.git`), branch `main`
- **Source Reference Repo:** sibling folder `../RigelFrix.github.io` (Three.js Niko game prototype)
- **Unity Version:** `6000.3.10f1` (URP `17.5.0`, Cinemachine `3.1.7`, Input System `1.20.0`, Test Framework `1.7.0`)
- **Blender Version (Authoring & Audit Pipeline):** Blender `5.2.3 LTS` (`C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`)

---

## 0. Current Handoff (2026-12-29) — Two Parallel Threads + Next Architectural Step

Read `AGENTS.md`, `.agents/rules/core-memory.md`, and `.agents/rules/anim-migration-memory.md` first. This commit builds on `50ba977` on `main` and integrates work from **two concurrent sessions**:

### Thread A (`b287d30d-1c71-45e8-9bac-8580a380f739`) — Wind Move 1 v8, On-Screen Impact Shockwave Hit VFX, `[K]` 3-Hit Kick Combo, & Project Cleanup Audit

1. **Move 1 v8 — Volumetric White / Grey-White Wind Piercing Thrust (`Assets/VFX/WindMove1/`, `Assets/Scripts/VFX/WindMove1*`, `[1]` / `[Z]`):**
   - Replaced code-only wind primitives with an asset-driven URP Shuriken + Blender 5.2 pipeline (`Tools/author-wind-move1-assets.py`, `Tools/author-wind-move1-textures.py`).
   - Added 3 coherent 3D forward spline meshes (`SM_WindPath_BroadGust.fbx`, `SM_WindPath_Whitecap.fbx`, `SM_WindPath_Slipstream.fbx`, `z = -1.25 m → +9.5 m`) + `SM_WindGust_Cone.fbx`, `SM_VoronoiPlate_01..04.fbx`, and `1024×1024` flipbooks/masks.
   - Upgraded `StylizedWindParticleMesh.shader` (Mode `5` `CoherentPathStroke` with `2 Hz` vertex flutter + `GetMainLight()` cel-stepped half-Lambert & Henyey-Greenstein volumetric light scattering) and `StylizedWind2DFlipbook.shader` so the **Volumetric White / Grey-White default palette** pops cleanly on bright floors (1-click Lime-Green reference toggle preserved in `Tools → Ethereal Star → VFX → Wind Move 1 Palette`).
   - Enabled URP `DecalRendererFeature` on `Assets/Settings/PC_Renderer.asset` with `Ground Decal` Rendering Layer (`ProjectSettings/TagManager.asset`) + `_WRITE_RENDERING_LAYERS` `DepthNormals` on `StylizedCharacterLit`, `StylizedWorldLit`, and `StylizedGeoRockLit` so Voronoi corridor ground cracks project only onto floors and never paint onto characters.
   - Cleaned obsolete `WindComboShowcase` missing-script GameObject in `MovementGym.unity`. Verified via `WindMove1VfxTests.cs` + `hlsl_check.py`.

2. **9-Layer On-Screen Anime Impact Shockwave Hit VFX v2 (`Assets/VFX/ImpactShockwave/`, `Assets/Scripts/VFX/ImpactShockwave*`):**
   - Modeled after ParticleFX Studio's `Impact Shockwave` (`https://particlefx.studio/effects/impact-shockwave`): 9 staggered Shuriken layers (`PS_01_Flash`, `PS_02_HitCore`, dark `#0b0b10` `PS_03_InkEdge`, soft-tailed `PS_04_WhiteRing`, premultiplied HDR `PS_05_LeadingEdge` with built-in radial RGB spectral rim split, 28 white `PS_06_ImpactLines`, 14 dark `PS_07_InkLines`, 22 spinning `PS_08_WhiteChips`, 8 shrink-out `PS_09_Twinkles`).
   - Driven by two new HLSL shaders (`Assets/Shaders/Stylized/StylizedShockwaveRing.shader` with `fwidth()` analytical SDF Modes 0/1/2 + `StylizedShockwaveSprite.shader`) and 4 authored `512×512` PNGs (`Tools/author-impact-shockwave-textures.py`).
   - **v2 On-Screen Target-Contact Overlay:** Renders flat to the camera (`CameraBillboard`, `LateUpdate` order `260`), anchored in the struck target's local space at the exact contact point, with `_ZTest = Always`, `_DepthFade = 0`, and strictly monotonic overlay queues **`3268 → 3276`** (above characters, slashes, and `HitConfirmedSlashVfx` at `3265`) so zero torso/limb/floor clipping occurs.
   - Includes zero-GC pooling + transient URP `ChromaticAberration` Volume pulse (`0 → peak @ 0.05 s → 0 @ 0.33 s`) + optional 2-frame B&W snap (`Assets/Scripts/ScreenImpact/Presets/HitImpact_ShockwaveSnap.asset` reusing existing `ScreenImpactDirector`, enabled on Hit 3 finisher).
   - Presets under `Assets/Settings/VFX/`: `ImpactShockwave_LightHit.asset` (`0.66×`), `ImpactShockwave_MediumHit.asset` (`0.84×`), `ImpactShockwave_HeavyFinisher.asset` (`1.15×` + 2-frame B&W snap). Auto-built by `ImpactShockwaveSetupTool.cs` (`.impact-shockwave-v2`) and tested by `ImpactShockwaveVfxTests.cs`.

3. **Keyboard 3-Hit Kick Combo (`[K]`) & Target Hit Confirmation:**
   - Bound `kickComboKey = Key.K` in `CharacterLocomotionController.cs` (works and chains `LowKick → HighKick → ComboTornadoKick` even while `testLmbAnimeImpactPunch` routes `LMB` to `DekuSmashPunch`); added `[K] 3-Hit Kick` to `MovementGymHud.cs`.
   - Added physical target hit confirmation (`TryResolveAndDispatchKickHit` in `CharacterAttackController.cs`, plus `ICombatImpactReceiver`/`ICombatTarget` fallbacks in `CombatImpactTargetResolver.cs`) across `LowKick`, `HighKick`, `ComboTornadoKick` (`downwardSweep = 0.95 m`), and Sprint Tornado Kicks. Confirmed hits emit `OnAttackConfirmedHit` (`IsSmashPunch = false`, so `MeleeImpactVfxDriver` ignores them), recoil struck targets, and trigger `ImpactShockwaveHitDriver`; open-air whiffs emit `OnAttackMissed` and never trigger hit VFX.

### Thread B (`f8cf58d2-a6af-44b9-b7b0-2b9203125d7d`) — Combat Dummy Odachi Greatsword, `DoubleSpinSlash`, `ChargedPierce` Speed-Blitz, & Furrow-Bridge Fix

1. **Dedicated Odachi Greatsword (`Tools/generate-odachi-greatsword.py`):**
   - Generated `1.96 m` 2H `OdachiGreatsword.fbx`, `Weapon_OdachiGreatsword.prefab`, `OdachiGreatsword_Mat.mat`, `OdachiGreatsword_Albedo.png`, and `Assets/Settings/Combat/WeaponDef_OdachiGreatsword.asset`, wired onto `CombatDummy_XBot.prefab` (`CombatDummySetupTool.cs`, `DefaultSparringDummyConfig.asset`).
2. **Two Anime-Stylized 2H Combat Dummy Moves (`Tools/generate-combat-dummy-attacks.py`, `Tools/build-combat-dummy-anim-blend.py`, editable `.blend` files under `Art/Characters/CombatDummy/`):**
   - **`DoubleSpinSlash` (`Key.B`):** `Npc_2H_DoubleSpinSlash.fbx` with anime windup, mid-swing recharge, and multi-hit `NpcHitWindow` per-hit slash overrides.
   - **`ChargedPierce` (`Key.P`):** `Npc_2H_ChargedPierce.fbx` — 2H side-bladed coiled back-step rail-lance charge (`allowSignedDisplacement = true`) → high-speed rocket comet dash pierce with extended contact pose → ultra-low tripod skid brake → diagonal chiburi recovery (`Npc_Stance_2H_Guard.fbx` synced).
3. **Blitz VFX & Stale Skid-Mark Bug Fix:**
   - Added **`CombatSpeedLinesVfx.cs`** (full-body speed-blitz corridor lines + blade-tangent sweep lines; fixed `CS0165` unassigned `out` local vars `rBase`/`rTip`/`lBase`/`lTip`), **`BlitzGroundBreakVfx.cs`** (broken ground trench along blitz dash), and **`NpcAttackMotionBlurVfx.cs`** + `StylizedSkinnedSmear.cs` continuous/blade-tip tail smear refinements, driven by `HumanoidNpcCombatExecutor.cs` / `HumanoidNpcAnimationDriver.cs` / `HumanoidNpcBrain.cs`.
   - Fixed stale furrow-bridging bug in **`HeavyGroundSkidVfx.cs`** (`SealFurrow()` now clears `furrow.Primed = false` and `CubeDistanceAccum = 0f`, with spatial discontinuity guards `<= 2.2 * scaleFactor` / `> 4.5 * scaleFactor`) and reset `hasPrevPos` in `BlitzGroundBreakVfx.cs` so repeated casts never stretch a line back to the previous cast's skid mark. Covered by regression test in `HumanoidNpcTests.cs`.

### Next Planned Milestone (Audited & Ready for Approval on Resume)
1. **Project Cleanup (Phases 1 & 2):**
   - Delete `Assets/_Recovery/`, `Assets/TutorialInfo/`, orphaned `CombatTargetWindVfx.cs` (690 lines, 0 refs), and superseded `GeoEarthAscendVfx*` fallback.
   - Prune unused third-party demo scenes/scripts in `Assets/Kevin Iglesias/` (`HumanBasicMotionsDemo.cs` causes ~35 CS0649 warnings) and `Assets/Vefects/` while preserving referenced assets (~120+ MB savings).
   - Audit `Assets/Characters/Niko/Animations/` (`639.8 MB`, 190 files) for uncompressed/duplicate clips; archive one-off scripts in `Tools/` (`40` files).
   - Extract dev-test hotkeys (`testLmbAnimeImpactPunch`, `J`, `U`, `B`, `1`/`Z`) out of `CharacterLocomotionController` into a DevGym-only script (fixes the live **`Key.B` collision** between Niko `Backflip360` and Dummy `DoubleSpinSlash`), and group `Player`'s 8 VFX drivers under a child `Player/CombatVfxRig`.
2. **Two-Mechanic Character State (`Unarmed` ↔ `Armed / Weapon Deflect`):**
   - Introduce single-owner `CharacterCombatStanceController` driven by `CharacterEquipmentController` + centralized input router that resolves the live **`RMB` conflict** (`CameraInputHandler` orbit drag vs. `CharacterParryController` parry press).
   - **`Unarmed` State:** `LMB` 3-hit kick combo (with on-screen `ImpactShockwave` hit VFX) + `Shift` Sprint/Dodge Drive; blade deflection dormant.
   - **`Armed` State:** `LMB` 3-hit sword slash combo + post-deflect counter slash, dedicated Sekiro **Weapon Deflect** (`CharacterParryController` + `CharacterSwordPoseDriver` + `ParryDeflectionFeedbackVfx`), `Shift` sprint/emergency dodge.

### Verification Status (Before Push)
- **`powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`:** `Assembly-CSharp-check OK` (`165` files, 0 errors) and `Assembly-CSharp-Editor-check OK` (`43` files, 0 errors).
- **HLSL (`D3DCompile` vs_5_0/ps_5_0):** `StylizedShockwaveRing.shader`, `StylizedShockwaveSprite.shader`, all 4 `WindMove1` shaders, and all 3 updated `DepthNormals` stylized shaders passed (`hr=0x00000000`, 0 warnings).
- **Play Mode Eye-Checks Pending After Pull:** Focus Unity to run `ImpactShockwaveSetupTool` v2 + `WindMove1SetupTool` v8 auto-setup if needed, test **`[K]`** 3-hit kick on-screen hit shockwaves, **`[1]`/`[Z]`** Move 1 v8 volumetric white wind, and **`[B]`/`[P]`** Combat Dummy `DoubleSpinSlash` / `ChargedPierce` speed-blitz ground break (multiple casts to confirm zero skid bridging) in `MovementGym.unity`.

---

## 1. Previous handoff — Gilded Brush sword slashes

Read `AGENTS.md`, `.agents/rules/core-memory.md` and `.agents/rules/anim-migration-memory.md` first. This session started from `d82318a` on `main`. The latest work covers the player's armed combo and the sparring dummy's main swings in `Assets/Scenes/MovementGym.unity`.

### Visual target

The user wants the fast, textured gold arc and fine trailing particles from the supplied Kaela / MazeBreaker clip. Look at 0.17–0.50 s and 0.83–1.08 s if the clip is available. The cut should break into thin slivers, then leave a few moving points of light behind as the attacker recovers. Keep Classic selectable. The user explicitly requested a new particle effect for Gilded Brush. The reference and local comparison videos are outside Git.

### Where to tune the effect

- All five `Assets/Settings/VFX/SwordSlash_*.asset` presets select `SlashVariant_GildedBrush.asset`. The actor's `SwordSlashVfx.VariantOverride` wins on the next swing. Assign `SlashVariant_Classic.asset` to compare the original wind, brush, edge and tangent sparks. Clear the override to restore the preset. A preset with no variant uses Classic.
- `SwordSlashVfx` follows the character through the 0.12 s sweep, then leaves the broken rim in place through 0.32 s. The variant's `radiusScale` of 1.37 affects visual reach only. Keep hit detection and attack timing independent. `HitConfirmedSlashVfx` still owns the straight contact line at the confirmed hit point.
- `SwordSlashMeshKit` supplies the curved stroke. `StylizedSlashGildedBrush.shader` reads the packed `Assets/Textures/VFX/GildedBrush.png` map. To rebake it, run `python Tools/generate-gilded-brush.py` with NumPy and Pillow. The baked map is checked in.
- `SwordSlashFlecks` and `StylizedSlashFlecks.shader` draw a separate world-space batch. Tune `tipFlecks` (16), `breakFlecks` (40) and `fleckLingerSec` (up to 0.16 s after the arc) on the variant. The fixed vertex buffer and changing draw range prevent frozen frames as particles expire. Track these with `ActiveFleckCount`. `ActiveSparkCount` reports Classic sparks only.

### Verification and next review

Both assemblies passed `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`. All 39 `SwordSlashVfxTests` passed in Edit Mode, including 30, 60 and 120 fps lifetime checks. A 60 fps Play Mode capture in an isolated copy of Movement Gym covered `AnimeInwardSlash` and all three player swings. The first player arc ended with 36 flecks still alive. The next swing started while they faded. No Classic sparks spawned in these captures.

For a visual review, equip the Runed Cleaver in Movement Gym with **E** and chain three **LMB** attacks. Check a miss, a confirmed hit and a change of facing during recovery. The points should stay at the cut and fade independently. Compare Classic with the actor override and clear it afterward. The captured attacks used the game's own swing directions. Final visual approval against the reference is still open.

The temporary Unity copy logged an editor search indexing exception and an intermittent D3D11 error in `Hidden/PixelPass/VolumetricLight`. The slash tests and final capture completed. The archived PixelPass shaders were untouched.

---

## 2. Earlier combat and impact work (2026-12-20)

### A. Repository-Wide Ethereal Star Naming Convention & Reusability Refactor
1. **Domain-Based Namespaces & Responsibility Naming:**
   - Migrated all active scripts into domain-owned `EtherealStar.*` namespaces (`EtherealStar.Character`, `EtherealStar.Locomotion`, `EtherealStar.Combat`, `EtherealStar.Boss`, `EtherealStar.Vfx`, `EtherealStar.Lighting`, `EtherealStar.CameraRig`, `EtherealStar.ScreenImpact`, `EtherealStar.World.Island`, `EtherealStar.DevGym`, `EtherealStar.Diagnostics`).
   - Renamed reusable classes, scripts, shaders, and shared ScriptableObjects away from character/boss-specific prefixes (`CharacterLocomotionController`, `CharacterAttackController`, `ProjectileCounterController`, `MeleeImpactVfxDriver`, `CombatImpactReleaseVfx`, `HeavyGroundSkidVfx`, `KnockbackSmearVfx`/`Preset`, `FootSkidMarkVfx`, `FootDustVfx`, `SprintWindTearVfx`, `CharacterMangaMotionDeformController`, `Stylized/Ground Gouge`, `Stylized/Knockback Spiky Smear`, `Stylized/Knockback Motion Blur`, `Stylized/Character Eyes`).
   - Preserved entity identity strictly on entity-specific assets & unique mechanics (`Niko.prefab`, `NikoAnimationLibrary.asset`, `NikoWardrobeCatalog.asset`, `ColossusBoss*`, `RegentStrike`, `RegentRiftVisual`), and fixed `NikoJsonClipImporter` to write `Assets/Characters/Niko/NikoAnimationLibrary.asset` canonically.
2. **True Reusability Decoupling & YAML/GUID Hygiene:**
   - Decoupled reusable VFX and character systems from entity-specific controllers/configs via value structs (`HeavyGroundSkidSettings`, `KnockbackSmearSettings`) and `ICharacterGroundStateProvider`.
   - Moved shared presets under `Assets/Settings/` (`Assets/Settings/Locomotion/DefaultCharacterLocomotionConfig.asset`, `Assets/Settings/VFX/KnockbackSmear_SpikyStreak.asset`) with `.meta` GUIDs preserved and scene/prefab `m_EditorClassIdentifier` entries updated cleanly.

### B. Confirmed-Hit Nuke Punch, Sequence-Wide Directional Blur, Compact 3D Radial Smoke Wave & Connecting Line
1. **3-Pass Single-Blit `ScreenImpactFilter.shader` + `ScreenImpactFrame.hlsl`** (`Assets/Scripts/ScreenImpact/`):
   - **Cohesive Sequence-Wide Directional Blur:** Added 10-tap IGN-jittered punch-axis directional motion blur (`SiSampleDirectionalMotionBlur`) and 6-tap directional background streaks (`SiSampleDirectionalSceneStreak`) across Contact Snap → Impact Frames → Launch Release for all 3 modes (`AnimeVefectsHybrid`, `OriginalAnime`, `VefectsOverview`), exposed as `animeDirectionalBlurCohesion` on `ScreenImpactTintFlash` / `ScreenImpactDirector` / `ScreenImpactPreset` / `ScreenImpactPresetEditor` and tuned on all three `HitImpact_*.asset` presets.
   - **Unified Hybrid (`HitImpact_AnimeVefectsHybrid.asset`, active default in `MovementGym.unity` & `Island.unity`):**
     - **Phase 1 (`0 → ~0.135`):** Behind-character directional wedge & hollow jagged corona (`bgOnly`), sharp unobstructed Niko & Boss silhouettes, pinpoint fist contact spark, and translucent 4-way white cross flash.
     - **Beat 2A (`~0.135 → ~0.275`):** Vefects-readable warped color-inverted live 3D scene & characters (`SiInvertReadableCharacter`) framed by fracture lines and polar torn streaks with cyan tips.
     - **Beat 2B (`~0.275 → ~0.445`):** Brief stark high-contrast Black & White manga impact frame (`isBwBeat`) with 2-tone cel lighting so character poses stay readable.
     - **Beat 3 (`~0.445 → 0.685+`):** Jagged white shock-wipe back to gameplay with directional motion blur handoff into the Boss's knockback (`1.22× → 1.0×` early-launch boost in `KnockbackSmearVfx`).
   - **Live Mode Cycling & Input Routing (`MeleeImpactVfxDriver`):** `M` cycles `AnimeVefectsHybrid` → `OriginalAnime` → `VefectsOverview`; `testLmbAnimeImpactPunch` routes grounded `LMB` to `DekuSmashPunch` + active impact preset without activating the 3-hit kick combo (`J` = plain punch, `U` = Tornado Kick).
2. **Restrained Impact Smoke, Compact 3D Calligraphic Radial Wave & Directional Connecting Line (`CombatImpactReleaseVfx`, `StylizedImpactSmokeBurst.shader`, `StylizedImpactRing.shader`, `MeleeImpactVfxDriver`):**
   - Restored `Stylized/Impact Smoke Burst` to its restrained contact-centered smoke appearance (removed excessive dark/heavy smoke plumes).
   - Replaced flat billboarded radial wave with **`Stylized/Impact Ring` Mode 2**: a compact, crisp calligraphic pure-white 3D radial smoke wave rendered on a **48×16 curved 3D shell mesh** (volumetric thickness from any camera angle), oriented strictly to the **world-space hit-impact contact plane** via `ComputeImpactWavePlaneNormal` (`radialWaveStartRadius = 0.42`, `radialWaveEndRadius = 2.45`, `radialWaveDuration = 0.58`, synced in `MovementGym.unity` & `Island.unity`).
   - Added **`Stylized/Impact Ring` Mode 3 (`enableImpactConnectingLine = true`)**: a crisp, tapering pure-white/ice-blue directional connecting beam linking the exact hit contact location directly to the launched target's live travel position.
   - Strict confirmed-hit-only gating preserved via `CharacterAttackController.OnAttackConfirmedHit` / `OnAttackMissed` (missed punches never trigger Screen Impact, radial wave, connecting line, wind, or boss stagger).

### C. Colossus Boss Heavy Stagger, Continuous Ground Crater with Lifted 3D Ground Cube Slabs, & Dedicated Knockback Smear
1. **Continuous Ground Crater/Furrow + Procedural Opaque 3D Lifted-Ground Cube Models (`HeavyGroundSkidVfx`, `StylizedGroundGouge.shader`, `ColossusBossConfig`, `DefaultColossusBossConfig.asset`):**
   - Replaced separate per-foot flat ribbons with **ONE continuous stance-wide excavated ground crater/furrow** (`Stylized/Ground Gouge`, `skidMarkWidth = 1.55` scaling automatically with Boss scale to `~2.4–2.9 m`, dark churned center bed, lengthwise drag scrape grooves, fracture cracks, and jagged rim).
   - **Procedural Lifted-Ground Cube Models (`MaxLiftedCubes = 96`, 3 crisp flat-shaded 24-vertex planar cube/slab variants, zero per-frame GC):** Rendered opaque with `Stylized/World Toon Lit` (`_UseVertexColor = 1`, `ShadowCastingMode.On`, `receiveShadows = true`, full `DepthNormals` for PixelPass outlines) so top faces read as the lifted floor surface (auto-adapting tint via `SampleGroundSurfaceTint` for MovementGym concrete or Island grass) and vertical faces read as darker torn cross-section stone/soil.
   - Erupts tilted outward (`25°–46°`) along **both left and right crater sides**, around the initial crater origin, and along a curved front braking rim with a snappy pop-up burst (`0.085–0.135s`), holds solid in world space (`3.4s`), and smoothly sinks back down into the ground on fade (`2.0s`, zero ghost fade). Paired with up to 48 ballistic lifting rock shards and low ground dust.
2. **Heavy Stagger Override, Dedicated Spiky Streak Smear & One-Sided Directional Motion Blur (`ColossusBossController`, `KnockbackSmearVfx`, `Assets/Settings/VFX/KnockbackSmear_SpikyStreak.asset`):**
   - Confirmed Nuke Punch (`ForceHeavyStaggerOverride`) decisively interrupts idle, pursuit, or active swings into a frame-0 backward shock stagger (`impactPushbackDistance = 8.2m`, `staggerDuration = 1.75s`) while preserving AI recovery.
   - Dedicated `KnockbackSmear_SpikyStreak.asset` wired onto `DefaultColossusBossConfig.asset` drives Pass A (`Stylized/Knockback Motion Blur`, 10-tap IGN `_CameraOpaqueTexture` one-sided directional motion blur with depth rejection + URP stencil bit 3 + `1.22×` early-launch boost) and Pass B (`Stylized/Knockback Spiky Smear`, anchored GPU-skinned ridged 3D FBM spiky streaks + 22 fps sakuga jitter).

### D. Perfect Dodge VFX & Opt-In Counter-Spin Manga Deformation
- Perfect Dodge shockwaves remain removed; `StylizedWindRibbons` remains strictly aerial-dodge-only; `FootSkidMarkVfx` retains subtle human-shoe friction scuffs.
- `CharacterMangaMotionDeformController` remains strictly opt-in (`allowAutoLocomotionTriggers = false`), active exclusively during `ProjectileCounterController.IsSpinning`.

---

## 3. Earlier verification notes (2026-12-20)

### Already Verified (Passed)
- **`powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`:**
  - `Assembly-CSharp-check OK` (**124 files**, 0 errors, 0 new warnings)
  - `Assembly-CSharp-Editor-check OK` (**32 files**, 0 errors)
- **HLSL (`d3dcompiler_47.dll`, `-O3`, 512 KB stack):**
  - `StylizedGroundGouge.shader`: `vert [vs_4_0]` (`1.5 KB`), `frag [ps_4_0]` (`9.3 KB`) — `hr=0x00000000`, `0` warnings.
  - `StylizedImpactRing.shader` (Modes 0–3), `StylizedImpactSmokeBurst.shader`, `StylizedKnockbackSmear.shader`, `StylizedKnockbackMotionBlur.shader`, `ScreenImpactFilter.shader` / `ScreenImpactFrame.hlsl` — all `hr=0x00000000`, `0` warnings.
- **`Assets/Vefects/` hygiene:** Untouched (`git status -s Assets/Vefects` empty).
- **Unit tests updated & expanded:** `ColossusBossTests.cs` (unified single crater strip, both-side lifted 3D ground cubes, height/width bounds, clean sink & expiry + dedicated `HeavyGroundSkidVfx` standalone test), `MeleeImpactVfxTests.cs` (compact 3D radial wave, world-space impact-plane orientation, connecting line, sequence-wide directional blur cohesion), `MangaMotionDeformTests.cs`, `PerfectDodgeVfxTests.cs`.

### Checks listed in the earlier handoff
1. Open **Window → General → Test Runner → EditMode** and run `MeleeImpactVfxTests`, `ColossusBossTests`, `MangaMotionDeformTests`, `PerfectDodgeVfxTests`, `LocomotionSystemTests`, `CameraSystemTests`, and `TestMissileDroneTests`.
2. Play Mode visual pass in `Assets/Scenes/MovementGym.unity` & `Assets/Scenes/Island.unity`:
   - Land locked-on and unlocked Nuke Punches (**LMB**) on `ColossusBoss` and `TrainingDummy_Hub` (`M` cycles `AnimeVefectsHybrid` / `OriginalAnime` / `VefectsOverview`, `J` plain punch).
   - Evaluate the continuous ground crater bed + lifted 3D ground cube slabs erupting on both sides (`skidMarkWidth`, `skidBermHeight`, cube tilt/spacing/pop-up speed), the compact 3D impact-plane radial smoke wave + connecting line, and the sequence-wide directional blur handoff into the Boss's knockback.

---

## 4. Earlier milestone ideas (2026-12-20)
1. **Hit-Impact & Ground Destruction Visual Polish:** Tune lifted ground cube slab dimensions/density/tilt (`HeavyGroundSkidVfx` / `DefaultColossusBossConfig.asset`), compact 3D radial wave & connecting line balance (`MeleeImpactVfxDriver`), and Hybrid impact timing (`HitImpact_AnimeVefectsHybrid.asset`) from Play Mode eye-checks.
2. **Player Combat & Weapons:** Import remaining `punch*` clips, Xiphos + Longsword grips, arm/blade smear, `CameraImpulseFeedback.AddShake`, and wire player attack damage/HP reactions into `ColossusBossController`.
3. **Wardrobe UI & Audio Polish:** Runtime uGUI wardrobe switcher on `CharacterWardrobe`, footsteps/crater-rupture SFX, shockwave/wind ambience, and combat impact SFX.
