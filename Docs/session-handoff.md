# Pixel_Pass Migration — Session Export & Machine Handoff

- **Updated:** 2026-12-13
- **Repository:** `Pixel_Pass` (`https://github.com/RigelFrix/Pixel_Pass.git`), branch `main`
- **Source Reference Repo:** sibling folder `../RigelFrix.github.io` (Three.js Niko game prototype)
- **Unity Version:** `6000.3.10f1` (URP `17.5.0`, Cinemachine `3.1.7`, Input System `1.20.0`, Test Framework `1.7.0`)
- **Blender Version (Authoring & Audit Pipeline):** Blender `5.2.3 LTS` (`C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`)

---

## 1. Quick-Start Prompt for the Next Agent

When starting the next session or switching machines, read:

> Read `.agents/rules/core-memory.md`, `.agents/rules/anim-migration-memory.md`, `Docs/animation-direction.md`, and `Docs/session-handoff.md`. Let Unity auto-reimport `NikoJsonClipImporter` (`VerifiedV91`, **82 `.anim` clips**) and `TestGunnerRobotSetupTool`, verify the full Lock-On **Dodge Drive** combat dodge/branching loop in `Assets/Scenes/MovementGym.unity` (against `TestGunnerRobot` and `ColossusBoss`), run EditMode tests (`LocomotionSystemTests`, `ColossusBossTests`, `TestMissileDroneTests`), and continue expanding combat dodges/follow-ups or Player Combat & Weapons.

---

## 2. Latest Local Update Summary (2026-12-13 — Where We Left Off)

### A. Lock-On Target Strafing, Dedicated Speeds & No Arc/Evolved Drift
- **8-Dir Lock-On Strafe Suite (`Tools/export-lockon-strafe.py`, `Tools/export-lockon-idle.py`):**
  - Imported and stylized `LockIdle` (`121f / 2.000s`, orthodox guard), 8-way Jog strafes (`LockJogB/L/R/FL/FR/BL/BR`), and Run strafes (`LockRunF/B/L/R`) with live 3D head tracking toward the locked target (`NikoHeadAim`, automatically yielding to 0 during active dodges/specials).
  - Distinct Lock-On speeds (`lockJogSpeed = 3.85`, `lockRunSpeed = 6.6`, side `0.94×`, back `0.84×`); Evolved Sprint and Arc Steering (`MoveDirectionClassifier.IsArcTurnEligible`) are completely disabled while locked on.
- **Rebound `ScreenImpactTestTrigger`** from `F` → `G` so `F` is cleanly dedicated to Lock-On defense/dodging.

### B. Complete Lock-On "Dodge Drive" Combat Dodge & Branching System (`MoveDodgeController.cs`, `MoveRollController.cs`, `NikoLocomotionController.cs`, `IDodgeableThreat.cs`, `PerfectDodgeFollowUpHud.cs`)
1. **Grounded `F` (Parry-Timed Perfect Dodge vs. Standard Block):**
   - **Neutral `F` at perfect timing** → Randomly selects (and alternates on chained Hit 1 → Hit 2) among 3 Cascadeur-authored Perfect Dodges (`Tools/export-dodge-lean-back.py`, all `79f / 1.300s`, `cancelFrame = 10` = source f0..5 snap with overwritable recovery tail):
     - `DodgeDuck` / `Mirror` (`SourceFBX/dodge-lean-front.fbx`)
     - `DodgeDuckAlt` / `Mirror` (`SourceFBX/dodge-lean-front-one-hand-down.fbx`)
     - `DodgeLimbo` / `Mirror` (`SourceFBX/dodge-lean-back.fbx`)
   - **Directional `WASD + F` at perfect timing** → Randomly selects **50/50** (and alternates on chained Hit 1 → Hit 2) between:
     - **Perfect Skid** (`DodgeSkid` / `Mirror`, low one-hand-down directional skid; pure backward `S+F` rotates pelvis sideways `82°` and eases smoothly back to `0°` on stand-up).
     - **Perfect Step** (`NikoDodgeMode.DirectionalStep`, upgraded into a full Perfect Dodge with frame-0 i-frames, whiff notification, and Dodge Drive unlock using 4-way target-facing clips `DodgeStep`/`Mirror`, `DodgeStepBack` + diagonal pelvis yaw, `DodgeStepFwd`/`Mirror`).
   - **Any `F` (neutral OR directional) outside perfect timing** → Resolves strictly to **Standard `BlockCenter`** (`36f / 0.5833s`, `Tools/export-block-and-step.py`). Non-perfect directional step dashes are disabled.
2. **Dodge Drive Meter (`PerfectDodgeFollowUpHud.cs`):**
   - Landing any Perfect Dodge opens a minimal flat `220×28 px` **`DODGE DRIVE`** bar (`1.45s` window) unlocking airborne Jump Dodges on `Space`.
