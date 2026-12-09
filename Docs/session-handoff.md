# Pixel_Pass Migration — Session Export & Machine Handoff

- **Updated:** 2026-12-09
- **Repository:** `Pixel_Pass` (`https://github.com/RigelFrix/Pixel_Pass.git`), branch `main`
- **Source Reference Repo:** sibling folder `../RigelFrix.github.io` (Three.js Niko game prototype)
- **Unity Version:** `6000.3.10f1` (URP `17.5.0`, Cinemachine `3.1.7`, Input System `1.20.0`, Test Framework `1.7.0`)

---

## 1. Quick-Start Prompt for the Next Machine

When you open this repository on the new machine, point your AI agent to this file or paste:

> Read `.agents/rules/core-memory.md`, `.agents/rules/anim-migration-memory.md`, `Docs/character-blend-context.md`, and `Docs/session-handoff.md`. Verify `Assets/Scenes/Island.unity` and `Assets/Scenes/MovementGym.unity` in Unity Play Mode, run EditMode tests, and continue the migration from `../RigelFrix.github.io` (next milestone: Player Combat & Weapons).

### Latest Local Update Summary (2026-12-09 — Where We Left Off)
- **Decoupled Stylized Tornado Kick Combat Mechanic (`Assets/Scripts/Combat/NikoAttackController.cs`, `AttackTestBallPreview.cs`, `Tools/export-running-flip-kick.py`, `NikoJsonClipImporter.cs` `VerifiedV28`):**
  - Added two `@jankyanims`-inspired orthographic-exaggerated CCW (`+yaw`) Evolved-Sprint Tornado Kick variants triggered on `Key.K` (strictly decoupled from core locomotion) + authentic `roll.json` parkour recovery, bringing `NikoAnimationLibrary.asset` to **45 native `.anim` clips** (all auto-imported and synced on disk):
    - **Grounded Tornado Kick (`grounded-tornado-kick.json` → `Niko_GroundedTornadoKick.anim`, `68` frames / `1.117s`):** Triggered from Grounded Evolved Sprint — readable `0.467s` grounded CCW tiger-crouch pivot wind-up (`f00..f28`) → explosive vertical launch (`f28`) → dead-center forward volley impact (`f40`, `contactLocalOffset = (-0.294, 2.049, 0.850)`) → unbroken CCW 360° rotational leg follow-through & nose-down cartwheel → dive-brace (`0.056°` bone seam into recovery).
    - **Mid-Air Aerial Bow-Draw / Scissor-Cock Tornado Kick (`running-flip-kick.json` → `Niko_RunningFlipKick.anim`, `45` frames / `0.733s`):** Triggered mid-air from an Evolved Sprint jump — zero pre-spin Aerial Bow-Draw / Scissor-Cock wind-up (`f11` apex: chest arched open, left scissor knee high, right kicking leg cocked far behind, eagle-wing arms wide) → explosive scissor-switch whip into dead-center volley impact (`f18`) → continuous CCW twist + cartwheel → dive-brace (`0.056°` bone seam into recovery).
    - **Committed Fall-Recovery Stagger (`flip-kick-recovery.json` → `Niko_FlipKickRecovery.anim`, `46` frames / `0.750s`):** Authentic `roll.json` (`f4.5 → f35.0`) phase-matched directly into standard `sprint.json`. Locked as a full stagger (`norm < 1f`) — no directional steering, no early cancel, and `NikoLocomotionController`, `MoveJumpController`, `MoveRollController`, `LedgeHangController`, `LedgeVaultController`, and `ClimbTraversalController` all reject actions/traversal while `state.Attacking`.
  - **Anime Presentation & VFX (`NikoAttackController.cs`, `StylizedSkinnedSmear.cs`, `NikoLocomotionController.cs`):** `45ms` crisp local hitstop (synced with `AttackTestBallPreview`), independent segmented per-body-part Squash & Stretch (`Hips`, `Spine`/`Spine1`/`Spine2`, `Head` counter-scale, `Legs`, `Arms`), whip-only distal `RightLeg` smear (`ClassifyLegBoneLagWeight("Hips") == 0`, low `UpLeg` mask `0.14`, reset on entry), and zero attack wind streaks / slash meshes / 2D bursts.
