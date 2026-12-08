# RigelFrix.github.io -> Pixel_Pass Migration Reference

On-demand technical specification reconciled from `../RigelFrix.github.io` (`CONVERSATION_EXPORT.md`, `.cursor/rules/core-memory.mdc`, `.impeccable/docs/world-reference.md`, `.impeccable/docs/3d-models.md`, and the 2026-12-04 cleanup build `v=eb249b41`). Read this before porting any Niko subsystem, asset, or animation into Unity (`Pixel_Pass`).

> **Source precedence:** When older dialogue in `../RigelFrix.github.io/.impeccable/conversation-export/2026-12-03/` disagrees with current source code in `../RigelFrix.github.io/` or this document, the current source code and latest user preferences win.

---

## 1. Source-to-Unity Ownership Map

Keep one owner per concern. Do not pile migrated locomotion, climbing, wardrobe, or combat logic into `Assets/Scripts/PlayerMotor.cs`.

| Concern | RigelFrix Source (`../RigelFrix.github.io/`) | Pixel_Pass Unity Owner | Notes |
| --- | --- | --- | --- |
| Thin gameplay orchestrator | `world.js` | `Assets/Scripts/PlayerMotor.cs` (keep thin) | Coordinates modular controllers; no subsystem dumps |
| Central locomotion tuning & state | `loco/loco-config.js` | `Assets/Scripts/Locomotion/NikoLocoConfig.cs` (ScriptableObject) + `NikoLocoState.cs` | Tunable in Inspector, serialized, no console-only tuning |
| Gait ladder & movement direction | `world-loco.js`, `loco/move-direction.js` | `Assets/Scripts/Locomotion/NikoLocomotionController.cs`, `MoveDirectionClassifier.cs` | Separates `direct-180` vs smooth `arc` |
| Sprint stop & 180° turn | `loco/move-stop.js`, `loco/move-turn180.js` | `Assets/Scripts/Locomotion/MoveStopController.cs`, `MoveTurn180Controller.cs` | Single-clock root-motion travel + yaw curves |
| Jump, coyote time & air control | `loco/move-jump.js` | `Assets/Scripts/Locomotion/MoveJumpController.cs` | Real vertical gravity; baked lift stripped; 3 stride-mirrored tiers |
| Fall & landing hierarchy | `loco/move-hard-land.js` | `Assets/Scripts/Locomotion/MoveLandingController.cs` | `normal` (`applyLandCushion` spring) vs `medium-land` vs `hard-land` |
| Forward roll | `loco/move-roll.js` | `Assets/Scripts/Locomotion/MoveRollController.cs` | Run/sprint only (`R`); committed forward momentum |
| Ledge/wall probing | `loco/climb-surface.js` | `Assets/Scripts/Locomotion/ClimbSurfaceProbe.cs` | Physics height probes, wall orientation, hanging clearance & airborne apex/reach helpers only |
| Ledge hang, low vault & recoverable climbing | `loco/move-climb.js` | `LedgeHangController.cs` (active), `LedgeVaultController.cs` (active), `ClimbTraversalController.cs` (disabled by default via `NikoLocoConfig.enableClimbing = false`) | Separated state ownership (`LedgeHanging`, `Vaulting`, `Climbing`); no runtime hand IK; hang-only by default while climbing is redesigned |
| Pose bridging, foot IK, head aim | `loco/pose-inertia.js`, `foot-ik.js`, `head-aim.js` | `Assets/Scripts/Locomotion/PoseInertiaBridge.cs`, `NikoFootIK.cs`, `NikoHeadAim.cs` | Disable foot IK during aerial/root-motion; restore poses safely around mutable bones |
| Niko body, hair, eyes, cloak spring | `world-niko.js` | `Assets/Scripts/Character/NikoRigController.cs`, `NikoCloakPhysics.cs` | 65 Mixamo bones + mutable cape spring bones; `PixelPass/Cel Character Lit` |
| Modular wardrobe & UI | `world-wardrobe.js` | `Assets/Scripts/Character/NikoWardrobe.cs` | `top`, `bottom`, `shoes`, `cape`; rebuild cloak immediately on cape disposal |
| Combat & hitboxes | `loco/move-combat.js`, `world-niko-hitboxes.js` | `Assets/Scripts/Combat/NikoCombatController.cs`, `MeleeHitbox.cs` | Flying Knee, One Punch, weapon pickups (Xiphos right hand, Longsword left hand) |
| Arm & blade smear | `world-smear.js` | `Assets/PixelPass/Runtime/PixelPassSmearEffect.cs` + `PixelPassApplyVertexEffects` | Must route through PixelPass vertex VFX hook + MPB created in `Awake` |
| Hit impact flash / hitstop | *(new in Pixel_Pass)* | `Assets/Scripts/ScreenImpact/ScreenImpactDirector.cs` | Sibling path (`AfterRenderingPostProcessing + 1`); add preset steps, never a second feature |
| Boss | `world-boss.js`, `world-boss-anim.js` | `Assets/Scripts/Combat/BossController.cs` | Deliberate heavy golem poses, committed attack headings, 2-hit Sekiro combo |
| Camera follow, orbit, cursor peek, zoom, impulse | `world-camera.js`, `world-input.js`, `world-intro.js` (shake), `world-island.js` (`seeThrough`) | `Assets/Scripts/Camera/` (`GameCameraController`, `CameraInputHandler`, `CameraZoomController`, `CameraImpulseFeedback`, `CameraOcclusionBroadcaster`) + `Assets/Settings/Camera/DefaultCameraSettings.asset` | **Migrated (Pure RigelFrix):** `45.71°` spherical orbit (`FollowTarget -> PlayerModel`), `6..18/s` follow, `keepInFrame`, move-gated & UI/orbit/touch-gated meter-capped cursor peek, `14/s` wheel & instant pinch zoom via `PixelPerfectGrid` (no auto lock-on zoom, no wall pull-in), see-through globals, unsnapped shake & landing dip. See `Docs/camera-migration-notes.md`. |
| Lock-on & empty MMB aim | `loco/lock-on.js`, `world-input.js`, `world-loco.js` (`aimAt`) | `Assets/Scripts/Camera/CameraTargeting.cs`, `CameraTargetable.cs` + `PlayerMotor.TryAimToward` | **Migrated:** `MMB` / `T` lock-on (`18 m / 18° / 0.08 / 0.2 s`), empty-MMB ground-plane character + camera aim without walking; idle retains facing. |
| World lighting, weather & grass | `world-climate.js`, `world-island.js`, `world-rain.js`, `world-rays.js` | `Assets/PixelPass/World/` & `Assets/PixelPass/Grass/` | Use PixelPass Dylearn lighting, clouds, rays, wind & grass displacement |
| Movement Gym & telemetry | `world-dev-map.js`, `loco/procedural-pose.js`, `world-play-log.js` | `Assets/Scenes/MovementGym.unity` (planned) + `Assets/Scripts/DevLog/DevLog.cs` | Reproducible ledge/drop/ramp/pad test geometry + `Logs/dev-session.log` |