3. **Lock-On `Space` (Jump Dodges Unlocked & Perfect Timing vs. Normal Actions):**
   - **While Dodge Drive is unlocked AND fresh incoming threat is in perfect timing:**
     - **Neutral `Space` (no direction)** → Reworked **Stylized Backflip Perfect Jump Dodge** (`NikoClipId.LockPerfectJump`, `Tools/export-lock-perfect-jump.py` retargeting `SourceFBX/perfect-jump-backflip.fbx` frames `9–65` → `lock-perfect-jump.json`, `52f / 0.8500s @ 60fps`, `lastFrame = 51`, `cancelFrame = 37`): snappy coil → explosive sky-arch (`~2.27m` hips) → exaggerated asymmetric V-scissors inverted apex with sweeping wing-arms → proud upright-chest martial landing catch (`f32`) → `LockIdle`.
     - **Directional `WASD + Space`** → **Stylized Directional Front Twist Flip** (`NikoClipId.LockDiveTwistFlip`, `Tools/export-lock-dive-twist-flip.py` from `SourceFBX/front-twist-flip.fbx` f17–51 → `lock-dive-twist-flip.json`, `54f / 0.8833s @ 60fps`, `cancelFrame = 39`, `3.77m` directional travel).
   - **Outside perfect timing (or before unlocking Dodge Drive):**
     - **Neutral `Space`** → Regular free-aim vertical jump (`JumpIdle`).
     - **Directional `WASD + Space`** → Standard directional Lock-On combat roll (`NikoClipId.Roll`).
4. **Mid-Air Front Twist Flip Two-Way Perfect Dodge Branches (`norm 0.08..0.85` on fresh incoming threat):**
   - **Press `Space` → 3-Phase Spliced High-Launch Acrobatic Corkscrew Drill** (`Tools/export-lock-air-corkscrew.py` spliced from `backflip-360.json` `f24.5..f52.5`):
     1. **`LockAirCorkscrewStart`** (`lock-air-corkscrew-start.json`, `14f / 0.2167s`): Ball pose → snaps straight into corkscrew during explosive skyward launch (`corkscrewLaunchVelY = 16.5 m/s` under real world **`fallGravity = 28.0 m/s²`** & `terminalVel = -18.0 m/s` — shoots ~5.7m+ sky-high and drops with full crisp weight, zero floatiness!).
     2. **`LockAirCorkscrew`** (`lock-air-corkscrew.json`, `13f / 0.2000s`, `loop: true`): Blazing-fast `5.0 rev/s` (`~30°/frame`) symmetric X-wrap chest-tuck acrobatic spin looping **indefinitely** while airborne until kinematic time-to-impact (`tti <= 0.2333s`, terminal-velocity-aware).
     3. **`LockAirCorkscrewLand`** (`lock-air-corkscrew-land.json`, `35f / 0.5667s`, `touchdownFrame = 14`, `cancelFrame = 23`): Mid-air star open-out & leg whip down → exact floor-glued landing crouch (`f14..f20`) → athletic rebound with early cancel past `f23`.
   - **Press `F` → Directional Perfect Dodge Dive-In Roll** (`NikoClipId.LockDiveRoll`, `64f / 1.050s`, `Tools/export-lock-dive-roll.py`): Smooth linear `0.10s` `PoseInertia` blend from mid-air Flip Twist down into the dive-in shoulder roll with optional directional redirect, immediate frame-0 evade i-frames, threat whiff notification, and Dodge Drive refresh (can rebound back into Twist Flip on another fresh timed `Space`).

### C. Dev Gym Dodge-Testing Targets & Colossus Giant-Boss Polish
- **Continuous-Fire Heavy Gunner Robot (`TestGunnerRobot.cs`, `TestGunnerRobotSetupTool.cs`, `MovementGymBuilder.cs`, `MovementGymHud.cs`):**
  - Grounded ~3.3m mecha with ~4.6m cannon at `(48, 0, -34)` (`Gunner Bot` warp at `(62, 0, -20)`), `[F9]` toggle, firing continuous fast medium cube bullets (`42 m/s`, `0.65m`, `burstSpacing = 0.48s`, `continuousFire = true` — no cooldown pause between bursts), implementing `IDodgeableThreat` per in-flight bullet (`perfectDodgeLeadSec = 0.26s`).
- **Colossal Titan Cube Drone (`TestMissileDrone.cs`, `TestCubeMissile.cs`, `TestMissileDroneSetupTool.cs`):**
  - Giant drone hurling fast plain `2.15m` cubes (`38 m/s`, `[F8]` toggle) on SE Open Flat Motion Pad.