- **Wall & Terrain Anti-Phasing (`NikoMoveCollider.cs`, `NikoAttackController.cs`, `NikoLocomotionController.cs`):**
  - Upgraded `NikoMoveCollider.Move` with coupled diagonal horizontal+vertical substepping (`0.14m` H / `0.24m` V), center-ray downward `CheckFloorSweep` (prevents fast falls from tunneling beneath terrains/ramps without snagging cliff lips), and raised `WalkableSlopeNormalY` (`0.64f`) for non-convex `MeshCollider` walls.
  - Arrested horizontal carry on `CollisionFlags.Sides` during aerial kick descent and recovery roll (`recoveryWallBlocked`), swept descent floor probes from `Mathf.Max(before.y, rootPos.y)`, snapped immediately upward onto rising slopes during recovery, used tighter `airStepUp` (`0.26m`) while curled in recovery, and ran `ResolveHorizontal` inside `SetRootY`.
- **Evolved Sprint Overdrive Feel (`NikoLocoConfig.cs`, `DefaultNikoLocoConfig.asset`, `NikoProceduralPose.cs`):**
  - Faster sprint animation cadence (`sprintAnimScale = 1.12` at unchanged `10.5 m/s` top speed) + Inspector-tunable exaggerated orthographic forward lean (`evolvedSprintLeanDeg = 18°`, `evolvedSprintHipDrop = 0.08m`, `evolvedSprintHeadCounterPitchRatio = 0.78`).
- **Ledge Hanging, Spacebar-Driven Controls, Edge-Constrained Hand IK, One-Handed Edge Idle & Sharp Corner Traversal (`LedgeHangController.cs`, `NikoLedgeHandIK.cs`, `ClimbSurfaceProbe.cs`, `Tools/export-ledge-hang-and-pullup.py`, `Tools/export-ledge-push-off.py`):**
  - Camera-relative hanging input classification (`ClassifyHangInput`, `ClassifyJumpAction`): directional input alone only shimmies or idles (never auto-pulls-up); neutral `Space`, `Space + Forward`, and `Space + Left/Right + Forward` (click or hold, `ledgeJumpPullUpTowardDot = -0.15` for isometric `W+D`/`W+A`) initiate `PullUp`; `Space + Away` triggers 180° `PushOff`; `R`/`X` drops cleanly.
  - Contact-only 2-bone `NikoLedgeHandIK` clamped strictly to valid current-face ledge bounds, fading smoothly to `0` during shimmy lifts, one-handed releases, and non-`Hang` states; `ClimbSurfaceProbe` one-sided edge-tangent refinement + `MeasureLedgeExtent` endpoint vs inner/outer corner classification with 5cm release hysteresis; arc-length-locked continuous curved & sharp 90° corner traversal.
  - Stationary one-handed edge-idle clips (`Niko_ClimbHangOneHandL`/`R` from `climb-hang-onehand-left.json`), refined `climb-hang-refined.json` & `climb-up-refined.json`, and smooth `Hang` ↔ `Idle` & `PushOff` → `FallRun` transitions.
- **Auto-Bootstrap Importer Reliability (`NikoJsonClipImporter.cs`):** `TryAutoBootstrapOnce()` now retries cleanly while compiling/updating and hooks `EditorApplication.playModeStateChanged` (`EnteredEditMode`) instead of silently skipping imports.
- **Previous session baseline retained:** Separated traversal (`enableClimbing = false`), weighted airborne steering, hair depth/crease ink, direct walking steering, Foot IK 180° fix, and canonical `.agents/rules/core-memory.md`.

