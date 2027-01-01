# Pixel_Pass Migration — Session Export & Machine Handoff

- **Updated:** 2027-01-01 (Conversation `6c6d475e-b15c-450e-a100-71a55e205729` — Complete Niko Dodge & Directional Dash Suite + Radial Wind Wave v7 + Wind Move 1 Blitz + Sekiro Rear-Target Turnaround + Agent Preflight Governance)
- **Repository:** `Pixel_Pass` (`https://github.com/titemalaaaki/Pixel_Pass.git`), branches `main` (full project) & `code-only` (orphan read-only AI context snapshot < 25 MB)
- **Source Reference Repo:** sibling folder `../RigelFrix.github.io` (Three.js Niko game prototype)
- **Local Sekiro Timing Reference (Read-Only):** `D:\Games\Sekiro - Shadows Die Twice` (strictly timing/pose/root-motion/AI design reference; all shipped `Pixel_Pass` clips are authored originally in Blender 5.2)
- **Unity Version:** `6000.3.10f1` (URP `17.5.0`, Cinemachine `3.1.7`, Input System `1.20.0`, Test Framework `1.7.0`)
- **Blender Version (Authoring & Audit Pipeline):** Blender `5.2.3 LTS` (`C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`)

---

## 0. Current Session Handoff (2027-01-01) — Exact Starting Point for Next Agent

Read `AGENTS.md`, `.agents/rules/core-memory.md`, `.agents/rules/anim-migration-memory.md`, and `Docs/full-context-export-6c6d475e.md` first. All work from **2026-12-31 through 2027-01-01** has been committed and pushed cleanly to both `origin/main` and `origin/code-only`.

### A. Completed & User-Approved in This Push (`2026-12-31` → `2027-01-01`)
1. **Finalized Niko Dodge & 60fps Directional Step-Dash Suite (User-Approved in Unity Play Mode):**
   - **Perfect Dodge Cleanup & Pools (`MoveDodgeController.cs`):**
     - Removed Standing Corkscrew Evade (`DodgeStepFwdDiag`) and `DodgeSkidAlt` from Perfect Dodge completely. All grounded directional Perfect Dodges (`WASD` + Dodge during threat, both activating Dodge Drive and chaining while active) route strictly to **Directional Perfect Skid** (`DodgeSkid` / `DodgeSkidMirror` / `DodgeSkidBackDiag` / `DodgeSkidBackDiagMirror`).
     - Removed `DodgeLimbo` from neutral Perfect Dodge and moved root-neutralized `DodgeSkidFwd` (`DodgeMode.PerfectSkidFwd`, `dodge-skid-fwd.json`) exclusively into the **neutral zero-WASD Perfect Dodge pool** `{PerfectDuck, PerfectDuckAlt, PerfectSkidFwd}` with non-repeating Hit 1 → Hit 2 style alternation.
   - **Target-Locked Regular 8-Direction 60fps Dashes (`Tools/export-dodge-step-sekiro.py`, `39f / 0.6333 s @ 60fps`, `cancelFrame = 18`):**
     - **`W` (`DodgeStepFwd`):** Original v15 wide-stretch anime jet-dash (`splitMax = 1.58 m`, `lean = 56.8°`, trailing fanned speed-hand + elevated forward-cutting knife-hand, `0.0°` wrists, grounded dual-foot slide brake, C² staggered recovery `< 0.1°` into `LockIdle`).
     - **`W+D` / `W+A` (`DodgeStepFwdDiag` / `DodgeStepFwdDiagMirror`):** Original v15 45° flank-carving anime dive (`splitMax = 1.63 m`, `lean = 56.7°`, cornering roll `+14° → -12°`, target-locked gaze).
     - **`A` / `D` (`DodgeStepLeft` / native unmirrored `DodgeStepRight`):** Original v15 wide-split lateral anime bursts (`splitMax = 1.55 m`, zero Sekiro foot-crossing, banked dive → counter-banked `1.22 m` grounded brake, native unmirrored `LockIdle` recovery on Right).
     - **`S` / `S+D` / `S+A` (`DodgeStepBack` / `DodgeStepBackMirror`):** Repurposed user-circled `user-skid-alt-pose.json` into buttery-smooth 60fps C² drift (`splitMax = 1.29 m`, `brakeSoleDiff = 0.0003 m`, `launchRfLift = 0.081 m`, `step = 23.6°`).
     - **Target-Orbiting Tangent & Sprint Exit:** Locked-on lateral/diagonal dashes curve around the enemy maintaining combat distance; holding `Shift` exits forward dashes seamlessly into Run at `f18`.
   - **Free-Roam Unlocked Sekiro-Style Forward Dash (`DodgeStepFreeFwd = 99`, `dodge-step-free-fwd.json` → `Niko_DodgeStepFreeFwd.anim`):**
     - Restored the Sekiro-style athletic forward quickstep **exclusively for Free-Roam camera without target lock** (`!hasLockTarget`, `state.DodgeStepUseFreeRoam`), refined with an exaggerated `45.71°` gameplay-camera forward dive (**`67.6°`** peak lean, `50.9°` brake lean, `hipZ = 0.77–0.82 m`, `neck = 52.5°`, `0` `depsgraph` violations).
   - **Importer & Tests:** `NikoJsonClipImporter` bumped to `VerifiedV139` (`100` clips, `CharacterClipId` `0..99`); `LocomotionSystemTests.cs` covers locked-on 8-dir routing, Free-Roam `DodgeStepFreeFwd`, neutral Perfect Dodge pool, and Perfect Skid exclusivity.
