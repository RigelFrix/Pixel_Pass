# Pixel_Pass Migration — Session Export & Machine Handoff

- **Updated:** 2026-12-11
- **Repository:** `Pixel_Pass` (`https://github.com/RigelFrix/Pixel_Pass.git`), branch `main`
- **Source Reference Repo:** sibling folder `../RigelFrix.github.io` (Three.js Niko game prototype)
- **Unity Version:** `6000.3.10f1` (URP `17.5.0`, Cinemachine `3.1.7`, Input System `1.20.0`, Test Framework `1.7.0`)
- **Blender Version (Authoring & Audit Pipeline):** Blender `5.2.3 LTS` (`C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`)

---

## 1. Quick-Start Prompt for the Next Machine

When you open this repository on a new machine, point your AI agent to this file or paste:

> Read `.agents/rules/core-memory.md`, `.agents/rules/anim-migration-memory.md`, `Docs/animation-direction.md`, `Docs/character-blend-context.md`, and `Docs/session-handoff.md`. Let Unity auto-reimport `VerifiedV56` (52 `.anim` clips) and refined `Niko_Body.fbx`, verify `Assets/Scenes/MovementGym.unity` and `Assets/Scenes/Island.unity` in Play Mode, run EditMode tests (`LocomotionSystemTests`), and continue the migration from `../RigelFrix.github.io` (next milestone: Player Combat & Weapons).

### Latest Local Update Summary (2026-12-11 — Where We Left Off)