---

## 2. Asset Inventory (`../RigelFrix.github.io/assets/`)

### 2.1 Character, Wardrobe & Props
- **Body:** `assets/niko/niko.glb` (1.53 MB) — 65 Mixamo deform bones (`mixamorig` stripped in runtime JSON), 5,893 verts / 5,396 tris, Tripo v6 cleaned (hand/knuckle UVs repaired), facing `+X`, left `-Z`, up `+Y`, `0..0.982` Y (~2.17–2.20 world units tall when scaled in RigelFrix).
- **Hair:** `assets/niko/hair.glb` (12 KB) — seated to `Head` bone with exact verified fit `{ scale: 1.1, x: 0.005, y: -0.02, z: 0.01 }`.
- **Eyes:** `assets/niko-eyes.png` — layered Genshin-style painted eye decals masked to the face (separate overlay/decal pass, not baked into body mesh).
- **Modular Clothes (`assets/niko/clothes/`):** Generated as welded, named, multi-object, Blender-editable GLBs by `.impeccable/tools/generate-niko-clothes.mjs` with region-aware k-NN skin weights transferred from `niko.glb`:
  - `top-adventurer.glb` (`top` slot)
  - `bottom-shorts.glb` (`bottom` slot)
  - `shoes-boots.glb` (`shoes` slot)
  - `cape-wanderer.glb` (`cape` slot) — adds `CapeAnchor` (canceling `Spine2` bind rotation) + 5×4 `Cape{c}_{k}` spring bones.
  - `niko-wardrobe-preview.glb` — combined Blender inspection assembly.