2. **Combat Dummy `ChargedPierce` (`[P]`) VFX Overhaul & Sekiro Rear-Target Handling (`[L]`):**
   - **Wind Move 1 (`v10`) Blitz Replacement:** Replaced legacy skid-mark dash on `ChargedPierce` with `WindMove1Runner` (pure-white neutralized materials, subtle floor-matched flying ground chunks `PS_Beat3_FlyingGroundChunks`, feathered `M_WindMove1_GroundSkid.mat`, self-healing setup tools).
   - **2D-Strip-to-3D Radial Wind Wave (`v7`, `Assets/VFX/RadialWindWave/`, `[3/O]`):** Image-generated strips packed via `Tools/pack-radial-wind-strips.py`, vertical aerodynamic Mach-cone ring (`SM_RadialWindWaveRing_Vertical.asset`, `Stylized/Radial Smoke Ring`), explosive frame-1 punch (`~3.17 m / 4.12 m` reach), smooth zero-pop fade, replaced old punch radial wave in `CombatImpactReleaseVfx`, plus pooled `SpeedBlitzSmearDriver` (`StylizedSpeedBlitzSmear.shader`) on `ChargedPierce` `f35.5–f48.5`.
   - **Sekiro Rear-Target Turnaround (`Npc_2H_TurnaroundBackSlash`, `[L]`):** Authored 96f / 1.60 s 2H rear counter (`Tools/generate-combat-dummy-attacks.py` + `Art/Characters/CombatDummy/CombatDummy_TurnaroundBackSlash_Anim.blend`), wired Sekiro `AI_DIR_TYPE_B` rear-cone decision tree (`HumanoidNpcBrain.cs`), TAE `NpcTurnTrackingWindow` (`HumanoidNpcCombatExecutor.cs`), and rear-target + active-cleave yaw-lock EditMode tests (`HumanoidNpcTests.cs`).
3. **Always-On Agent Preflight & Self-Correcting Animation Audits:**
   - Added `.cursor/rules/agent-preflight.mdc`, mirrored preflight gate in `AGENTS.md` and `.agents/rules/core-memory.md` (Task → Skill Routing Table), encoded permanent per-frame `depsgraph` audit assertions in `Tools/generate-combat-dummy-attacks.py` and `Tools/export-dodge-step-sekiro.py`, and recorded reusable pitfalls in `.agents/skills/blender-mcp-humanoid-animation/SKILL.md`.