### Machine Transfer Checklist
1. **Pull latest `main`:** All changes from this session are committed and pushed directly to `origin/main`.
2. **Keep sibling reference repo alongside `Pixel_Pass`:** Clone/update `../RigelFrix.github.io` next to `Pixel_Pass` so future combat/weapon/audio milestones can read source files directly.
3. **Open in Unity `6000.3.10f1`:**
   - Let Unity finish initial import/reimport (including the 12 uncompressed Niko textures, updated shaders, and `RigelFrixSetupTool` auto-checks).
   - Open `Assets/Scenes/Island.unity` (main playable floating island) or `Assets/Scenes/MovementGym.unity` (movement/climbing/boss test arena).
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
- **Authoritative Blender Sources & Context:** Committed directly in `Art/Niko/Niko_Source.blend` (`2.6 MB`) and `Art/Characters/BaseFemale_Source.blend` (`5.5 MB`), documented in full in `Docs/character-blend-context.md` and `.agents/skills/blender-cel-character/SKILL.md`.
- **Niko (`Tools/export-niko-from-blend.py` → `Niko_Body.fbx`):** 65 Mixamo deform bones, `2.114 m`, soles at `Z=0`, `Niko_Body` (`2,311v`, reshaped seamless neck with monotonic `Spine2→Neck→Head` weights) + `Niko_Head` (`814v / 754f`, `niko-anim.blend` outer silhouette + `-5.9 mm` lower-face height refinement from `Niko_Source suggestion.blend`, `0.000°` continuous per-vertex cel normals, masculine crescent upper eyelashes + soft peach-brown fold, shortened artifact-free anime nose, `0`-bleed recessed sclera verified via live Blender MCP across all 7 eye states + 4 gaze directions, `4/4` front-facing smile faces, `15` BlendShapes, `0`-leak `'Color'` outline alpha mask). Unified anime peach skin (`RGB 252, 200, 175`) across `Body_low-poly-humanoid-v5-clean-texture.jpg` and `Niko_Face_Albedo.png` Col-0, plus `_IsFace = 1` shader parity on both `Niko_Body.mat` and `Niko_Face.mat` (`RigelFrixSetupTool.cs`).
- **BaseFemale & Miorine (`Tools/export-basefemale-to-unity.py` → `BaseFemale.fbx`):** `1.521 m` standalone editable base female (`BaseFemale_Head` with Niko-rounded cranium + untouched Miorine anime face + `14` Shape Keys; `BaseFemale_Body` Kawaii-inspired torso, Miorine-proportioned neck, adapted Niko 5-toe feet; 170-bone Niko-parity Mixamo Control Rig; Unity Humanoid `Avatar.isValid/isHuman=True`, `54/54` bones + `13` BlendShapes). Both `BaseFemale_Sample` and read-only `Miorine_Sample` wired into `MovementGym.unity`.
- **Wardrobe & Prefabs:** `Niko_Hair.fbx` (`Head`-local verified fit), 4 modular clothing FBXs (`Top`, `Bottom`, `Shoes`, `Cape` with `CapeAnchor` + 5×4 spring bones), uncompressed textures, built into `Assets/Characters/Niko/Prefabs/Niko.prefab` + 4 wardrobe prefabs + `NikoWardrobeCatalog.asset` with `NikoRigController`, `NikoWardrobe`, `NikoCloakPhysics`, `NikoEyeController`, and `NikoContactShadow`.
- **`Stylized/Character Lit` exact `RigelFrix.github.io` parity (fixed in latest session):**
  - `AccumulateDirectLight` uses the exact 3-band `makeRamp([76, 158, 252])` (`[0.298, 0.620, 0.988]`) matching `world.js` `litRatio` & `0.32..0.48` Genshin cel threshold.
  - Fixed double-gamma on all linear Genshin constants (`_StylizedCharAmbientGlobal` / `_StylizedCharKeyGlobal` published via `Shader.SetGlobalVector`, material fallbacks + SSS + shadow bias + rim + hair sheen stored as exact `.gamma` sRGB values across all 27 Niko `.mat` files, `_AmbientSHStrength = 0`).
  - Moved `charKey`, orthographic-safe `cRim`, and Hair angel-ring sheen to **view space** (`TransformWorldToViewDir`) so Niko stays crisply modeled against the camera from every orbit angle.
  - Upgraded `Outline` pass with GPU `Offset 1.5, 2.25` (`_OutlineZBias = 0`, removing 9 cm ortho clipping), CSS-height-normalized thickness (`clamp(viewport.y / 760.0, 1.0, 2.5)`), and position-welded smooth normals baked into `mesh.tangents` via `NikoSmoothOutlineNormals` (skinned automatically by `SkinnedMeshRenderer`, invoked both in `NikoAssetPostprocessor` and `NikoRigController.Awake`).
  - Uncompressed character textures (`textureCompression = Uncompressed` in `NikoAssetPostprocessor` and all 12 texture `.meta` files).