- **Weapons & Boss (`assets/models/`):**
  - `xiphos-sword.glb` (124 KB, 556 tris) — RightHand grip built from knuckle bones (`RightHandIndex1/Pinky1/Middle1/Thumb1`).
  - `longsword.glb` (101 KB) — LeftHand grip so both swords can be held simultaneously.
  - `boss.glb` (1.01 MB) — Northern Cove volcanic boss.

### 2.2 Animations: Raw FBX vs Authored JSON Distinction (Critical)
Do **not** assume every animation can simply be dragged in as an `.fbx`. Several final animations in `RigelFrix.github.io` were **trimmed or procedurally authored into Niko-space JSON** and have no raw FBX equivalent.

| Category | Source FBX in `../RigelFrix.github.io/assets/niko/` | Final Runtime JSON(s) & Authoring Script | Unity Migration Path |
| --- | --- | --- | --- |
| **Idle** | *(none — authored)* | `idle.json` (109f @ 30 fps, `3.6 s`, contrapposto loop, left hand on hip) via `author-idle.mjs` | Convert `idle.json` -> `.anim` |
| **Jog & Lock-On Strafes** | *(Mixamo / Pixel_Pass origin)* | `jog.json`, `lockon.json` (4-dir strafes; originally sourced from Pixel_Pass `.anim`s) | Reuse existing `Assets/Characters/*.anim` or convert JSON |
| **Run & Sprint** | `running.fbx`, `sprinting-v2.fbx` | `run.json` (`export-cascadeur-run.mjs`), `sprint.json` (30f @ 60 fps) | Import FBX (verify 60 fps / entry speed) or convert JSON |
| **Sprint Stop** | `sprinting-stop-v3-3.fbx` (also `v3`) | `stop.json`, `stop-mirror.json` (`export-stop.mjs`, root motion) | Import FBX + mirrored clip or convert JSON with root curves |
| **180° Turn** | `sprinting-stop-v3.fbx` (41f @ 60 fps, `0.6667 s`) | `turn-180.json` (`export-turn-180.mjs`, stripped `yawCurve` + `root` curve, `apexFrame = 25`) | Convert JSON + root/yaw curves (see `turn-180-case.md`) |
| **Jumps (3 tiers)** | `jump-idle.fbx`, `jump.fbx` | `jump-idle.json` (trimmed `f11..f49`, 39f @ 30 fps), `jump-walk.json` (authored, 29f), `jump.json` + `jump-big.json` (authored 41f equal-mechanics 50/50 variants) | Convert all 4 JSONs (plus runtime/baked stride mirrors); strip baked vertical lift |
| **Falls & Landings** | `hard-landing.fbx` | `fall-idle.json`, `fall-run.json`, `medium-land.json` (authored), `hard-land.json` (`author-hard-land.mjs`) | Convert JSONs (keep `hard-landing.fbx` archived as reference) |
| **Forward Roll** | `sprinting-forward-roll.fbx` | `roll.json` (36f @ 30 fps, `1.167 s`, run/sprint only) | Import FBX or convert JSON |
| **Climb Up & Low Vault** | `climb-up-to-settle.fbx` (trimmed `f44..f104`), `climbing-reference.fbx`, `sprint-to-wall-climb.fbx` | `climb-up.json` (`1.541 s`, 93f, upright idle settle, `bake-climb-up-to-settle.mjs`), `climb-vault.json` (`0.56 s`, 35f, `author-climb-vault.mjs`) | Convert JSONs + root/forward/toe-floor metadata (`mantleAnimScale = 1`) |
| **Hang, Grab, Wall, Shimmy** | `climbing-reference.fbx` | `climb-grab`, `climb-wall-grab`, `climb-hang`, `climb-wall`, `climb-wall-down`, `climb-wall-left`, `climb-wall-right`, `climb-shimmy-left`, `climb-shimmy-right` (`author-climb-hang-and-up.mjs`) | Convert JSONs; preserve open fingers & directional feel |
| **Combat** | Root `Flying Knee Punch Combo.fbx` | `punch-combo.json` (1.5x, LeftHand hitbox f37–40, smear f33–42), `one-punch.json` (RightHand scale squash/stretch + 1.05 m step, smear f14–22) | Convert JSONs (preserve bone scale tracks on `one-punch`) |