### B. Verification Status & Immediate Next Milestones
- **Verified:**
  - All 6 Niko directional dash clips (`dodgeStepFwd`, `dodgeStepFreeFwd`, `dodgeStepFwdDiag`, `dodgeStepBack`, `dodgeStepLeft`, `dodgeStepRight`) passed Blender 5.2 per-frame `depsgraph` audit (`0` violations) + multi-view `45.71°` ortho & `0.72 m` hand close-up inspection; user approved Niko's dodge movements in Unity Play Mode.
  - `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`: exit `0` (`Assembly-CSharp-check OK`, `Assembly-CSharp-Editor-check OK`).
  - HLSL (`d3dcompiler_47.dll` `vs_5_0` / `ps_5_0`): `StylizedRadialSmokeRing`, `StylizedSpeedBlitzSmear`, `WindMove1` shaders, and `AnimePunchImpact` shaders passed `hr=0x00000000`.
- **Next Milestones:**
  1. Run Unity EditMode Test Runner (`LocomotionSystemTests`, `HumanoidNpcTests`, `RadialWindWaveVfxTests`, `WindMove1VfxTests`, `DualCombatDisciplineTests`, `CombatStanceAndInputRoutingTests`, `AnimePunchImpactVfxTests`) after `VerifiedV139` domain reload.
  2. **Armed Discipline Animation Milestone:** Author dedicated Armed-stance animations in Blender 5.2 (sword-ready idle, deliberate Armed walk/combat stride, compact grounded defensive sidestep, draw/sheathe upper-body overlays) wired to `CharacterCombatStanceController.OnStanceChanged`.
  3. **Anime Punch Impact VFX Gameplay Hookup & Optional Dummy Moveset Expansion:** Wire `AnimePunchImpactRunner` into confirmed combat hits once `[2/G]` look is approved; expand dummy/boss movesets from Sekiro `c5060` timing baseline as needed.

---

## 0-Prev. Previous Joint Handoff (2026-12-29) — Exact Starting Point for Next Agent

Read `AGENTS.md`, `.agents/rules/core-memory.md`, and `.agents/rules/anim-migration-memory.md` first. This push merges the complete context and work of **both active conversation threads** so the next agent can pick up seamlessly as one unified session.

### A. Where to Start Immediately (Next Agent Action Order)
1. **Open / Focus Unity Editor (`6000.3.10f1`) on `MovementGym.unity`** so newly pushed scripts compile and `[InitializeOnLoad]` setup tools auto-apply:
   - `PlayerArchitectureSetupTool` v2 (`.player-architecture-v2`): binds `CharacterEquipmentController.defaultToggleWeapon = Assets/Settings/Combat/WeaponDef_RunedCleaver.asset`, sets `enableWorldPickupInput = false`, `enableDropInput = false`, `showPickupHudPrompt = false`, configures `PlayerInputRouter.weaponToggleKey = Key.Tab`, and deactivates the `Pickup_RunedCleaverSword` scene object in `MovementGym.unity` (leaving `Pickup_RunedCleaverSword.prefab` & `WorldWeaponPickup` intact).
   - `AnimePunchImpactSetupTool` v1 (`.anime-punch-impact-v1`): imports the 3 Blender meshes & 5 linear SDF/flow/brush PNGs under `Assets/VFX/AnimePunchImpact/`, creates the 8 layered materials (`3010–3055`), builds `Assets/VFX/AnimePunchImpact/Prefabs/VFX_AnimePunch_Impact.prefab` (`Simulation Space = World`), and wires standalone `AnimePunchImpactPreview` (`AnimePunchImpactRunner` + `AnimePunchImpactGymTrigger`) into `MovementGym.unity`.
   - *(If `MovementGym.unity` has unsaved local edits when Unity focuses, run manually via `Tools → Ethereal Star → Architecture → Organize Player Stance, Input & CombatVfxRig` and `Tools → Ethereal Star → VFX → Setup Anime Punch Impact VFX`.)*
