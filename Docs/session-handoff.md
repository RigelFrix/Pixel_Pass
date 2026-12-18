# Pixel_Pass Migration — Session Export & Machine Handoff

- **Updated:** 2026-12-18
- **Repository:** `Pixel_Pass` (`https://github.com/RigelFrix/Pixel_Pass.git`), branch `main`
- **Source Reference Repo:** sibling folder `../RigelFrix.github.io` (Three.js Niko game prototype)
- **Unity Version:** `6000.3.10f1` (URP `17.5.0`, Cinemachine `3.1.7`, Input System `1.20.0`, Test Framework `1.7.0`)
- **Blender Version (Authoring & Audit Pipeline):** Blender `5.2.3 LTS` (`C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`)

---

## 1. Quick-Start Prompt for the Next Agent

When starting the next session or switching machines, read:

> Read `.agents/rules/core-memory.md`, `.agents/rules/anim-migration-memory.md`, `Docs/animation-direction.md`, and `Docs/session-handoff.md`. Focus Unity `6000.3.10f1` so `NikoJsonClipImporter` (`VerifiedV122`, **95 `.anim` clips**) auto-imports `Niko_PerfectCounterSlip.anim` / `Mirror`, run EditMode tests (`PerfectDodgeVfxTests`, `LocomotionSystemTests`, `CameraSystemTests`, `ColossusBossTests`, `TestMissileDroneTests`), and eye-check the refined Perfect Dash VFX (dark ground skid mark, directional smoke shockwave barrier, detached jet-wake wind lines) and two-beat interactive Aerial Perfect Counterattack in `Assets/Scenes/MovementGym.unity`.

---

## 2. Latest Local Update Summary (2026-12-18 — Where We Left Off)