---

## 3. Verified Gameplay & Feel Specifications

Preserve these verified mechanics and numbers when porting to Unity:

### 3.1 Gait Ladder, Turning & Stopping
- **Speeds:** Jog `4.6 m/s` (WASD) → Run `8.5 m/s` (Shift held) → Evolved Sprint `10.5 m/s` (after `0.65 s` near run top speed).
- **Direction change (`move-direction.js`):** Distinguishes `direct-180` (`>= 120°` single-step reversal, bridging `<= 40 ms` diagonal chord skew) vs smooth `arc` steering.
- **180° Turn (`move-turn180.js`):** Triggers on `direct-180` at speed `>= 6.0` (and handles W↔S release gaps `0–140 ms` from stop-skid via `releasedFromSprint` so vertical key-release reversals never snap or stall). Preserves evolved sprint across `0.65 s` recovery (`turn180RecoveryT`).
- **Sprint Stop (`move-stop.js`):** Evolved-sprint authored stop (`stop` / `stop-mirror`), movement input locked until `inputUnlock = 27/39`.
- **Blend discipline:** Exclusive full-body weights for one-shots (`poseInertia` slerp bridge in `0.08 s`, out `0.14 s` onto phase-matched live destination clip). Soft full-body crossfade + hysteresis for jog ↔ sprint; **never** overwrite legs from another clip under blended hips.

### 3.2 Jumping, Falling & Landings
- **Real vertical physics:** Character root moves via real vertical velocity + gravity (`120 ms` coyote time). Strip baked hip lift from jump clips so there is zero double-lift or ledge snap.
- **3 Stride-Mirrored Tiers:**
  - Standing idle → `jump-idle` (vertical hop with airborne nudge)
  - Walk/jog → `jump-walk` (breezy single-leg stride-hop)
  - Run/sprint → 50/50 random `jump` or `jump-big` (must share **identical** jump height, distance, and travel curve — visual variety only). Running jump uses brief planted coil anticipation (`runWindupHoldScale: 0.72`, `runWindupMoveFactor: 0.14`, `runTakeoffBoost: 1.08`) and `f35` running rebound exit.
- **Air Control:** 2D velocity-driven steering/braking (`airVel`, `jumpAirBraked`) with rate-limited facing (no airborne yaw snaps). Run/evolved-sprint intent survives jumps (`jumpLandGraceT`) unless the player actively brakes.
- **3-Tier Fall Landing:**
  - **Normal:** No separate landing clip; uses critically-damped additive `applyLandCushion` spring + direct locomotion handoff.
  - **Medium (`medium-land`):** Controlled recovery without kneeling (thresholds: net drop `1.55`, fall distance `1.75`, impact speed `9.6`).
  - **Hard (`hard-land`):** Stronger recovery + heavier dust/impact VFX (thresholds: `2.45` / `2.55` / `11.6`).

### 3.3 Climbing, Vaulting & Collision
- **No runtime hand IK:** Disconnected after visual artifacts. Natural look comes from surface geometry fitting + authored clip/root alignment.
- **Low Vault (`climb-vault`, `0.56 s`):** For low knee/hip/waist obstacles (`dy = 0.42–1.05 m` or blocks `<= 1.08 m`); instant vault with zero downward hang yank.
- **Short-Wall Fit (critical invariant):** Full overhead hang requires `lipOffsetY ≈ 1.7335 m` below the lip. When `hit.topY - hit.baseY < lipOffsetY + 0.02`, **never** clamp a full hang above the base floor (causes hands to float above the ledge). Route straight into height/toe-clearance-matched `climb-up` instead.
- **Climb-Up (`climb-up`, `1.541 s`, `mantleAnimScale = 1`):** Uses `climb-up-to-settle.fbx` pull-up segment `f44..f104` with upright idle-compatible settle.
- **Movement-Preserving Exits:** Both `climb-up` and `vault` exit early (`norm >= 0.76`) directly into jog/run when movement input is held so Niko never flashes idle.
- **Airborne Latch & Body Height:** Gate airborne latches by ballistic apex clearance (`y + v² / 2g`) and physical lip reach so jumps that naturally clear a deck finish cleanly. Enforce full-body height (`~2.15 m`) and tighter airborne step-up (`0.26 m`).
- **Movement Gym test heights:** Include `1.10 m`, `1.35 m`, `1.60 m`, `1.70 m` (short-ledge direct climb-up), `1.90 m` (hang/shimmy pad), `2.55 m` (high wall climb), drop towers, ramps, stairs, precision pads, and low vault blocks (`0.5–1.05 m`).