2. **Run Unity EditMode Test Runner (`Window → General → Test Runner → EditMode`):**
   - New suites: `DualCombatDisciplineTests` (`T01`–`T21`), `CombatStanceAndInputRoutingTests` (12 tests), `AnimePunchImpactVfxTests` (5 tests).
   - Existing regression suites: `WeaponPickupAndParryTests`, `HumanoidNpcTests`, `CombatSparringDummyTests`, `ImpactShockwaveVfxTests`, `WindMove1VfxTests`, `MeleeImpactVfxTests`, `LocomotionSystemTests`, `CameraSystemTests`.
3. **Play Mode Visual & Mechanical Verification in `MovementGym.unity`:**
   - **Dual Combat Disciplines (`[Tab]`):** Verify Unarmed start (`[UNARMED]` on HUD, no pickup prompt) → `[Tab]` equips `RunedCleaver` (`[ARMED]`, controlled speed cap `5.78 m/s`, compact `Shift` defensive roll, disabled climb/vault/ledge/Evolved Sprint/Dodge Drive, `LMB` 3-hit sword combo, `RMB`/`C` parry, `Alt+RMB` orbit) → `[Tab]` during Evolved Sprint / Dodge Drive safely clears both → `[Tab]` mid-jump/ledge/climb/attack/parry-recoil is explicitly rejected with zero delayed queuing → `[Tab]` back to Unarmed cleanly unequips with zero world pickup spawned and restores full mobility/Perfect Dodge/Dodge Drive.
   - **Anime Punch Impact VFX (`[2]` / `[G]` & `[Shift+2]` / `[Shift+G]`):** Verify full-res `_CameraOpaqueTexture` grid bending behind the punch with zero opaque fog artifacts, Type B 360° translucent air swirl letting the floor grid read through, 3 staggered asymmetric cel-outlined radial rings eroding into hair-thin broken ink arcs, pierce needles, raycast-aligned jagged cel ground dash wake, and Heavy Finisher black/HDR orange spikes (plus optional `Flash: ON/OFF` HUD button).
   - **Combat Dummy 2H Odachi Moves (`[B]` & `[P]`):** Confirm `DoubleSpinSlash` (`[B]`) and `ChargedPierce` (`[P]`, readable grounded coil → airborne speed-blitz hop → 2H contact impale) with dual-polarity `CombatSpeedLinesVfx` + `BlitzGroundBreakVfx` (cast `[P]` multiple times from different positions to confirm zero stale skid-mark bridging).
4. **Next Planned Development Milestones (After Verification Sign-Off):**
   - **Armed Discipline Animation Milestone (next major gameplay milestone):** Keep Dual Combat Discipline code locked; author Armed-specific animations in Blender 5.2 (sword-ready idle, deliberate Armed walk/combat stride, short grounded defensive sidestep/evasion replacing Armed roll, and draw/sheathe upper-body transitions) using the `XBotRigSolver` / `animation-direction.md` / Sekiro timing-reference pipeline established in Thread B.
   - **Anime Punch Impact VFX Combat Hookup & Tuning:** Once the standalone `[2/G]` preview look is approved and dialed in Play Mode, wire `AnimePunchImpactRunner` into confirmed combat hits (and optionally dash distortion wake) per user direction.
   - **Optional Dummy / Enemy Moveset Expansion:** Thread B's decoded Sekiro `c5060` reference catalog (e.g., `3000`/`3001`/`3002` Kesa-giri combo, `Kengeki` deflection counters) is available as timing blueprints for future original Blender 5.2 anime moves.

---

