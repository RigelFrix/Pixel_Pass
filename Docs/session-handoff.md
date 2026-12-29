# Pixel_Pass Migration — Session Export & Machine Handoff

- **Updated** 2026-12-29
- **Repository:** `Pixel_Pass` (`https://github.com/RigelFrix/Pixel_Pass.git`), branch `main`
- **Source Reference Repo:** sibling folder `../RigelFrix.github.io` (Three.js Niko game prototype)
- **Unity Version:** `6000.3.10f1` (URP `17.5.0`, Cinemachine `3.1.7`, Input System `1.20.0`, Test Framework `1.7.0`)
- **Blender Version (Authoring & Audit Pipeline):** Blender `5.2.3 LTS` (`C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`)

---

## 1. Current handoff — Gilded Brush sword slashes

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