### C. Niko Locomotion, Ledge Hanging/Push-Off, Tornado Kick Test, Banking & Unified Gravity (`Assets/Scripts/Locomotion/`, `Assets/Scripts/Combat/`, `Assets/Characters/Niko/Animations/`, `Assets/Settings/Locomotion/`)
- Single-clock `PlayableGraph` (`NikoAnimationDriver`) + `NikoAnimationLibrary.asset` (**45 native `.anim` clips**: 27 locomotion + 15 climb/ledge including `Niko_ClimbHangOneHandL`/`R` & `Niko_LedgePushOff`/`Mirror` + 3 combat test clips `Niko_GroundedTornadoKick`, `Niko_RunningFlipKick`, `Niko_FlipKickRecovery`) imported via `NikoJsonClipImporter` (`VerifiedV28`).
- Flat-bottom cylinder collider `NikoMoveCollider` (`r=0.36, h=2.15`, `0.45 m` ground / `0.26 m` air & recovery step-up, coupled diagonal substepping, downward `CheckFloorSweep` anti-tunneling, 2-pass depenetration) + 15-segment bone OBB `NikoHitboxes` (`F7` wireframe toggle).
- Modular controllers: `MoveDirectionClassifier`, `MoveStopController`, `MoveTurn180Controller`, `MoveJumpController`, `MoveLandingController`, `MoveRollController`, `NikoAttackController` (`Assets/Scripts/Combat/`, `Key.K`, grounded & mid-air bow-draw tornado kicks + committed fall-recovery stagger), `ClimbSurfaceProbe` + separated `LedgeHangController` (active: grab/hang/shimmy, Spacebar-driven `PullUp`, 180° `PushOff` with ledge-to-ledge catching, continuous 90° corner traversal, one-handed edge-idle, `DropOff`), `LedgeVaultController` (active), and `ClimbTraversalController` (disabled by default via `enableClimbing = false`, recoverable), `NikoHeadAim`, contact-only hanging 2-bone `NikoLedgeHandIK`, grounded 2-bone `NikoFootIK`, `PoseInertiaBridge` + `NikoStrideClock`.
- **Carve banking & lean rework:** `NikoProceduralPose` distributes inward turn banking across `Hips` (`0.34`), `LeftUpLeg`/`RightUpLeg` (`0.08`), `Spine` (`0.28`), `Spine1`/`Spine2` (`0.16`), and `Head` counter-stabilization (`-0.46`), plus `world-niko.js` `leanDrop`, inward hip CoM shift, and fast-entry/smooth-release damping (`16 / 7.5`) exposed on `NikoLocoConfig`.
- **Unified `NikoGravityPhysics` solver (`Assets/Scripts/Locomotion/NikoGravityPhysics.cs`):**
  - Exact RigelFrix parabolic jump ballistics with `jumpApexScale = 2.5` (fixing the 14% height/gravity deficit from `modelToWorldScale = 2.155`).
  - Single velocity-Verlet vertical integrator (`terminalVel = -18 m/s`).
  - Crisp center-ray `SampleFloor` with tight seam fallback returning explicit `bool hasFloor` + `out float floorY`.
  - Dedicated `else if (state.Falling)` free-fall horizontal air-momentum & steering branch (conserves ledge-drop speed, blocks mid-fall 180 turns).
  - Swept `0.015 m` touchdown test + `voidRescueY = -14 m` rescue back to last solidly grounded position via `TeleportTo`.
- VFX: `NikoFootDustVfx` (`Stylized/Locomotion Dust`), `NikoWindTearVfx` (`Stylized/Wind Tear`).
- Unit tests: `Assets/Scripts/Locomotion/Editor/LocomotionSystemTests.cs` (includes banking, jump arc, and gravity/free-fall/void-rescue parity tests).