### B. Thread A Summary (`b287d30d-1c71-45e8-9bac-8580a380f739` — "Migrating RigelFrix Game Project")

#### 1. Comprehensive Architecture Cleanup, Combat Stance Refactor & Input Ownership (`bff05ba..e530c0e`)
- **Single-Owner Stance & Centralized Input Arbitration:**
  - Added `CharacterCombatStanceController` (`-530`, derives `Unarmed`/`Armed` strictly from `CharacterEquipmentController.HasEquippedWeapon`, clears parry & sword combat state on unequip/swap).
  - Added `PlayerInputRouter` (`-540`) + `ICameraOrbitInputSource` / `CameraOrbitInputRegistry` eliminating competing `RMB` polling across `CameraInputHandler`, `CharacterParryController`, and `CharacterLocomotionController` (Unarmed: `RMB` = orbit; Armed: `RMB` = immediate frame-0 parry, `Alt+RMB` = orbit surviving Alt release mid-drag, `C` = secondary parry; UI hover blocks pointer actions).
- **Controller Decomposition & Hotkey Hygiene:**
  - Extracted `CharacterCombatCoordinator` (stance-aware LMB / `[K]` routing) and `CharacterAttackAnimeKinematics` (pure static kinematics helper).
  - Extracted DevGym test hotkeys into `MovementGymPlayerDebugController` (`K`, `U`, `J`, and Backflip moved **`Key.B → Key.Y`** fixing the live collision with `CombatSparringDummyController` `DoubleSpinSlash` `[B]`).
- **Player Hierarchy & Asset Cleanup:**
  - Grouped player VFX drivers + `ScreenImpactDirector` under child `Player/CombatVfxRig` (keeping `StylizedSkinnedSmear` on Player root) via `PlayerArchitectureSetupTool`.
  - Deleted verified unused assets (`Assets/_Recovery/`, `Assets/TutorialInfo/`, `Readme.asset`, orphaned `CombatTargetWindVfx.cs`, Kevin Iglesias demo scenes/models/scripts while keeping `Animations/`), retired superseded `GeoEarthAscend*` Boss fallback (`0` broken GUIDs; CS0649 warnings cut from ~55 to 19).
  - Added `CombatStanceAndInputRoutingTests.cs` (12 EditMode tests).

#### 2. Dual Combat Discipline System — Unarmed Mobility / Armed Defense (`b555bb1..f5e6d2e`, Mechanics-Only / Strict Animation Scope)
- **Centralized Capability Profiles (`Assets/Scripts/Combat/CombatStanceCapabilityProfile.cs`):**
  - `CombatStanceCapabilities` struct (`CreateUnarmedDefault()`, `CreateArmedDefault()`, `Sanitized()` invariants) + optional `CombatStanceCapabilityProfile` ScriptableObject + `IStanceTransitionParticipant` / `StanceTransitionValidation` (zero `Combat → Locomotion` circular dependency).
  - **Unarmed Discipline (all multipliers `1.0x`):** Preserves 100% of walking/running, Evolved Sprint, Dodge Drive & double-tap sprint evolution, Perfect Dodge, Handstand Dive, aerial dodges (Twist Flip / Perfect Jump / Air Corkscrew / Air Evade), wall jumping, ledge hang/pull-up/push-off, vaulting, climbing, unarmed combos, and aerial projectile counterattack.
  - **Armed Discipline:** Retains walking (`0.88x` = `4.05 m/s`), controlled combat footwork (`0.68x` = `5.78 m/s`, below `6.0 m/s` 180-stagger threshold), lock strafing (`0.90x`), snappy acceleration (`1.15x`) & turning (`1.25x` / `1.18x` lock), normal jump, compact grounded defensive evasions (`0.55x` roll distance = `2.09 m`, locked `CenterBlock`), 3-hit sword combo, Precision Parry, Perfect Deflect, Late Guard, anti-spam decay, and Deflect Counter-Slash. Enforces rejection at **every actual controller entry point** for Evolved Sprint, Dodge Drive, Perfect Dodge, Handstand Dive, aerial dodges, wall jumping, ledge hang/pull-up/push-off, vaulting, climbing, unarmed combos, and aerial projectile counterattack.