1. **3-Hit LMB Combat Kick Combo (`Tools/export-kick-combo.py`, `NikoAttackController.cs`, `NikoAnimationLibrary.cs` — `AttackTestBallPreview` removed):**
   - All 3 combo clips share **exact `0.0000°` seams** (`Idle[f00] → LowKick[f00]`, `LowKick[f32] → HighKick[f00]`, `HighKick[f36] → ComboTornadoKick[f00]`, and all 3 idle exits back to `Idle[f00]`), **`0.00 mm` planted-foot slide**, and two-outcome branching at each stage (continuing LMB chains directly at `chainTime` skipping idle recovery; stopping plays the dedicated grounded idle recovery; clicking deep in idle settle restarts Hit 1 immediately).
   - **Hit 1 — Cubic-SO(3)-Fluid Grounded Low Kick (`Assets/Characters/Niko/Data/low-kick.json` → `Niko_LowKick.anim`, `58f / 0.9500s @ 60fps`):**
     - Directly retargeted from archived `Assets/Characters/Niko/SourceFBX/low kick.fbx` via **C1 monotonic Fritsch-Carlson cubic Hermite interpolation on SO(3)** (`eval_quat_cubic`, eliminating 30 Hz `LINEAR` Euler stair-stepping), with calm `f00..f10` opening arm sweep (no elbow yo-yo), fast razor-straight impact (`contact=f16 / 0.267s`, `Y = 0.75 m`, `Z = +1.10 m`), dense 11-frame leg retraction (`f21..f32`) into dual-foot orthodox plant (`chain=f32 / 0.533s`), freeze-free grounded recovery (`f32..f57`), `0.00 mm` planted-foot slide, `3.84 mm` max float, and `1.00` runtime support-leg scale.
   - **Hit 2 — Authentic Mixamo High Kick + Clean `m37+` Recovery (`Assets/Characters/Niko/Data/high-kick.json` → `Niko_HighKick.anim`, `57f / 0.9333s @ 60fps`):**
     - Directly retargeted from archived `Assets/Characters/Niko/SourceFBX/high kick spin.fbx` (`high kick (2).fbx`) via `eval_quat_cubic`, **preserving 100% of the reference kick, slash, 180° CCW back-spin, and spin-catch through exact Mixamo frame 37 (`m08..m37` mapped to `f00..f28`)**, with calm `f00..f09` opening arm sweep and razor-straight head-height impact (`contact=f16 / 0.267s`, `Y = 1.72 m`, `Z = +1.01 m`).
     - **Rebuilt ONLY the recovery from Mixamo frame 37 onwards (`f28..f56`):** Locks the lead Left ball-of-foot (`0.00 mm` slide, eliminating Mixamo's 14 cm scuff) while Niko rises upright and takes **one crisp, deliberate Right-foot rear step** (`5.0 cm` turf clearance) planting solidly at `chain=f36 / 0.600s` into upright orthodox guard, followed by a freeze-free grounded settle into `idle.json[f00]` (`f36..f56`) with no extra second foot hop.
   - **Hit 3 — Aerial Combo Tornado Kick Finisher + Stylized Superhero Landing (`Assets/Characters/Niko/Data/combo-tornado-kick.json` → `Niko_ComboTornadoKick.anim`, `82f / 1.3500s @ 60fps`):**
     - Chains seamlessly (`0.0000°`) from `HighKick[f36]` into low tiger-crouch CCW pivot (`pivot=f06`), vertical launch (`takeoff=f18`), devastating overhead-forward CCW tornado volley (`contact=f29 / 0.483s`, `Y = 2.14 m`, `Z = +0.85 m`, `68 ms` hitstop), unbroken CCW follow-through (`f37`), and lands (`land=f47`) into a Mixamo-retargeted `Assets/Characters/Niko/SourceFBX/stylish flip landing.fbx` (`m35.5..m62.0`) stylized 4-point superhero crouch enhanced with wider `±18°` knee flare, fierce `+64°` upward brow-glare, crease-free widely splayed 5-finger floor-plant hands pressing at `Z = 0.031–0.050 m`, dual-foot floor lock (`0.006 m`), `1.00` grounded landing scales, and athletic push-off rise into `0.0000°` `idle.json[f00]`.
   - **Archived Reference FBXs on Disk (`Assets/Characters/Niko/SourceFBX/` + `Art/Reference/`):**
     - `low kick.fbx`, `high kick.fbx`, `high kick spin.fbx`, `standing jump landing.fbx`, `stylish flip landing.fbx`, `Jump From Wall.fbx`, and `Art/Reference/FlyingKneePunchCombo_Ref.fbx` are all committed in-repo so `Tools/export-kick-combo.py` and `Tools/export-deku-smash-punch.py` run deterministically on any machine with zero external Downloads dependencies.

2. **Refined `Niko_Body` 3D Deformation Model (`Art/Niko/Niko_Source.blend`, `Tools/refine-niko-body.py`, `Tools/export-niko-from-blend.py` → `Assets/Characters/Niko/Models/Niko_Body.fbx`):**
   - Replaced the old faceted 97%-triangulated `Niko_Body` (`2,311v / 4,494p`, 6-vert wrists, sagged armholes, 171 >4-inf verts, 122 cross-side bleed verts) with clean, human-editable all-quad deformation topology (`1,998v / 3,066p`, `0` holes/non-manifold/ngons, `0.000000 m` X-symmetry): 20-col torso welded 1:1 to preserved 20-vert neck cap (`Z >= 0.775`), concentric deltoid loops centered on `LeftArm/RightArm` (`Z = 0.721`), 12-sided arms with 3-ring elbows & 12-vert 3-ring wrists welded 1:1 to preserved 5-finger hands, 2-quad crotch bridge + diagonal hip-flexion loops + crisp shorts cuff, and 12-sided legs with 3-ring knees & 2-ring ankles welded 1:1 to preserved 5-toe feet.
   - Preserved untouched original as `00_Reference_Original / Niko_Body_PreRefinement_Backup` (hidden/locked).
   - Symmetric Unity-4-bone-LBS skin weights (`0` unweighted, `0` >4-inf `MaxInf=4`, `0` cross-side bleed, smooth cosine joint falloffs), streak-free skin & charcoal shorts UVs, and smooth cylindrical neck normals. Round-trip verified in `Niko_Body.fbx` (`65` Mixamo deform bones, `Z=[0.0000, 2.1136]`, `Niko_Head` `828v` + `15` BlendShapes untouched).

3. **Fluid 84-Frame Diagonal Downward `DekuSmashPunch` (`Key.J`, `Tools/export-deku-smash-punch.py` → `Assets/Characters/Niko/Data/deku-smash-punch.json`, `NikoAttackController.cs`):**
   - Updated wind-up & charge choreography evaluated on the refined `Niko_Body.fbx` (`84` frames / `1.3833s` @ `60fps`): deep wide-knee 4-point spider crouch with floor-braced splayed hands (`f11`) → explosive straight-leg catapult takeoff (`f18`) → aerial surge & brief chest gather (`f24`) → open-claw Left target-sighting reach (`f30`) → high-cocked twisted bow-back (`f35`) → wide `-1.06 m` rear-extended power charge apex (`f40`) → staggered overlapping detonation (hips/legs lead `f41–f42`, left hikite `f42–f45`, spine `+1.6f/+3.2f`, head `+1.5f`, right arm rubber-band drag into blistering diagonal downward arc `f43–f48`) → heavy `-30° → -36°` diagonal downward Meteor Smash contact (`f48`, zero-twist palm-down clenched boxing fist, `contactLocalOffset = (0.0313, 1.2042, 1.0098)`, `72ms` hitstop, `0.56×→1.32×` surge, tight `RightArm` Bezier smear) → staggered recoil (`f48–f56`) → quadratic `t²` velocity-matched continuous forward-dive carry (`f56–f83`, `land=f74`, `7.46 m/s`, `0.056°` seam straight into `FlipKickRecovery f00` or `FallRun`).

4. **Dual 50/50 Randomized Grounded & Mid-Air Tornado Kicks (`Key.K`, `Tools/export-running-flip-kick.py`, `NikoAttackController.cs`):**
   - Grounded (`68` frames / `1.117s`, `GroundedTornadoKick` realistic symmetric-base `contactLocalOffset=(-0.22, 2.12, 0.91)` + `GroundedTornadoKickAlt` low tiger-crouch `contactLocalOffset=(-0.29, 2.05, 0.85)`) and Mid-Air (`45` frames / `0.733s`, `RunningFlipKick` realistic symmetric-base + `RunningFlipKickAlt` aerial bow-draw), all sharing identical phase beats and flowing seamlessly (`0.056°` seam) into the locked `FlipKickRecovery` (`46f / 0.750s`) stagger.

5. **Stylized Anime Animation Direction, Skills & Ortho Camera Audit Tool (`Docs/animation-direction.md`, `Tools/niko_anim_camera_preview.py`, `.agents/skills/unity-niko-animation/SKILL.md`, `.agents/skills/blender-mcp-humanoid-animation/SKILL.md`):**
   - Canonized **Believable Mechanics, Exaggerated Expression — Gameplay-Camera-First Choreography** (`45.71°` ortho camera primary evaluation, purposeful whole-body roles, zero flapping arms, restrained solid-body Squash & Stretch `[0.90, 1.13]` with `1.00` grounded support-leg lock, C1 cubic SO(3) quaternion upsampling for 30 fps Mixamo mocap).
   - Built reusable headless Blender 6-angle camera audit renderer (`Tools/niko_anim_camera_preview.py --clip <json> --out <png> --frames ... --audit-all`) outputting `game_front45`, `game_rear45`, `game_side90`, `anat_side`, `anat_front`, `hero_3q` + per-frame foot height, elbow/knee angles, and `MaxStepDeg` tables.

6. **Unity Sync, Importer & Tests (`NikoJsonClipImporter.cs` `VerifiedV56`, `NikoAnimationLibrary.cs`, `LocomotionSystemTests.cs`):**
   - Bumped `NikoJsonClipImporter` to **`VerifiedV56`** wiring **52 native `.anim` clips** (27 loco + 16 climb/ledge + 9 combat: `LowKick`, `HighKick`, `ComboTornadoKick`, `GroundedTornadoKick`/`Alt`, `RunningFlipKick`/`Alt`, `FlipKickRecovery`, `DekuSmashPunch`), with automatic local JSON timestamp freshness detection (`IsLibraryNewerThanLocalJsonData`) so refocusing Unity automatically reimports any updated `Assets/Characters/Niko/Data/*.json`.
   - Expanded `LocomotionSystemTests.cs` with full 3-hit LMB combo chaining, stopping/idle-recovery, late-chain restart, and solid-body squash-stretch bounds tests.
   - Verified clean compilation (`Tools\compile-check.ps1`: `Assembly-CSharp` 90 files + `Assembly-CSharp-Editor` 25 files, **0 errors**).

### Machine Transfer Checklist
1. **Pull latest `main`:** All changes above are committed and pushed to `origin/main`.
2. **Keep sibling reference repo alongside `Pixel_Pass`:** Clone/update `../RigelFrix.github.io` next to `Pixel_Pass` so future combat/weapon/audio milestones can read source files directly.
3. **Open in Unity `6000.3.10f1`:**
   - Let Unity finish reimporting `Niko_Body.fbx` and auto-running `NikoJsonClipImporter` (`VerifiedV56`, **52 `.anim` clips**) + `RigelFrixSetupTool` checks.
   - Open `Assets/Scenes/MovementGym.unity` (movement/combat/boss test arena) or `Assets/Scenes/Island.unity` (main playable floating island).
   - No manual scene rebuild is required — all materials, prefabs, scenes, Volume profile, URP asset, and lighting presets are synced on disk.

---

## 2. Standing Architectural & Workflow Rules

Locked into `.agents/rules/core-memory.md` (single canonical core memory):

- **Developer-first, human-editable Unity architecture:** Native scenes, prefabs, ScriptableObjects, `.shader`/`.mat` assets, Inspector-exposed parameters, modular C# scripts — no AI-only opaque workflows or portfolio web glue.
- **Active visual pipeline:** Normal (non-pixelated) RigelFrix stylized pipeline (`Assets/Shaders/Stylized/`, 4× MSAA, URP Neutral tonemapping). Original PixelPass pixel-art assets remain **safely archived** under `Assets/PixelPass/` and `Assets/Settings/PixelPass_Archive/` — **never delete** them.
- **Mandatory C# verification after every script edit:**
  ```powershell
  powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1
  ```
  (Uses Windows PowerShell 5.1 — chain commands with `;`, never `&&`. Do not launch batchmode Unity while the Editor is open.)
- **Play Mode telemetry:** Enable **Tools → Dev Log → Enabled** and read `Logs/dev-session.log` instead of asking for Console pastebacks.
- **Core memory hygiene:** Patch `.agents/rules/core-memory.md` in-place only for lasting architectural changes; do not modify handoff `.md` files unless explicitly requested.

---

## 3. Complete Inventory of Migrated & Verified Systems

### A. Camera System (`Assets/Scripts/Camera/`, `Assets/Settings/Camera/`)
- Pure RigelFrix `CameraRig` (`GameCameraController`, `CameraOrbitMath`, `CameraInputHandler`, `CameraZoomController`, `CameraImpulseFeedback`, `CameraOcclusionBroadcaster`, `CameraTargeting`, `CameraTargetable`).
- `45.71°` pitch, `225°` initial yaw, `16 m` follow distance, `7.75` ortho size, normalized InputSystem scroll wheel zoom (`0.7×–1.7×` @ `14/s`), move-gated cursor peek, `MMB`/`T` lock-on + empty `MMB` aim, chest see-through occlusion broadcaster.
- Dedicated presets: `DefaultCameraSettings.asset`, `Assets/Island/IslandCameraSettings.asset`, `Assets/DevGym/MovementGymCameraSettings.asset`.
- Unit tests: `Assets/Scripts/Camera/Editor/CameraSystemTests.cs`.

### B. Niko Character, BaseFemale, Wardrobe, Cloak & Genshin Cel Shader (`Art/`, `Assets/Characters/`, `Assets/Scripts/Character/`, `Assets/Shaders/Stylized/StylizedCharacterLit.shader`)
- **Authoritative Blender Sources & Context:** Committed directly in `Art/Niko/Niko_Source.blend` and `Art/Characters/BaseFemale_Source.blend`, documented in `Docs/character-blend-context.md` and `.agents/skills/blender-cel-character/SKILL.md`.
- **Niko (`Tools/refine-niko-body.py` + `Tools/export-niko-from-blend.py` → `Niko_Body.fbx`):** 65 Mixamo deform bones, `2.1136 m`, soles at `Z=0`, refined all-quad `Niko_Body` (`1,998v / 3,066p`, `0.000000 m` X-symmetry, `MaxInf=4`, `0` cross-side bleed, recoverable `Niko_Body_PreRefinement_Backup` in `00_Reference_Original`) + `Niko_Head` (`828v / 762f`, `0.000°` continuous per-vertex cel normals, masculine crescent upper eyelashes + soft peach-brown fold, shortened artifact-free anime nose, `0`-bleed recessed sclera, `15` BlendShapes, `0`-leak `'Color'` outline alpha mask). Unified anime peach skin (`RGB 252, 200, 175`) across `Body_low-poly-humanoid-v5-clean-texture.jpg` and `Niko_Face_Albedo.png` Col-0, plus `_IsFace = 1` shader parity on both `Niko_Body.mat` and `Niko_Face.mat`.
- **BaseFemale & Miorine (`Tools/export-basefemale-to-unity.py` → `BaseFemale.fbx`):** `1.521 m` standalone editable base female (`BaseFemale_Head` + `BaseFemale_Body` + 170-bone Niko-parity Mixamo Control Rig; Unity Humanoid `Avatar.isValid/isHuman=True`, `54/54` bones + `13` BlendShapes). Both `BaseFemale_Sample` and read-only `Miorine_Sample` wired into `MovementGym.unity`.
- **Wardrobe & Prefabs:** `Niko_Hair.fbx`, 4 modular clothing FBXs (`Top`, `Bottom`, `Shoes`, `Cape` with `CapeAnchor` + 5×4 spring bones), built into `Assets/Characters/Niko/Prefabs/Niko.prefab` + 4 wardrobe prefabs + `NikoWardrobeCatalog.asset` with `NikoRigController`, `NikoWardrobe`, `NikoCloakPhysics`, `NikoEyeController`, and `NikoContactShadow`.
- **`Stylized/Character Lit` exact `RigelFrix.github.io` parity:** 3-band ramp cel, view-space camera-key/rim/hair-sheen, hair strand crease/inner-lock/underside ink depth, linear Genshin constants (`.gamma` sRGB fallbacks), `Offset 1.5, 2.25` welded-tangent smooth outline (`NikoSmoothOutlineNormals`), face-mask vertex alpha, climate globals, and per-bone Quadratic-Bezier `StylizedSkinnedSmear.hlsl`.

### C. Niko Locomotion, Ledge Hanging/Push-Off, 3-Hit Kick Combo, Tornado Kicks & Deku Smash Punch (`Assets/Scripts/Locomotion/`, `Assets/Scripts/Combat/`, `Assets/Characters/Niko/Animations/`, `Assets/Settings/Locomotion/`)
- Single-clock `PlayableGraph` (`NikoAnimationDriver`) + `NikoAnimationLibrary.asset` (**52 native `.anim` clips**: 27 locomotion + 16 climb/ledge incl. `Niko_ClimbHangOneHandL`/`R` & `Niko_LedgePushOff`/`Mirror` + 9 combat clips: `Niko_LowKick`, `Niko_HighKick`, `Niko_ComboTornadoKick`, `Niko_GroundedTornadoKick`/`Alt`, `Niko_RunningFlipKick`/`Alt`, `Niko_FlipKickRecovery`, `Niko_DekuSmashPunch`) imported via `NikoJsonClipImporter` (`VerifiedV56`).
- Flat-bottom cylinder collider `NikoMoveCollider` (`r=0.36, h=2.15`, `0.45 m` ground / `0.26 m` air & recovery step-up, coupled diagonal substepping, downward `CheckFloorSweep` anti-tunneling, 2-pass depenetration) + 15-segment bone OBB `NikoHitboxes` (`F7` wireframe toggle).
- Modular controllers: `MoveDirectionClassifier`, `MoveStopController`, `MoveTurn180Controller`, `MoveJumpController`, `MoveLandingController`, `MoveRollController`, `NikoAttackController` (`Assets/Scripts/Combat/`, LMB 3-hit kick combo, `Key.K` dual randomized grounded/mid-air tornado kicks, `Key.J` fluid 84-frame diagonal downward `DekuSmashPunch`, committed fall-recovery stagger), `ClimbSurfaceProbe` + separated `LedgeHangController` (active: grab/hang/shimmy, Spacebar-driven `PullUp`, 180° `PushOff` with ledge-to-ledge catching, continuous 90° corner traversal, one-handed edge-idle, `DropOff`), `LedgeVaultController` (active), and `ClimbTraversalController` (disabled by default via `enableClimbing = false`, recoverable), `NikoHeadAim`, contact-only hanging 2-bone `NikoLedgeHandIK`, grounded 2-bone `NikoFootIK`, `PoseInertiaBridge` + `NikoStrideClock`.
- Carve banking & lean (`NikoProceduralPose`), unified `NikoGravityPhysics` solver (`jumpApexScale = 2.5`, `terminalVel = -18 m/s`, `voidRescueY = -14 m`), `NikoFootDustVfx`, `NikoWindTearVfx`, and `LocomotionSystemTests.cs`.

### D. Exact RigelFrix Lighting, Shadows & Streamlined Weather (`Assets/Scripts/Lighting/`, `Assets/Scripts/VFX/`, `Assets/Settings/Lighting/`, `Assets/Prefabs/Lighting/`)
- Single weather & wind authority: `StylizedSceneLighting.Active` (`RigelFrixLightingRig.prefab`, `DefaultDaylightPreset.asset`, `F6` `StylizedWeatherTesterHud`, 9 weather presets, Markov auto-weather).
- Exact Three.js `Fair` lighting & shadow parity (`StylizedEvaluateThreeBandRamp`, `StylizedSampleHemisphereAmbient`, linear `sunColor` `.gamma`, `ambientBaseIntensity = 0.62`, `SampleSceneProfile.asset` Neutral tonemapping + tight Bloom `1.24/0.16/0.42`, `PC_RPAsset` 4096 2-cascade shadows `shadowDistance=64, split=0.25, depthBias=0.006, normalBias=0.015`).
- `StylizedWindMapGenerator` (`_StylizedWindMap` + `StylizedWindField.hlsl`), 100% GPU-procedural `StylizedRainSystem`, `StylizedWindRibbons`, `StylizedSunRays`, `LightingSystemTests.cs`.

### E. Main Floating Island (`Assets/Scenes/Island.unity`, `Assets/Island/`, `Assets/Scripts/Island/`)
- Full `world-map.js` + `world-ground.js` + `world-island.js` floating island (v8) with `Stylized/Foliage Toon Lit`, beveled rocks, `RoundedBox` stairs/ruins/wood, `IslandGrassField` (`DrawMeshInstancedIndirect` + 256×256 Niko foot-trample trail), all 5 atmosphere layers, `NikoContactShadow`, Niko at landing, `ColossusBoss` at Northern Cove.

### F. Movement Gym & Colossus Boss (`Assets/Scenes/MovementGym.unity`, `Assets/Scripts/DevGym/`, `Assets/Characters/Boss/`, `Assets/Scripts/Boss/`)
- `MovementGym.unity`: PBR graybox test arena matching `world-dev-map.js` with `MovementGymHud`, Training Dummy, `BaseFemale_Sample`, `Miorine_Sample`, and `ColossusBoss` (`ColossusBoss.fbx`, `ColossusBossController`, `StylizedSkinnedSmear`, `ColossusBossTests.cs`).

---

## 4. Verification Status at Handoff

### Already Verified (Passed)
- `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`:
  - `Assembly-CSharp-check OK` (**90 files**, 0 errors)
  - `Assembly-CSharp-Editor-check OK` (**25 files**, 0 errors)
- `NikoJsonClipImporter` bumped to **`VerifiedV56`** (**52 native `.anim` clips**; auto-imports on Unity Editor focus).
- Refined `Niko_Body.fbx` (`1,998v`, `MaxInf=4`, `0` cross-side bleed, `0.000000 m` symmetry) round-trip verified in Blender 5.2 via 8-pose Unity-faithful LBS stress test + 4-view turnaround.
- Headless Blender 5.2 6-angle gameplay-ortho + anatomical audits passed for:
  - `low-kick.json` (`58f / 0.9500s`, cubic SO(3), `contact=f16`, `chain=f32`, `0.00 mm` slide, `3.84 mm` max float, `0.0000°` seams)
  - `high-kick.json` (`57f / 0.9333s`, cubic SO(3), authentic `m08..m37` through `f28` + clean single-step `m37+` recovery `f28..f36`, `contact=f16`, `chain=f36`, `0.00 mm` slide, `0.0000°` seams)
  - `combo-tornado-kick.json` (`82f / 1.3500s`, `contact=f29`, `land=f47`, stylized `stylish flip landing.fbx` 4-point superhero crouch, `0.0000°` seams)
  - `deku-smash-punch.json` (`84f / 1.3833s`, wide spider crouch + open-claw sighting + `-1.06 m` charge + diagonal downward meteor strike, `0.056°` seam into `FlipKickRecovery f00`)
  - Dual Grounded (`68f`) & Mid-Air (`45f`) Tornado Kicks.

### Quick Play Mode Eye-Check on the New Machine
1. Open `Assets/Scenes/MovementGym.unity` and press Play (after letting Unity reimport `Niko_Body.fbx` and run `VerifiedV56`):
   - **3-Hit LMB Combat Kick Combo:**
     - Single LMB: verify silky fluid `LowKick` (`58f`), planted Left foot (`0.00 mm` slide), fast `f16` impact, and smooth freeze-free idle recovery.
     - Double LMB: verify `LowKick → HighKick` chains cleanly at `f32` (`0.0000°`), plays authentic `high kick (2).fbx` kick + 180° back-spin through `m37` (`f28`), then cleanly takes one crisp Right-foot rear step (`f28..f36`) and settles smoothly into idle without double-stepping.
     - Triple LMB: verify `LowKick → HighKick → ComboTornadoKick` launches into the aerial tornado finisher and lands cleanly in the stylized 4-point superhero crouch (`stylish flip landing.fbx`) with splayed fingers pressing the floor before rising to idle.
   - **Refined `Niko_Body` Deformation:** Inspect shoulders, elbows, 12-vert wrists, hips/shorts cuff, and knees across sprint, crouch, ledge hang, kicks, and punch.
   - **Fluid Diagonal Downward `DekuSmashPunch` (`Key.J`):** Verify wide spider crouch → launch → open-claw reach → rear charge → diagonal downward strike (`72 ms` hitstop + `RightArm` smear) → seamless `FlipKickRecovery` roll.
   - **Dual Randomized Tornado Kicks & Recovery Stagger (`Key.K`):** Verify grounded and mid-air Evolved-Sprint variants and full recovery stagger with anti-wall-phasing.
   - **Ledge Hanging & Hand IK:** Verify Spacebar-driven pull-up / 180° push-off, sharp 90° corners, one-handed edge idle, and `R`/`X` drop-off.
2. Open `Assets/Scenes/Island.unity` and press Play: confirm `Fair` (`09:30`) lighting, Niko Genshin cel shading + hair depth ink, `F6` weather HUD, sprint curve banking, and void-fall rescue.
3. Open **Window → General → Test Runner → EditMode** and run all suites (`CameraSystemTests`, `LightingSystemTests`, `LocomotionSystemTests`, `ColossusBossTests`).

---

## 5. Next Migration Milestones (Where to Pick Up Next)

1. **Player Combat & Weapons:**
   - Import remaining `punch-combo.json` & `one-punch.json` clips into `NikoAnimationLibrary.asset` alongside the 3-hit LMB kick combo, `DekuSmashPunch`, and dual Tornado Kicks.
   - Migrate Xiphos + Longsword weapon grips and combat state machine (combo chains, hitboxes via `NikoHitboxes`, arm/blade smear via `StylizedSkinnedSmear` / `PixelPassApplyVertexEffects`).
   - Wire combat hitstop flashes into `ScreenImpactDirector` + `CameraImpulseFeedback.AddShake`, rebind `ScreenImpactTestTrigger` off `F`, and connect player attack hit detection (`OnAttackImpact`) to `ColossusBossController` damage/stagger/death.
2. **Wardrobe UI & Interactive Stops:**
   - Wire a native Unity uGUI wardrobe switcher onto `NikoWardrobe` (swapping `Top`, `Bottom`, `Shoes`, `Cape` prefabs cleanly at runtime without breaking `NikoCloakPhysics` or `NikoSmoothOutlineNormals`).
3. **Audio & Polish:**
   - Footsteps (grass/stone/water), wind/rain ambience driven by `StylizedSceneLighting.Active`, combat impact SFX, and final Play Mode profiling pass.