### D. Exact RigelFrix Lighting, Shadows & Streamlined Weather (`Assets/Scripts/Lighting/`, `Assets/Scripts/VFX/`, `Assets/Settings/Lighting/`, `Assets/Prefabs/Lighting/`)
- Single weather & wind authority: `StylizedSceneLighting.Active` (`RigelFrixLightingRig.prefab`, `DefaultDaylightPreset.asset`, `F6` `StylizedWeatherTesterHud`).
- Dirty-gated steady-state fast path (`SettleClimate` returns `bool`, skipping redundant Light/Volume/RenderSettings/Fog writes when weather is settled).
- **Exact Three.js `Fair` lighting & shadow parity (calibrated in latest session):**
  - `StylizedEvaluateThreeBandRamp` multiplies direct sun by `shadowAtten` (`ramp * saturate(shadowAtten)`) so cast shadows cleanly reveal cool sky hemisphere tone.
  - `StylizedSampleHemisphereAmbient(normalWS)` evaluates exact Three.js `lerp(unity_AmbientGround, unity_AmbientSky, N.y * 0.5 + 0.5)` across Terrain, Props, Foliage, and Indirect Grass (avoiding Unity `SampleSH`'s ~25% upward darkening and eliminating terrain-vs-grass shadow seams).
  - Linear `sunColor` `(1.0, 0.96, 0.88)` converted via `.gamma` (fixing double-gamma yellowing); Trilight ambient scaled in linear space by `ambientBaseIntensity = 0.62`.
  - Three.js `1/π` BRDF intensities: `sun = 0.96`, `fill = 0.09`, `rim = 0.075`, `ambient = 0.62`, `sunShadowStrength = 0.88`, `basePostExposure = +0.06 EV`.
  - `SampleSceneProfile.asset`: `Tonemapping = Neutral`, `ColorAdjustments +0.06 EV / 0 contrast / 0 sat`, subtle `SplitToning` (`0.47,0.49,0.54` / `0.515,0.50,0.48`), `Bloom 1.24 / 0.26`, `Vignette 0.11`.
  - `PC_RPAsset.asset`: single tight `4096×4096` ortho shadow map (`m_ShadowDistance = 64`, `m_ShadowCascadeCount = 1`, `m_ShadowDepthBias = 0.015`, `m_ShadowNormalBias = 0.03`).
  - `RigelFrixSetupTool` auto-upgrader synced to these exact values so Unity focus never reverts them.
- **Natural grass/foliage wind & optimized weather VFX:**
  - `StylizedWindMapGenerator` generates a cached seamless `256×256` C2-smooth `_StylizedWindMap` sampled by `Assets/Shaders/Stylized/ShaderLibrary/StylizedWindField.hlsl` (shared by 3-segment curved grass cards & foliage canopies).
  - `StylizedRainSystem`: 100% GPU-procedural `Graphics.DrawMeshInstancedProcedural` (`StylizedRainDrop.shader`, 0 CPU drop loop, <=2 splash raycasts/frame).
  - `StylizedWindRibbons` (11-tap terrain glide + idle early-out) & `StylizedSunRays` (8-slice shadow-mapped beams, zero draw calls when `Rays <= 0.01`).
- Unit tests: `Assets/Scripts/Lighting/Editor/LightingSystemTests.cs`.

### E. Main Floating Island (`Assets/Scenes/Island.unity`, `Assets/Island/`, `Assets/Scripts/Island/`)
- Full `world-map.js` + `world-ground.js` + `world-island.js` floating island (v8) built natively via `IslandAssetLibraryBuilder` + `IslandSceneBuilder`:
  - `Stylized/Foliage Toon Lit` + `Island_FoliageAtlas.png` leaf-card canopies, beveled rocks, `RoundedBox` stairs/ruins/wood, Linear `Mesh.colors` painterly weathering, Linear `Island_GroundPaint.png`.
  - `IslandGrassField`: 3-segment curved blade cards (8 verts, 6 tris) in `12×12 m` `DrawMeshInstancedIndirect` chunks with zero-GC `Plane[6]` frustum pre-culling + 256×256 Niko foot-trample trail (`Stylized/Grass Trail`).
  - All 5 atmosphere layers wired: low-elevation cool tint (`-1.2..2.2 m`, strength `0.45`), quadratic warm lamp/campfire ground pools (`StylizedEvaluateLampPools` published by `IslandEnvironmentAnimator`), orthographic `Stylized/Sky Gradient` skybox, subtle camera-attached `IslandAtmosphereOverlay` (`Stylized/Atmosphere Screen Grade`), 140 GPU-instanced `IslandPollenMotes`, additive campfire/lantern/shrine halos + `Stylized/Rigel Star Flare`, and `NikoContactShadow`.
  - Niko spawns at `spots.landing`; `ColossusBoss` spawns at Northern Cove.

### F. Movement Gym & Colossus Boss (`Assets/Scenes/MovementGym.unity`, `Assets/Scripts/DevGym/`, `Assets/Characters/Boss/`, `Assets/Scripts/Boss/`)
- `MovementGym.unity`: PBR graybox test arena matching `world-dev-map.js` with `MovementGymHud` (speed bar, 180 marker, 10 station warps including Boss Spar Ring, Training Dummy).
- `ColossusBoss`: `ColossusBoss.fbx` (`2.44 m`, 22 Mixamo bones, `Stylized/Character Lit`), `ColossusBossConfig`, `ColossusBossAnimator`, `StylizedSkinnedSmear` (shared per-bone Bezier arm smear), `ColossusBossController` (Sekiro phased attacks, lock-on ring, hit detection, camera shake), `ColossusBossTests.cs`.

---

## 4. Verification Status at Handoff

### Already Verified (Passed)
- `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`:
  - `Assembly-CSharp-check OK` (**91 files**, 0 errors)
  - `Assembly-CSharp-Editor-check OK` (**25 files**, 0 errors)
- `NikoAnimationLibrary.asset` synced on disk (`VerifiedV28`, **45 native `.anim` clips**, including `Niko_ClimbHangOneHandL`/`R`, `Niko_GroundedTornadoKick`, `Niko_RunningFlipKick`, and `Niko_FlipKickRecovery`).
- Headless Blender 5.2 orthographic + side + 3/4 visual renders verified for Grounded Tornado Kick (`68f / 1.117s`), Mid-Air Aerial Bow-Draw Tornado Kick (`45f / 0.733s`), and `0.056°` max bone seam into `FlipKickRecovery`.

### Quick Play Mode Eye-Check on the New Machine
1. Open `Assets/Scenes/MovementGym.unity` and press Play:
   - **Tornado Kick & Recovery Stagger (`Key.K`):** Sprint until Evolved (faster cadence + lean), test Grounded Tornado Kick (`K` on ground) and Mid-Air Aerial Bow-Draw Tornado Kick (`Space` then `K` mid-air). Confirm recovery roll acts as a full stagger (cannot jump/roll/climb/steer until finished) and never phases into walls or rising ramps/terrains.
   - **Ledge Hanging & Hand IK:** Grab a ledge (`2.05m`–`2.60m`), verify directional input alone only shimmies/idles, sharp 90° corner traversal stays smooth, genuine endpoints settle into one-handed idle without invisible gripping, neutral `Space` / `Space + Forward` / `Space + Left/Right + Forward` pull up, and `Space + Away` performs the 180° push-off into `FallRun`.
   - Verify weighted midair steering/rotation and `R`/`X` ledge drop-off (`Logs/dev-session.log` has been reset to `0` bytes for clean Play Mode telemetry).
2. Open `Assets/Scenes/Island.unity` and press Play:
   - Confirm `Fair` (`09:30`) lighting, Niko Genshin cel shading + hair depth ink, `F6` weather HUD, sprint curve banking, and void-fall rescue.
3. Open **Window → General → Test Runner → EditMode** and run all suites (`CameraSystemTests`, `LightingSystemTests`, `LocomotionSystemTests`, `ColossusBossTests`).

---

## 5. Next Migration Milestones (Where to Pick Up Next)

1. **Player Combat & Weapons:**
   - Import `punch-combo.json` & `one-punch.json` clips + Flying Knee into `NikoAnimationLibrary.asset`.
   - Migrate Xiphos + Longsword weapon grips and combat state machine (combo chains, hitboxes via `NikoHitboxes`, arm/blade smear via `StylizedSkinnedSmear` / `PixelPassApplyVertexEffects`).
   - Wire combat hitstop flashes into `ScreenImpactDirector` + `CameraImpulseFeedback.AddShake`, rebind `ScreenImpactTestTrigger` off `F`, and connect player attack hit detection to `ColossusBossController` damage/stagger/death.
2. **Wardrobe UI & Interactive Stops:**
   - Wire a native Unity uGUI wardrobe switcher onto `NikoWardrobe` (swapping `Top`, `Bottom`, `Shoes`, `Cape` prefabs cleanly at runtime without breaking `NikoCloakPhysics` or `NikoSmoothOutlineNormals`).
3. **Audio & Polish:**
   - Footsteps (grass/stone/water), wind/rain ambience driven by `StylizedSceneLighting.Active`, combat impact SFX, and final Play Mode profiling pass.