- **Keyboard Weapon Toggle (`[Tab]`) & Safe Transitions:**
  - `PlayerInputRouter` (`StepRoutingWithLiveStance`) invokes `CharacterCombatStanceController.TryToggleWeapon()` using explicit `CharacterEquipmentController.DefaultToggleWeapon` (`WeaponDef_RunedCleaver.asset`) **before** same-frame `RMB`/`LMB`/orbit arbitration (0-frame lag).
  - Safe transitions execute immediately (clearing Evolved Sprint, clamping `SpeedMeter`, clearing Dodge Drive, resetting parry & active sword swings); unsafe states (`LedgeHanging`, `Vaulting`, `Climbing`, `Airborne`/`Jumping`/`Falling`, `Attacking`, `CounterAttacking`, `StuntPlaying`, non-cancelable `HardLanding`/`Rolling`/`Dodging`/`Turning180`, `ParryPhase.LateGuardRecoil`/hitstop) are rejected explicitly with `LastTransitionRejectReason` and **zero delayed queuing**.
- **DevGym Pickup/Drop Decoupling & HUD:**
  - Explicit flags on `CharacterEquipmentController` (`enableWorldPickupInput`, `enableDropInput`, `showPickupHudPrompt`, `ConfigureDevGymToggleMode`) disable DevGym `E`/`Q` and pickup prompts while keeping reusable `WorldWeaponPickup` & `WeaponPickupAndParryTests` intact.
  - Updated `MovementGymHud` with `[ARMED]`/`[UNARMED]` tag, Armed speed-bar cap, and `[Tab] Armed / Unarmed` legend.
  - Added `DualCombatDisciplineTests.cs` (21 EditMode tests covering all 20 required verification scenarios + profile overrides).

#### 3. Full Anime Punch Impact VFX — Transparent Wind Distortion & Radial Shockwave (`Assets/VFX/AnimePunchImpact/`)
- **URP Full-Res Opaque Texture:** `PC_RPAsset.asset` has `m_RequireOpaqueTexture: 1`, `m_OpaqueDownsampling: 0` (sharp background grid bending).
- **Authored Assets (`Tools/author-anime-punch-vfx-assets.py`):**
  - 3 Blender 5.2 FBX meshes (`SM_AnimePunch_AirSwirl.fbx` 345° helical air veil, `SM_AnimePunch_RingDisc.fbx` cambered radial disc, `SM_AnimePunch_GroundWakeQuad.fbx` flat `XZ` wake strip).
  - 5 linear uncompressed graphic PNGs (`T_AirDistortion_FlowNoise.png`, `T_AirSwirl_BrushStreaks.png`, `T_RadialRing_AsymBrush.png` asymmetric calligraphy SDF + breakup, `T_PierceNeedle_Mask.png`, `T_GroundWake_CelSweep.png` jagged wind-torn cel wake SDF).
- **3 D3DCompile-Verified URP 17 HLSL Shaders (`Assets/VFX/AnimePunchImpact/Shaders/`):**
  - `StylizedAirDistortion.shader` (`Queue = Transparent+10`, `DeclareOpaqueTexture.hlsl` `SampleSceneColor` + `GetNormalizedScreenSpaceUV`, Mode 0 radial shockwave ring warp + Mode 1 rising turbulent thermal haze).
  - `StylizedAirSwirlRibbon.shader` (`Queue = Transparent+45`, Mode 0 Type B translucent 360° air swirl with Fresnel fade + Mode 1 velocity pierce needles & heavy HDR orange-white/ink spikes).
  - `StylizedCelRingOutline.shader` (`Queue = Transparent+50`, `fwidth()` hard-stepped cel white fill + razor black ink outline, Mode 0 asymmetric radial rings eroding into hair-thin broken ink arcs + Mode 1 cel ground dash wake unzipping & dissolving tail-to-tip).