### 3.4 Roll, Wardrobe, Camera, Input & Combat
- **Roll (`R`):** Strictly run/sprint only; drops when climbing (`X`/`Ctrl` also drop).
- **No Delayed Input Queues:** `jumpBufferT`, `rollBufferT`, and `mantleQueued` are disabled globally — inputs pressed during locked animations or staggers must never fire late.
- **Wardrobe Lifecycle Safety:** Equipping/stripping/replacing clothes mutates auxiliary cape bones (`CapeAnchor`, `Cape{c}_{k}`). Never assume a cached bone map stays valid across frames: store bone object identity when capturing/restoring poses, and clear/rebuild cloak physics synchronously on cape disposal before any async replacement loads.
- **Camera & Facing:**
  - Orthographic camera with right-drag yaw orbit and subtle bounded cursor peek (damped, disabled over UI / during orbit / on focus loss; `CinemachineThirdPersonTarget` already implements unsnapped damped extended look + lock-on clamping + `PixelPerfectGrid.Snap`).
  - **Idle keeps last facing direction** (never auto-rotate Niko toward camera in idle).
  - **Middle-click (MMB):** Hits an enemy → toggle lock-on; empty ground click → turn both Niko and camera behind the clicked ground-plane direction (`aimAt`) without walking (rejected during busy special moves, never queued).
- **Input Binding Reconciliation (Must Resolve During Migration):**
  - Currently in `Pixel_Pass`: `F` = `ScreenImpactTestTrigger`, `G` = `CameraTargeting` keyboard lock-on, `H` = `ScreenImpactDiagnostics`.
  - Target Niko controls: `WASD` move, `Shift` run/sprint, `Space` jump/climb, `R` roll/drop, `C` wardrobe, `F` Flying Knee, `G` One Punch, `T` lock-on, `MMB` lock-on/empty aim, `RMB drag` orbit. Move `ScreenImpactTestTrigger` to a debug key (e.g., `F7` or `K`) once combat `F` is wired.
- **Boss & Combat Intent:** Heavy golem poses with planted lower body, committed attack headings (no unlimited mid-swing homing), smooth whole-arm/blade smear active only during the strike + follow-through and cleanly reset before recovery, clear telegraphs, hit-triggered impact frames via `ScreenImpactDirector`, and future unsnapped camera shake.

---

## 4. Rejected Approaches — Do Not Repeat

1. **Speed-multiplying animations** to "make climbing/turns feel snappier" (breaks authored weight and rhythm).
2. **Re-enabling runtime climbing hand IK** (caused floating roots, frog legs, and wrist/finger twists).
3. **Forcing short walls into an overhead hang** or sinking the root into the floor to hide grip mismatch.
4. **Queuing/buffering jump, roll, mantle, or facing clicks** during locked states or staggers.
5. **Reintroducing a dedicated running-jump landing clip/state** (disrupted flow; keep `applyLandCushion`).
6. **Automatic idle camera-facing or click-to-move** on the playfield.
7. **Mixing a leg mask from one gait onto blended hips of another gait** (wrings ankles).
8. **Guessed root curves or mid-clip root yaw snaps** under planted feet, or Euler yaw stripping on pitched hips.
9. **Heavy dust/smoke on regular movement/jumps** (keep subtle; save heavy dust/streaks for medium/hard falls and combat impacts).
10. **Treating old `C:\Users\Rigel\...` paths or historical "PASS" logs as current truth** (always verify live in `Pixel_Pass`).