- **Giant Colossus Boss Tuning (`ColossusBossConfig.cs`, `DefaultColossusBossConfig.asset`, `ColossusBossController.cs`):**
  - Elden-Ring giant attack commitment (freezes root locomotion & slows turn rate during giant swings) with tuned faster swing cadence (`giantAttackSpeedScale = 1.05`, `punchDuration = 2.35`, `swingSpeedMultiplier = 1.32`) and full `IDodgeableThreat` integration.
- **Other Assets:**
  - `Art/Niko/Niko_Cascadeur.fbx` (`Tools/export-niko-for-cascadeur.py`): clean body-only Cascadeur export without hair mesh.
  - `ComboTornadoKick` landing updated from user's custom `SourceFBX/landing pose.fbx` with dramatic 6-beat transition & open hands.
  - `Key.B` stunt test key wired for `Niko_Backflip360`.

---

## 3. Verification Status at Handoff

### Already Verified (Passed)
- **`powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`:**
  - `Assembly-CSharp-check OK` (**96 files**, 0 errors)
  - `Assembly-CSharp-Editor-check OK` (**28 files**, 0 errors)
- **`NikoJsonClipImporter` bumped to `VerifiedV91` (**82 native `.anim` clips**; auto-imports on Unity Editor focus).**
- **Blender 5.2 6-camera visual audits passed** for all new/reworked clips:
  - 3-phase spliced Corkscrew (`lock-air-corkscrew-start.json` `14f`, `lock-air-corkscrew.json` `13f / 0.20s` loop, `lock-air-corkscrew-land.json` `35f` max step `<= 24.1°`).
  - Reworked Backflip Neutral Perfect Jump (`lock-perfect-jump.json` `52f / 0.85s`, asymmetric split-whip inverted apex, proud upright landing catch).
  - Front Twist Flip (`lock-dive-twist-flip.json` `54f`), Dive-In Roll (`lock-dive-roll.json` `64f`), Perfect Skid (`dodge-skid.json` `79f`), Cascadeur Perfect Dodges (`dodge-duck/alt/limbo`), Cascadeur Steps (`dodge-step/back/fwd`), `block-center.json`, 8-dir Lock-On strafes, and `lock-idle.json`.

### Pending in Unity Editor (First Check for Next Session)
1. Focus Unity `6000.3.10f1` so `NikoJsonClipImporter` (`VerifiedV91`, **82 clips**) regenerates `Niko_LockAirCorkscrewStart.anim`, `Niko_LockAirCorkscrew.anim` (`loop: true`), `Niko_LockAirCorkscrewLand.anim`, and reworked `Niko_LockPerfectJump.anim`.
2. Open **Window → General → Test Runner → EditMode** and run `LocomotionSystemTests`, `ColossusBossTests`, `TestMissileDroneTests`, `CameraSystemTests`, `LightingSystemTests`.
3. Open `Assets/Scenes/MovementGym.unity`, warp to **`Gunner Bot`** and **`Boss Ring`**, lock on (`MMB`/`T`), and verify Play Mode feel of:
   - Neutral `F` (Duck / DuckAlt / Limbo) & Directional `WASD + F` (50/50 randomized Perfect Skid / Perfect Step) + mistimed `F` → `CenterBlock`.
   - Dodge Drive unlocked `Space`: neutral Backflip Perfect Jump, directional Front Twist Flip.
   - Mid-Twist-Flip branches on fresh bullet/swing: **`Space`** → high-launch 3-phase fast Corkscrew (`0.20s/rev` under full `28 m/s²` gravity, indefinite loop until ground open-out + crouch) and **`F`** → Dive-In Roll Perfect Dodge.

---

## 4. Next Milestones (Where to Pick Up)
1. **Play Mode Tuning of the Dodge Drive Combat Loop:** Tune timing/feel of the reworked Backflip Perfect Jump, high-launch 3-phase Corkscrew (`corkscrewLaunchVelY`, `corkscrewGlideSpeed`), and Twist Flip → `[F]` Dive-In Roll / `[Space]` Corkscrew branches based on Play Mode testing against `TestGunnerRobot` & `ColossusBoss`.
2. **Additional Dodge Drive Follow-Ups / Counterattacks:** Expand offensive counterattacks or aerial follow-ups out of Dodge Drive / Corkscrew / Dive-Roll, or continue migrating **Player Combat & Weapons** (remaining punch clips, Xiphos + Longsword grips, `ScreenImpactDirector` hitstop flashes, player attack damage into `ColossusBossController`).
3. **Wardrobe UI & Audio Polish:** Runtime uGUI wardrobe switcher on `NikoWardrobe`, footsteps, wind/rain ambience, and combat impact SFX.