- **Runtime, Preview Trigger & Tests:**
  - `AnimePunchImpactRunner.cs` (pooled, World Space, floor raycast for ground wake `floorY + 0.03m`, 14° isometric ring cant, independent Inspector toggle per layer, optional `ScreenImpactDirector` flash hook).
  - `AnimePunchImpactGymTrigger.cs` (standalone collision-free `[2 / G]` Standard Dash Punch, `[Shift+2 / Shift+G]` Heavy Finisher + bottom-right HUD card above `WindMove1GymTrigger`).
  - `AnimePunchImpactSetupTool.cs` & `AnimePunchImpactVfxTests.cs` (5 EditMode tests).

#### 4. Earlier Thread A Milestones Already on `main` (Pre-Cleanup Baseline)
- **Move 1 v8 — Volumetric White / Grey-White Wind Piercing Thrust** (`Assets/VFX/WindMove1/`, `[1]` / `[Z]`, URP `Ground Decal` layer isolation on `PC_Renderer.asset`).
- **9-Layer On-Screen Anime Impact Shockwave Hit VFX v2** (`Assets/VFX/ImpactShockwave/`, `ZTest Always` queues `3268–3276`, wired to confirmed `[K]` 3-hit kick hits via `ImpactShockwaveHitDriver`).

---

### C. Thread B Summary (`f8cf58d2-a6af-44b9-b7b0-2b9203125d7d` — "Review Remote Conversations And Context")

1. **Sekiro Animation Reference Baseline (`D:\Games\Sekiro - Shadows Die Twice`):**
   - Read-only decoded Owl (Father) / Inner Father `c5060` (`c5060.tae` 185 timelines, 156 Havok `.hkx` clips, `506300_battle.lua` 60 moves + `Kengeki01–24` deflection counters, `AtkParam_Npc`). Full catalog saved locally in Thread B scratch (`owl_father_full_moveset.json`).
   - Strictly timing, pose, and root-motion study reference — every shipped `Pixel_Pass` animation is originally authored & stylized in Blender 5.2 for our `45.71°` orthographic gameplay camera.
2. **Dedicated 1.96 m 2H Odachi Greatsword & Disabled Legacy 1H Swing:**
   - Authored `Tools/generate-odachi-greatsword.py` → `OdachiGreatsword.fbx` (15-station curved shinogi blade), `OdachiGreatsword_Albedo.png`, `Weapon_OdachiGreatsword.prefab`, `WeaponDef_OdachiGreatsword.asset`.
   - Disabled legacy 1H `AnimeInwardSlash` from `CombatDummy_XBot`'s active sparring moveset (`NpcWeaponHandlingStyle.TwoHanded`, `allowMixed1HAnd2H = false`).
   - **Removed runtime 2H Left-Arm Hilt IK** (`useTwoHandedGripIk = false`, disabled `ApplyTwoHandedLeftArmHiltIk` in `HumanoidNpcAnimationDriver.LateUpdate`) so Blender-authored full-body `2H ↔ 1H` poses drive the skeleton directly without runtime arm overrides.