### A. Perfect Dash VFX Architecture — Three Distinct, Visually Clean Systems
1. **Ground Skid Mark — Dark, Thick Contact Streak (Zero Smoke Particles)** ([NikoSkidFootTrailVfx.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/VFX/NikoSkidFootTrailVfx.cs), [StylizedGroundSkidMark.shader](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Shaders/Stylized/StylizedGroundSkidMark.shader)):
   - Replaced the previous dust-billboard skid trail with a zero-GC pooled (`10` strips × `64` points) **ground-conforming ribbon mesh** renderer (`Stylized/Ground Skid Mark`, `Offset -2, -2`, longitudinal scrape grooves, organic rough borders, dry-grain fade dissolve).
   - Wired post-IK in `NikoLocomotionController.LateUpdate()`; tracks `LeftFoot`/`LeftToeBase` and `RightFoot`/`RightToeBase` independently strictly during grounded `PerfectSkid` states (never activates on ordinary movement, non-perfect dodges, Corkscrew Evade, or aerial dodges).
   - Raycasts the actual floor beneath each contacting sliding foot (ignoring Niko's own colliders) and extrudes along the true surface normal at `surfaceOffset = 0.014 m` (no floating, no Z-fighting). Width (`0.13 m → 0.27 m`) and dark scrape intensity scale with slide speed & duration; seals with a tapered tail the frame the foot lifts or skid ends, persists for `holdDuration = 1.65 s`, then fades over `fadeDuration = 1.15 s`.
2. **Perfect Dash Smoke — Directional Smoke-and-Wind Shockwave Barrier** ([PerfectDodgeSmokeBurstModule.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/VFX/PerfectDodgeSmokeBurstModule.cs), [StylizedPerfectDodgeSmoke.shader](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Shaders/Stylized/StylizedPerfectDodgeSmoke.shader), [PerfectDodgeVfxConfig.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/VFX/PerfectDodgeVfxConfig.cs)):
   - Replaced the bulky 16-puff 360° cloud burst with a short-lived, sculpted **curved 3D crescent shockwave barrier mesh** (`20×5` pooled mesh per burst, shader `Style = 2`) that erupts once at the dash origin and surges outward along Niko's exact dash direction (`0.34 s` life, `2.15 m` surge) with a bright sunlit shock crest over a cool slate undercut before tearing apart into wind-sheared wisps.
   - Reduced accompanying billows/flecks to `5` compact forward-arc billows (`±58°`, `0.54 m`, `0.24–0.40 s`) + `4` leading wind flecks (`0.14–0.25 s`) stretched along the dash vector; directionless Perfect Dodges suppress the directional barrier wall.
   - Removed stacked redundant `NikoFootDustVfx` bursts firing on frame 0 of Perfect Dodges/Skids in `MoveDodgeController.cs` and mid-air Perfect Dash launches (`AirCorkscrewLaunch`, `AirEvadeLaunch`) in `MoveRollController.cs`.
3. **Environmental Wind Lines — Detached Jet-Like Wake** ([StylizedWindRibbons.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/VFX/StylizedWindRibbons.cs)):
   - Ambient solid-white wind lines stay purely environmental and never track Niko.
   - Added `MaxJetWakeSlots = 8` dedicated wake slots + `WakePathSample[32]` trajectory recorder: during fast grounded and aerial Perfect Dashes, new independent wind lines form strictly behind and along Niko's real curved 3D traveled path (flanking wingtip streams on fast/aerial dashes), curl gently as airflow disperses, and wipe cleanly in world space with zero transform attachment once emitted.
   - Publishes `EnvironmentalAirflowState` / `SampleAirflowVelocity` so shockwave wisps disperse coherently with the directional gust.

### B. Interactive Two-Beat Aerial Perfect Counterattack, Cursor Aim & Landing Roll
1. **Physics-Continuous Directional Drift + Bold Diagonal Swing** ([NikoPerfectCounterController.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/Combat/NikoPerfectCounterController.cs), [TestCubeMissile.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/DevGym/TestCubeMissile.cs), [Tools/export-perfect-counter-throw.py](file:///c:/Users/User/Documents/personal/Pixel_Pass/Tools/export-perfect-counter-throw.py)):
   - Eliminated magnetic projectile snapping: Stage 0 performs true real-flight flank interception (`0 m/s` speed warp) alongside the incoming projectile, smoothly coupling hand contact on the left/right flank (`LeftHand` vs `RightHand` mirrored choreography).
   - Stage 1 transfers WASD input into full-body `C¹` aerial drift while driving an accelerating `42° → 26°` diagonal orbit swing readable from the angled orthographic camera.
2. **Beat 1 — Timed `LMB` Release & Cursor Aiming When Unlocked** ([NikoPerfectCounterController.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/Combat/NikoPerfectCounterController.cs), [GameCameraController.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/Camera/GameCameraController.cs), [Tools/export-perfect-counter-slip.py](file:///c:/Users/User/Documents/personal/Pixel_Pass/Tools/export-perfect-counter-slip.py)):
   - Player must click `LMB` during the accelerating spin window (`u in [0.36, 0.84]`; early/late inputs ignored) to whip-throw the projectile.
   - **Cursor aiming when not locked on:** When manual Target Lock-On is active, throws prioritize the locked target; when unlocked, throws aim toward the mouse cursor via `GameCameraController.TryResolveCursorAimPoint` instead of auto-homing onto the shooter.
   - Missing the release window builds over-spin grip-strain tremor → `ReleaseCounterSlip` unpredictable scatter + `PerfectCounterSlip`/`Mirror` (`40f / 0.650s`) off-balance reaction.
3. **Beat 2 — Timed Post-Counterattack Landing Roll on `Shift` / `Space` / `R`** ([MoveLandingController.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/Locomotion/MoveLandingController.cs), [NikoLocomotionController.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/Locomotion/NikoLocomotionController.cs), [NikoLocoConfig.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/Locomotion/NikoLocoConfig.cs), [PerfectDodgeFollowUpHud.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/Locomotion/PerfectDodgeFollowUpHud.cs)):
   - After an aerial counterattack, pressing **`Shift`**, **`Space`**, or **`R`** within the widened timing window (`counterLandRollPreWindowSec = 0.28 s` before impact / `counterLandRollPostWindowSec = 0.18 s` post-touchdown grace) smoothly converts into a momentum-carrying directional landing roll (`0.075 s` blend); missing the window commits to `HardLand`.
   - Ordinary (non-counter) high falls automatically perform a directional falling-and-rolling recovery in the direction of movement/momentum (`MoveLandingController.StartHard`) instead of a stationary `HardLand`, while Normal/Medium falls remain unchanged.

### C. Directionless Perfect Dodge → Smooth Directional Roll Transition
- In [MoveDodgeController.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/Locomotion/MoveDodgeController.cs) & [NikoLocomotionController.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/Locomotion/NikoLocomotionController.cs): pressing `WASD` while a directionless Perfect Dodge (`PerfectDuck` / `PerfectDuckAlt` / `PerfectLimbo`) is still playing now smoothly blends out into a directional `DodgeRoll` carrying the new directional momentum instead of abruptly snapping to walking.

---

## 3. Verification Status at Handoff

### Already Verified (Passed)
- **`powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`:**
  - `Assembly-CSharp-check OK` (**111 files**, 0 errors, 0 warnings across all touched files)
  - `Assembly-CSharp-Editor-check OK` (**29 files**, 0 errors)
- **`NikoJsonClipImporter` bumped to `VerifiedV122`** (**95 native `.anim` clips** including `PerfectCounterThrow`/`Mirror` `60f` + `PerfectCounterSlip`/`Mirror` `40f`; auto-imports on Unity Editor focus).
- **Unit tests expanded** in [PerfectDodgeVfxTests.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/VFX/Editor/PerfectDodgeVfxTests.cs) (diagonal shockwave barrier surge, compact puff caps, non-trailing cleanup, detached 3D jet-wake wind ribbons, per-foot ground skid mark surface conformity, speed-scaled thickness, lift-off sealing, hold + fade) and [LocomotionSystemTests.cs](file:///c:/Users/User/Documents/personal/Pixel_Pass/Assets/Scripts/Locomotion/Editor/LocomotionSystemTests.cs) (two-beat counterattack release/slip, cursor aim vs lock-on, Shift/Space/R landing roll timing, directionless dodge → roll transition, directional high-fall roll).

### Pending in Unity Editor (First Check for Next Session)
1. Focus Unity `6000.3.10f1` so `NikoJsonClipImporter` (`VerifiedV122`) generates `Niko_PerfectCounterSlip.anim` and `Niko_PerfectCounterSlipMirror.anim` from `Assets/Characters/Niko/Data/perfect-counter-slip.json`.
2. Open **Window → General → Test Runner → EditMode** and run `PerfectDodgeVfxTests`, `LocomotionSystemTests`, `CameraSystemTests`, `ColossusBossTests`, and `TestMissileDroneTests`.
3. Eye-check in `Assets/Scenes/MovementGym.unity` (against `Dodge Drone` `[F8]` & `Gunner Bot` `[F9]`):
   - Grounded Perfect Skids (cardinal & diagonal, short & long): dark ground-hugging friction skid marks from the sliding boot(s) + short directional smoke-and-wind shockwave barrier + detached jet-wake wind lines.
   - Aerial Perfect Dashes (`LockAirCorkscrew`, `LockAirEvade`, `CounterAttacking`): directional shockwave barrier + aerial 3D jet-wake wind lines, zero ground skid marks and zero mid-air ground dust bursts.
   - Aerial Perfect Counterattack: Beat 1 timed `LMB` release (cursor-aimed unlocked / target-aimed locked) vs slip miss, and Beat 2 timed `Shift`/`Space` landing roll vs `HardLand`.

---

## 4. Next Milestones (Where to Pick Up)
1. **Play Mode Visual Tuning of Perfect Dash VFX:** Dial Inspector parameters on `NikoSkidFootTrailVfx` (`minMarkWidth`/`maxMarkWidth`, `coreColor`, `holdDuration`/`fadeDuration`), `PerfectDodgeVfxConfig.smokeBurst` (`barrierSurgeDistance`, `barrierWidth`, `barrierHeight`, `barrierOpacity`), and `StylizedWindRibbons` (`wakeEmitSpacing`, `wakeLifetime`) after Play Mode visual review.
2. **Player Combat & Weapons:** Import remaining `punch*` clips, Xiphos + Longsword grips, arm/blade smear, `ScreenImpactDirector` hitstop flashes + `CameraImpulseFeedback.AddShake`, and wire player attack damage into `ColossusBossController`.
3. **Wardrobe UI & Audio Polish:** Runtime uGUI wardrobe switcher on `NikoWardrobe`, footsteps/skid scrape SFX, shockwave/wind ambience, and combat impact SFX.