3. **Blender 5.2 Rig Upgrade & Two Original Anime 2H Combat Dummy Moves (`Tools/generate-combat-dummy-attacks.py`, `Tools/build-combat-dummy-anim-blend.py`):**
   - Upgraded `XBotRigSolver` with 85% anatomical forearm pronation/supination twist sharing, singularity-free elbow & knee hinge transport (eliminated `179.2°` shin gimbal jitter), anatomical thumb-wrap axis + hand presets (`katana_power`, `hikite_fist`, `sword_palm`, `open_claw`), and quaternion `2H ↔ 1H` hand blending.
   - Exported ready-to-edit Blender files under `Art/Characters/CombatDummy/` (`CombatDummy_DoubleSpinSlash_Anim.blend`, etc.) with sparse editable Bezier actions, timeline markers, and exact `45.71°` orthographic reference cameras.
   - **`Npc_2H_DoubleSpinSlash` (`[B]`, `144f / 2.40 s @ 60fps`):** Adapted from `c5060` ID `3048` into an anime signature move: held crouching wind-up (`f18–f31`) → supersonic 4f Hit 1 (`f32–f40`) → mid-air hover-brake bow coil (`f56–f72`) → explosive Hit 2 cleave (`f74–f82`) → *zanshin* finish (`f96–f108`) → exact `Npc_Stance_2H_Guard` seam.
   - **`Npc_2H_ChargedPierce` (`[P]`, `102f / 1.70 s @ 60fps`):** Overhauled from `c5060` ID `3033` into an original 2H speed-blitz lance: readable grounded 2H rail-lance coil (`f0–f34`, feet locked at `0.00 m/s` during `f14–f34`) → distinct airborne speed-blitz hop (`f35–f50`, `>= 0.44 m` floor air gap, `~43 m/s`, `+8.60 m` airborne lunge) → drop-in 2H contact impale (`f50–f66`, `RH_F = +1.28 m`, `BladeTip = +2.85 m`) → 2H diagonal flourish recovery (`f66–f102`).
4. **Combat Dummy VFX Direction & Stale Skid-Mark Bug Fix:**
   - **Art Direction Locked:** Disabled 3D mesh smear on the Combat Dummy (`enableAttackMotionBlur = false`, removed `StylizedSkinnedSmear` / `NpcAttackMotionBlurVfx` from `CombatDummy_XBot.prefab` so the dummy & Odachi stay crisp; `NpcAttackMotionBlurVfx`'s 8-bone progressive tip-tail smear remains preserved in codebase for opt-in use on other actors).
   - Wired **dual-polarity anime speed lines** (`CombatSpeedLinesVfx.cs` — blitz corridor needles on `ChargedPierce` `f35–f56`, weapon-tangent arc needles on `DoubleSpinSlash`) and **speed-blitz ground breaking** (`BlitzGroundBreakVfx.cs` driving `HeavyGroundSkidVfx`).
   - Fixed stale furrow-bridging bug in `HeavyGroundSkidVfx.cs` (`SealFurrow()` clears `furrow.Primed = false`, `CubeDistanceAccum = 0f`, plus spatial discontinuity guards `<= 2.2x` / `> 4.5x`) and cleared `hasPrevPos` on finish/cancel in `BlitzGroundBreakVfx.cs`; covered by multi-cast regression test in `HumanoidNpcTests.cs`.

---

### D. Verification Status (Before Push)
- **Verified Offline:**
  - `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`: **`Assembly-CSharp-check OK`** (`168` files, `0` errors) and **`Assembly-CSharp-Editor-check OK`** (`46` files, `0` errors, `0` new warnings).
  - **HLSL (`D3DCompile` `vs_5_0` / `ps_5_0`):** All 3 new `AnimePunchImpact` shaders (`StylizedAirDistortion`, `StylizedCelRingOutline`, `StylizedAirSwirlRibbon`), `StylizedShockwaveRing`, `StylizedShockwaveSprite`, all 4 `WindMove1` shaders, and all 3 `DepthNormals` stylized shaders passed (`hr=0x00000000`, `0` errors).
- **Pending Inside Unity Editor / Play Mode (Not Yet Run — Editor Held Lock During Authoring):**
  - Domain reload auto-setup (`PlayerArchitectureSetupTool` v2 + `AnimePunchImpactSetupTool` v1), EditMode Test Runner execution (`DualCombatDisciplineTests`, `CombatStanceAndInputRoutingTests`, `AnimePunchImpactVfxTests`, plus existing suites), and live Play Mode inspection in `MovementGym.unity`.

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
