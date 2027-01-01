# Pixel_Pass — Complete Project, Codebase & Conversation Context Export (`6c6d475e-b15c-450e-a100-71a55e205729`)

> **Purpose:** Single-file master context document enabling any AI agent to immediately understand the **entire `Pixel_Pass` project**, its **full codebase/shader/asset/tooling architecture**, the **complete 27-day conversation history (`2026-12-05` → `2027-01-01`, 287+ user turns)** of conversation `6c6d475e-b15c-450e-a100-71a55e205729` (*"Handoff File Review And Continuation"*), and the **exact pushed state & next steps**.

---

## Table of Contents
1. [Executive Snapshot & Environment](#1-executive-snapshot--environment)
2. [Project Vision, Naming Standards, Workflow & Controls](#2-project-vision-naming-standards-workflow--controls)
3. [Standing Constraints, Hard-Won Gotchas & Rejected Approaches](#3-standing-constraints-hard-won-gotchas--rejected-approaches)
4. [Codebase Architecture & Domain Ownership Map (220 C# Scripts)](#4-codebase-architecture--domain-ownership-map-220-c-scripts)
5. [Active VFX Subsystems & Shader Catalog](#5-active-vfx-subsystems--shader-catalog)
6. [Character Assets, Rigging & Blender 5.2 / Python Pipeline (`Tools/`)](#6-character-assets-rigging--blender-52--python-pipeline-tools)
7. [Repository-Wide Attack Classification & Dodge Readiness Summary](#7-repository-wide-attack-classification--dodge-readiness-summary)
8. [Complete Chronological Conversation History (Turns 1–262)](#8-complete-chronological-conversation-history-turns-1262)
9. [Exact Working Tree, Stash & Live Turn 262 State (2026-12-31)](#9-exact-working-tree-stash--live-turn-262-state-2026-12-31)
10. [Immediate Next Steps & Open Roadmap](#10-immediate-next-steps--open-roadmap)

---

## 1. Executive Snapshot & Environment

| Field | Value |
|---|---|
| **Source Conversation ID** | `6c6d475e-b15c-450e-a100-71a55e205729` (*"Handoff File Review And Continuation"*) |
| **Conversation Span** | `2026-12-05T05:29Z` → `2027-01-01T10:05Z` (**287+ user turns**, 40+ compactions) |
| **Primary Repository** | `C:\Users\Rigel\Documents\PersonalGitHub\Pixel_Pass` (`https://github.com/titemalaaaki/Pixel_Pass.git`) |
| **Git Branches** | `main` (full project commit after `4e03c22`) & `code-only` (orphan read-only AI context snapshot < 25 MB, synced identically) |
| **Git Stash Backup** | `stash@{0}`: `pre-pull-backup-dec26-broadsmear-stepback-swordswingV2` (42 Dec 25–26 files backed up before pulling `4e03c22`) |
| **Sibling Reference Repo** | `C:\Users\Rigel\Documents\PersonalGitHub\RigelFrix.github.io` (Three.js Niko prototype — source of truth for original locomotion, lighting, weather, camera, island, boss) |
| **Local Sekiro Reference (Read-Only)** | `D:\Games\Sekiro - Shadows Die Twice` — strictly timing, pose, root-motion, and AI design study (`c5060` Owl Father, `c5400` Isshin, `c5100` Genichiro, `c1400` Ashina General, `aicommon`). **All shipped `Pixel_Pass` animations are authored originally in Blender 5.2.** |
| **Unity Version & Packages** | Unity **`6000.3.10f1`**, URP **`17.5.0`**, Cinemachine **`3.1.7`**, Input System **`1.20.0`**, Test Framework **`1.7.0`** |
| **Blender Version** | Blender **`5.2.3 LTS`** (`C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`) |
| **Host OS & Shell** | Windows (PowerShell 5.1 — use `;`, never `&&`; avoid POSIX utilities; check `$LASTEXITCODE`) |
| **Codebase Scale** | **220 C# scripts** (Runtime + Editor + EditMode Tests), **99 `.shader`/`.hlsl` files**, **43 `Tools/` scripts**, **3 scenes** (`MovementGym.unity`, `Island.unity`, `SampleScene.unity`) |
| **Canonical Persistent Memory** | `AGENTS.md`, `.agents/rules/core-memory.md` (single canonical core memory; `.cursor/rules/core-memory.mdc` was deleted), `.agents/rules/anim-migration-memory.md` |
| **Deep Reference Docs (`Docs/`)** | `session-handoff.md`, `migration-reference.md`, `animation-direction.md`, `character-blend-context.md`, `camera-migration-notes.md`, `stylized-shader-migration.md`, `pixelpass-architecture.md`, `conversation-export-since-last-pull.md` |
| **Workspace Skills (`.agents/skills/`)** | `unity-niko-migration`, `unity-niko-animation`, `unity-character-asset`, `blender-cel-character`, `blender-mcp-humanoid-animation`, `pixelpass-vfx-and-impact`, `pixelpass-unity-verify` |
| **Conversation Artifact** | `C:\Users\Rigel\.gemini\antigravity\brain\6c6d475e-b15c-450e-a100-71a55e205729\attack-classification-audit.md` (complete 23-attack audit) |

> **LIVE SNAPSHOT NOTE (`2027-01-01 18:05 +08:00`):** All Dec 31 VFX/Dummy work (including `Npc_2H_TurnaroundBackSlash`) AND all Jan 1 Niko dodge & 60fps directional dash overhauls (`DodgeStepFwd`, `DodgeStepFwdDiag`/`Mirror`, `DodgeStepLeft`, native `DodgeStepRight`, repurposed `DodgeStepBack`/`Mirror`, Free-Roam `DodgeStepFreeFwd`, neutral `{PerfectDuck, PerfectDuckAlt, PerfectSkidFwd}`, directional Perfect Skid) passed Blender `depsgraph` audits (`0` violations) and `Tools\compile-check.ps1` (`EXIT:0`), were approved by the user in Play Mode, and are committed & pushed to both `origin/main` and `origin/code-only`.

---

## 2. Project Vision, Naming Standards, Workflow & Controls

### 2.1 Art & Engineering Direction
1. **Normal Stylized URP Pipeline (Active):** Migrates Niko's movement-first stylized anime action/exploration game from `../RigelFrix.github.io` into Unity 6 URP (`Assets/Shaders/Stylized/`): **4× MSAA**, Genshin-style 2-tone cel character shading + clip-space albedo-tinted smooth welded-tangent outlines, 3-band world toon + camera see-through Bayer dither, full `world-climate.js` daylight/weather parity, shared Dylearn clouds/grass, and sibling `ScreenImpact` hit-impact frames.
2. **Archived PixelPass Pipeline (Preserved Untouched):** The original PixelPass 3D pixel-art look (`OutlinedPixelate`, `PixelPerfectGrid`, `CelCharacterLit`, `StylizedToonLit`) is **safely archived, never deleted**, under `Assets/PixelPass/` and `Assets/Settings/PixelPass_Archive/`.
3. **Developer-First Standard:** Every migrated system must be native and human-editable in the Unity Editor (scenes, prefabs, ScriptableObjects, materials, shaders, Inspector parameters, modular scripts) — zero AI-only maintenance dependencies or web-portfolio baggage.
4. **Animation Philosophy (`Docs/animation-direction.md`):** **Stylized Anime Action First** — bold sweeping 4-act choreography (wind-up coil → living hold → explosive payoff → recoil/recovery), grounded weight & planted feet (`Z ≈ 0.006 m`), restrained solid-body Squash & Stretch (`[0.90, 1.13]`), evaluated **primarily** from our **`45.71°` orthographic gameplay camera** (`initialYaw = 225°`, `fallbackOrthographicSize = 7.75`) via `Tools/niko_anim_camera_preview.py`.

### 2.2 Ethereal Star Naming & Reusability Standard
Established repo-wide in commit `7ae2d60` (Turn 186):
- **Zero global-namespace active scripts; never use `.Camera`** (use `.CameraRig`):
  - `EtherealStar.Character` (`.Editor`)
  - `EtherealStar.Locomotion` (`.Editor`, `.Tests`)
  - `EtherealStar.Combat` (`.Tests`)
  - `EtherealStar.Npc` (`.Tests`)
  - `EtherealStar.Boss` (`.Editor`, `.Tests`)
  - `EtherealStar.Vfx` (`.Editor`, `.Tests`)
  - `EtherealStar.Lighting` (`.Editor`, `.Tests`)
  - `EtherealStar.CameraRig` (`.Tests`)
  - `EtherealStar.ScreenImpact` (`.Editor`)
  - `EtherealStar.World.Island` (`.Editor`, `.Tests`)
  - `EtherealStar.DevGym` (`.Editor`, `.Tests`)
  - `EtherealStar.Diagnostics` (`.Editor`)
- **Responsibility-Based Decoupling:** Reusable systems (`Character*`, `KnockbackSmear*`, `HeavyGroundSkid*`, `MeleeImpact*`, `ProjectileCounter*`, `FootSkidMark*`, `FootDust*`, `SprintWindTear*`, `SeismicWave*`, `RadialWindWave*`, `SpeedBlitzSmear*`) must never depend on entity-specific controllers/configs; pass value structs (`KnockbackSmearSettings`, `HeavyGroundSkidSettings`) or interfaces (`ICharacterGroundStateProvider`, `IStanceTransitionParticipant`, `ICombatImpactReceiver`, `IDodgeableThreat`).
- **Keep Entity Identity Where Appropriate:** Entity-specific prefabs, models, clips, catalogs, and unique boss mechanics retain entity names (`Niko.prefab`, `Niko_Body.fbx`, `NikoAnimationLibrary.asset`, `NikoWardrobeCatalog.asset`, `ColossusBoss*`, `RegentStrike`, `RegentRiftVisual`).
- **Menus, Assets & Shaders:** Component/SO menus use `Ethereal Star/<Domain>/<Name>`; Editor menus use `Tools/Ethereal Star/...` (keep `Tools/Dev Log/...`). Shared SOs live in `Assets/Settings/<Domain>/` (`Default<System>Config.asset`, `<System>_<Variant>.asset`); entity assets in `Assets/Characters/<Entity>/`. Active shaders use `Shader "Stylized/<Effect>"`.
- **Serialization Hygiene:** Always move `.meta` files with assets (`git mv`), use `[FormerlySerializedAs("oldName")]` when renaming fields, and keep YAML `m_EditorClassIdentifier` synced to `Assembly-CSharp::<Namespace>.<Type>`.

### 2.3 Build, Compile, Shader & Play Mode Verification Workflow
1. **Mandatory Offline C# Compile Check (after every `.cs` edit):**
   ```powershell
   powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1
   ```
   Compiles `Assembly-CSharp` and `Assembly-CSharp-Editor` with Unity's bundled Roslyn (`csc.dll`). Must exit `0` with both `Assembly-CSharp-check OK` and `Assembly-CSharp-Editor-check OK`.
2. **Offline HLSL Shader Verification:** Compile modified `.shader` vertex/fragment entry points directly via `d3dcompiler_47.dll` (`vs_5_0` / `ps_5_0`, testing both `UNITY_REVERSED_Z` on and off where relevant) — require `hr=0x00000000`, `0` errors.
3. **Play Mode Debugging via `DevLog`:** Read `Logs/dev-session.log` (**Tools → Dev Log → Enabled**) directly instead of asking the user for Console pastebacks. API: `DevLog.Event/Action/Info/Warn/Section/Block`. Press `H` for `ScreenImpactDiagnostics.LogReport`.
4. **Live Unity Editor Lock Rule:** Never launch Unity `-batchmode` against the live project directory while Unity GUI Editor is open (`Library/UnityLockfile`). Always distinguish **offline compile-verified** vs **live Unity Test Runner / Play Mode verified** in status reports.

### 2.4 Complete Controls & DevGym Hotkey Map (`MovementGym.unity`)

| Input | Context | Action |
|---|---|---|
| `WASD` | Global | Camera-relative movement (Jog `4.6 m/s` Unarmed; `4.05 m/s` Armed) |
| `Shift` (hold) | Unarmed | Run (`8.5 m/s`) → Evolved Sprint (`10.5 m/s` after `0.65 s`) |
| `Shift` / `F` | Lock-On Unarmed | Perfect Dodge (Neutral: Duck/DuckAlt/Limbo; Directional: Skid / Perfect Step / Macaco Handstand-Dive) → opens **Dodge Drive** (`1.45 s`); mistimed → `CenterBlock` |
| `Shift` | Armed | Compact grounded defensive roll (`0.55×` distance = `2.09 m`); locked `CenterBlock`; no Evolved Sprint or Dodge Drive |
| `Space` | Global | Jump (Standing / Walk / Run-Sprint 50/50); Ledge Hang (`PullUp` toward/neutral, `180° PushOff` outward); Lock-On Unarmed + **Dodge Drive** + Perfect Timing → Neutral `LockPerfectJump` (Backflip) / Directional `LockDiveTwistFlip` → Mid-Twist-Flip `Space` = 3-Phase Fast Corkscrew Drill, `F` = Perfect Dive-In Roll |
| `R` | Unarmed Run/Sprint | Forward Roll; drops from Ledge Hang (`X`/`Ctrl` also drop) |
| `Tab` | Global (safe states) | **Toggle Dual Combat Discipline** (`Unarmed Mobility` ↔ `Armed Defense` equipping `WeaponDef_RunedCleaver.asset`; rejected mid-air/attack/ledge/climb/parry-recoil with zero delayed queuing) |
| `LMB` | Unarmed | Grounded Nuke Punch (`DekuSmashPunch` + active Screen Impact when `testLmbAnimeImpactPunch = true`) OR 3-Hit Kick Combo (`LowKick → HighKick → ComboTornadoKick`); Airborne near counterable projectile + `WASD + LMB` → **Aerial Perfect Counterattack** |
| `LMB` | Armed | 3-Hit Sword Combo (`SlashRightToLeft` → `SlashRisingBackhand` → `HeavyOverheadFinisher`), or **Deflect Counter-Slash** inside `0.65 s` Perfect Deflect window |
| `RMB` | Unarmed | Camera yaw orbit drag |
| `RMB` / `C` | Armed | **Sekiro Precision Parry / Deflection** (frame-0 parry, Perfect Deflect, Late Guard, anti-spam decay) |
| `Alt + RMB` | Armed | Camera yaw orbit drag (survives `Alt` release mid-drag) |
| `MMB` / `T` | Global | Lock-on toggle (`18 m / 18°`); empty `MMB` aims character + camera behind ground click without walking |
| `Scroll Wheel` | Global | Camera zoom (`0.7×–1.7×` @ `14/s` via `CameraZoomController`) |
| `K` / `U` / `J` / `Y` | DevGym Player Debug | `K` 3-Hit Kick Combo (triggers `ImpactShockwaveHitDriver`), `U` Tornado Kick, `J` Plain Punch, `Y` Backflip360 (moved off `B` to fix Dummy collision) |
| `1` / `Z` | DevGym VFX Preview | **Wind Move 1** — Piercing Wind Thrust (`WindMove1GymTrigger`) |
| `2` / `G` (`Shift+2/G`) | DevGym VFX Preview | **Anime Punch Impact VFX** — Standard Dash Punch / Heavy Finisher (`AnimePunchImpactGymTrigger`) |
| `3` / `O` (`Shift+3/O`) | DevGym VFX Preview | **Radial Wind Wave** — Explosive Takeoff Wave / Landing Brake + HUD button for Wave + Dummy Smear (`RadialWindWaveGymTrigger`) |
| `V` / `B` / `P` / `N` / `F10` | DevGym Combat Dummy | `V` toggle passive/sparring, `B` `DoubleSpinSlash` (2H Odachi), `P` `ChargedPierce` (2H Speed-Blitz + WindMove1 + RadialWindWave v7 + SpeedBlitzSmear), `N` cycle weapon loadout, `F10` toggle Soulslike AI *(proposed `L`: `TurnaroundBackSlash`)* |
| `F6` / `F7` / `F8` / `F9` | DevGym Utilities | `F6` Weather Tester HUD, `F7` 15-Bone Hitbox Wireframe, `F8` Toggle `TestMissileDrone` (Giant Cube), `F9` Toggle `TestGunnerRobot` (Continuous Bullets) |
| `M` / `H` | Diagnostics | `M` cycle `MeleeImpactStyle` (`AnimeVefectsHybrid` → `OriginalAnime` → `VefectsOverview`), `H` dump `ScreenImpactDiagnostics` |

---

## 3. Standing Constraints, Hard-Won Gotchas & Rejected Approaches

### 3.1 Gameplay, Animation & Rig Invariants (Never Repeat)
- **Source clip is the truth:** Measure exact frame count, FPS (30 vs 60), plant windows, root travel, and heading before coding. Never use playback speed multipliers to "fix" pacing.
- **One shared clock:** Pose, root travel, and root yaw must sample the exact same normalized clock (`Playables` / deterministic time scrubbing). Preserve quaternion hemisphere continuity (`dot >= 0`).
- **No runtime hand IK for climbing or 2H dummy grip:** Climbing hand IK caused artifacts in RigelFrix; runtime 2H Left-Arm Hilt IK (`ApplyTwoHandedLeftArmHiltIk`) was **explicitly removed** (`useTwoHandedGripIk = false`) because it fought Blender-authored full-body 2H↔1H poses. Only contact-only `CharacterLedgeHandIK` is used on ledge hangs.
- **No delayed input queues:** `jumpBufferT`, `rollBufferT`, `mantleQueued`, and Armed/Unarmed `[Tab]` toggles during locked states are strictly rejected immediately — never queued to fire late.
- **No walking 180° turn animation or walking arc turns:** Explicitly tested across 6 iterations and removed in Turn 62; walking reversals are direct without stagger, and arc steering/carving only triggers at run/sprint speeds.
- **No forcing short walls into overhead hang:** Full hang requires `lipOffsetY ≈ 1.7335 m`; shorter obstacles route directly to `LedgeVaultController` or height-matched pull-up.
- **Climbing stays cleanly separated & disabled by default:** `LedgeHangController` (active) and `LedgeVaultController` (active) are separated from `ClimbTraversalController` (`enableClimbing = false`, recoverable). Pull-up from hang (`enableLedgePullUp = true`) and 180° Push-Off + ledge-to-ledge catch are both active.
- **No idle auto-camera-facing, no click-to-move, no separate normal-landing clip (`applyLandCushion` spring only), no leg-mask mixing across incompatible hips, never assume wardrobe/cape bone maps stay immutable.**
- **Combat Dummy visual identity:** Keep `CombatDummy_XBot` and `OdachiGreatsword` crisp (`enableAttackMotionBlur = false`, `StylizedSkinnedSmear` removed from dummy); use `CombatSpeedLinesVfx` + `WindMove1Runner` + `RadialWindWaveRunner` + localized `SpeedBlitzSmearDriver` during `ChargedPierce`.
- **Hit-Confirmed Slash visual rule:** `HitConfirmedSlashVfx` MUST stay strictly the **original straight-line piercing impact slash**, midpoint-centered on exact `HitPoint`, matching swing direction, cleanly isolated from the curved `SwordSlashVfx` (Gilded Brush / Classic).
- **Perfect Dodge VFX rules:** Perfect Dodge shockwaves are permanently removed; `StylizedWindRibbons` is strictly aerial-dodge-only; `CharacterMangaMotionDeformController` is strictly opt-in (`allowAutoLocomotionTriggers = false`, active ONLY during `ProjectileCounterController.IsSpinning`).

### 3.2 Unity 6 / URP 17 / Shuriken / Shader Gotchas Discovered in This Session (CRITICAL)
1. **Unity 6 Shuriken `Float32` `mesh.colors` → `Color32` Cobalt-Blue Bug (`RadialWindWave` v5 Root Cause):**
   - Setting `mesh.colors = Color.white` writes 16-byte `Float32` RGBA (`1.0f = 0x3F800000`). Unity 6 Shuriken `ParticleSystemRenderer` (`Mesh` mode + `Color` vertex stream) interprets mesh color bytes as `UNorm8x4` (`Color32`): `0x00, 0x00, 0x80, 0x3F` = **`(R=0, G=0, B=0.502, A=0.247)`** — turning every white mesh 25%-alpha cobalt blue!
   - **Rule:** Never populate `mesh.colors` on procedural particle meshes used by Shuriken, set `useMeshColors = false`, and set `enableGPUInstancing = false` on Shuriken emitters using custom streams.
2. **Unity Shuriken `Custom1XYZW` Stream-Packing Shift (`RadialWindWave` v4 / `WindMove1` v10 Root Cause):**
   - Using `[Position, Normal, Color, UV, Custom1XYZW]` **without `UV2`** causes Unity to pack `Custom1.xy` into `TEXCOORD0.zw` and `Custom1.zw` into `TEXCOORD1.xy`!
   - **Rule:** Always declare `[Position, Normal, Color, UV, UV2, Custom1XYZW]` in `ParticleSystemRenderer.SetActiveVertexStreams` AND declare `float4 uv0 : TEXCOORD0; float4 custom1 : TEXCOORD1;` in the HLSL vertex input so `Custom1.xyzw` always lands intact in `TEXCOORD1.xyzw`.
3. **Orthographic DX11 Depth Fade (`UNITY_REVERSED_Z`):**
   - Our gameplay camera is orthographic (`unity_OrthoParams.w > 0.5`). Standard URP `LinearEyeDepth()` breaks under orthographic projection. Always branch on `unity_OrthoParams.w > 0.5` and explicitly handle `UNITY_REVERSED_Z` when remapping raw `_CameraDepthTexture` between `_ProjectionParams.y` (near) and `_ProjectionParams.z` (far).
4. **URP `SplitToning` Blue Amplification in Linear Space:**
   - `SampleSceneProfile.asset` has cool blue `SplitToning` shadows (`{0.47, 0.49, 0.54}`). Even mildly cool-gray/slate shadow or outline colors get squared in Linear space and amplified by `SplitToning` into dark navy/blue. Keep pure-white anime wind/smoke shadows and outlines strictly warm-neutral white/silver (`(1.0, 1.0, 0.99)` / `(0.95, 0.95, 0.95)`), and keep `_WhiteBoost <= 1.22` (strictly below `SampleSceneProfile.asset`'s `1.24` Bloom threshold).
5. **DX12 Unbound `TEXCOORD1` / `COLOR` on `Graphics.DrawMesh`:**
   - Never detect Shuriken vs `Graphics.DrawMesh` by testing `abs(custom1.w)` (unbound `TEXCOORD1.w` defaults to `1.0` on DX12). Use an explicit `_UseMpbOverride` float property (`>= 0.5`) and guard `COLOR` similarly.
6. **URP 17 `_CLUSTER_LIGHT_LOOP` & Shader Hygiene:**
   - Initialize `InputData` (including `normalizedScreenSpaceUV`) before URP 17 additional light loops. Never `UsePass` URP Lit shadow/depth passes. Allocate `MaterialPropertyBlock` in `Awake()` (never field initializers).
   - Never add a second `ScreenImpactRendererFeature`, and never move it to `AfterRendering` (must stay `AfterRenderingPostProcessing + 1`).
   - Never write `Camera.orthographicSize` while `PixelPerfectGrid` drives size (go through `CameraZoomController`).
7. **Unity `[InitializeOnLoad]` Editor Setup Tool Safety:**
   - Never trigger `EditorSceneManager.OpenScene(..., Additive)` inside `OnSceneOpened` without ignoring `OpenSceneMode.Additive` + a session/re-entrancy guard (otherwise Unity enters an infinite 20 Hz refresh loop — solved in Turn 26/27).
   - Always use persistent `EditorApplication.update` polling + `playModeStateChanged` (`EnteredEditMode`) re-arming with strict `Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode` guards (one-shot `delayCall` silently skips during compilation/Play Mode transitions, and calling `MarkSceneDirty` during Play Mode throws `InvalidOperationException`).
   - Add scene-presence self-healing checks (don't trust version dotfile markers alone if an already-open stale scene overwrote disk after `git pull`).
8. **Strict Image-Gen Rule for 2D Smoke/Wind Strips:**
   - Never generate primary 2D smoke/wind strip artwork with procedural `numpy`/`Pillow` circles/Perlin noise. Use a real image-generation tool for raw art (`Textures/Raw/`) and Python strictly for post-processing, seamless seam blending, and R/G/B/A channel packing.
9. **Workflow & Reply Contract:**
   - Use Cursor/Antigravity (never Windsurf). Concise, direct English (no Tagalog); clickable `file://` links with forward slashes; never end with `"I can…"` or use `"If you want"`; patch `.agents/rules/core-memory.md` in-place only for lasting architectural changes; **never modify `Docs/session-handoff.md` unless explicitly requested**.

---

## 4. Codebase Architecture & Domain Ownership Map (220 C# Scripts)

### 4.1 Core Player & Combat Architecture (`EtherealStar.Combat`, 22 Runtime + 3 Editor Test files)
- **Single-Owner Stance & Centralized Input Arbitration (`bff05ba..f5e6d2e`):**
  - `CharacterCombatStanceController` (`-530` execution order): Derives `CharacterCombatStance.Unarmed` / `Armed` strictly from `CharacterEquipmentController.HasEquippedWeapon`. Owns `TryToggleWeapon()`, validates safe transitions via registered `IStanceTransitionParticipant`s (`CharacterLocomotionController`, `CharacterParryController`, `CharacterWeaponCombatController`), clears parry/sword state on unequip/swap, and records `LastTransitionRejectReason`.
  - `CombatStanceCapabilityProfile` (`CombatStanceCapabilities` struct + optional SO + `IStanceTransitionParticipant` / `StanceTransitionValidation`, zero `Combat → Locomotion` circular dependency):
    - **Unarmed Mobility (all `1.0×`):** Full walk/run/Evolved Sprint, Dodge Drive, double-tap sprint evolution, Perfect Dodge, Handstand Dive (`DodgeMacaco`), aerial dodges (`LockDiveTwistFlip`, `LockPerfectJump`, `LockAirCorkscrew`, `LockAirEvade`), wall jump, ledge hang/pull-up/push-off, vault, climb, unarmed combos, aerial projectile counterthrow.
    - **Armed Defense:** Controlled walk (`0.88×` = `4.05 m/s`), combat run cap (`0.68×` = `5.78 m/s`, below `6.0 m/s` 180-stagger threshold), lock strafe (`0.90×`), snappy accel (`1.15×`) & turn (`1.25×` / `1.18×` lock), normal jump, compact grounded defensive roll (`0.55×` = `2.09 m`), locked `CenterBlock`, 3-hit sword combo, Precision Parry / Perfect Deflect / Late Guard / Deflect Counter-Slash. Hard-blocks parkour, Evolved Sprint, Dodge Drive, aerial dodges, unarmed combos, and aerial counterthrow at every controller entry point.
  - `PlayerInputRouter` (`-540`) + `ICameraOrbitInputSource` / `CameraOrbitInputRegistry`: Single arbiter of `[Tab]` toggle (runs before same-frame mouse arbitration for 0-frame lag), `LMB`, `RMB`, `Alt+RMB`, and `C`. Eliminates competing `RMB` polling between camera orbit and Armed parry.
  - `CharacterCombatCoordinator`: Routes `LMB` / `[K]` by stance (Armed → `CharacterWeaponCombatController`, Unarmed → `CharacterAttackController`).
  - `CharacterEquipmentController` + `HumanoidWeaponMount` + `WeaponDefinition` (`WeaponDef_RunedCleaver.asset`, `WeaponDef_OdachiGreatsword.asset`) + `WorldWeaponPickup` (preserved reusable; DevGym sets `enableWorldPickupInput = false`, `enableDropInput = false`, `showPickupHudPrompt = false`, `defaultToggleWeapon = WeaponDef_RunedCleaver.asset`).
- **Armed Sword Combat & Sekiro Precision Parry:**
  - `CharacterWeaponCombatController`: 3-hit combo (`SlashRightToLeft`, `SlashRisingBackhand`, `HeavyOverheadFinisher`) + `DeflectCounterSlash` (guaranteed crit `55` dmg + heavy stagger inside `0.65 s` Perfect Deflect window). Drives `SwordSlashVfx` + `HitConfirmedSlashVfx`.
  - `CharacterParryController` + `ParryConfig` (`DefaultParryConfig.asset`) + `CombatParryContract` (`ICombatDeflectableAttacker`, `DeflectionReactionPayload`) + `ParryDeflectionFeedbackVfx` + `CharacterSwordPoseDriver`: Frame-0 parry, Perfect Deflect (posture dmg `0.62/1.20`, pushback `4.5/7.6 m/s`, sparks, hitstop, `0.65 s` counter window), Late Guard + recoil, anti-spam decay.
  - `SweptBladeCollisionUtility` (1245L): Subdivided swept blade segment (`BladeBase → BladeTip`) tested strictly against 15-OBB `CharacterHitboxes` or Unity colliders (fixed false-positive hit confirmation in Turn 221).
  - `CombatHitResolver`, `CombatTargetEntity` (HP/shield/faction contract — currently used in tests, not yet attached to scene prefabs), `CombatImpactContract` (`ICombatImpactReceiver`, `ConfirmedCombatHit`, `SecondOrderSpring3`), `CombatImpactDummyResponder`.
- **Unarmed Combat & Aerial Counterthrow:**
  - `CharacterAttackController` (3087L) + `CharacterAttackAnimeKinematics`: Grounded 3-Hit Kick Combo (`LowKick → HighKick → ComboTornadoKick`), Evolved-Sprint Tornado Kicks (`GroundedTornadoKick/Alt`, `RunningFlipKick/Alt`), and 84f `DekuSmashPunch` (Meteor Smash with single-frame `CombatImpactTargetResolver` confirmed-hit capsule at `f48`, post-impact downward fall into stationary `HardLand`; `testLmbAnimeImpactPunch = true` routes grounded Unarmed `LMB` to Nuke Punch).
  - `ProjectileCounterController` (1896L): Airborne `WASD + LMB` intercept of `ICounterableProjectile` → Stage 0 flank intercept → Stage 1 `540°` diagonal spin (only active consumer of `CharacterMangaMotionDeformController`) → Stage 2 timed tangential whip-throw (`PerfectCounterThrow` at `≥46–48 m/s`, or `PerfectCounterSlip` on missed release).

### 4.2 Locomotion System (`EtherealStar.Locomotion`, 27 Runtime + 2 Editor files)
- **Orchestrator & Config/State:** `CharacterLocomotionController` (4069L, implements `IStanceTransitionParticipant` & `ICharacterGroundStateProvider`), `CharacterLocomotionConfig` (`DefaultCharacterLocomotionConfig.asset`), `CharacterLocomotionState` (`ActiveCapabilities`), `PlayerMotor`, `AnimatorLocomotionBridge`, `CharacterAnimationDriver`, `CharacterAnimationLibrary` (`NikoAnimationLibrary.asset`, 95+ clips), `PoseInertiaBridge` (`CharacterStrideClock`).
- **Physics & Hitboxes:** `CharacterMoveCollider` (RigelFrix flat-bottom cylinder `r=0.36 m, h=2.15 m`, `0.45 m` ground / `0.26 m` air step-up, 2-pass depenetration), `CharacterGravityPhysics` (exact RigelFrix ballistics, coyote time `120 ms`, `fallGravity = 28`, void rescue).
- **Modular Move Controllers:**
  - `MoveDirectionClassifier` (`direct-180` vs smooth `arc`; arc disabled during walk/jog and lock-on).
  - `MoveTurn180Controller` (sprint/run `>= 6.0 m/s` 180° root-motion turn; preserves evolved sprint across `0.65 s` recovery).
  - `MoveStopController` (evolved-sprint authored stop `stop` / `stop-mirror`).
  - `MoveJumpController` (3 stride-mirrored tiers: `JumpIdle`, `JumpWalk`, 50/50 `Jump`/`JumpBig`; stripped vertical lift; weighted air control `airAccel=8.5`, `airSteerRate=2.3`).
  - `MoveLandingController` (`normal` additive `applyLandCushion` spring vs `MediumLand` vs `HardLand`).
  - `MoveRollController` (Free-roam `R` run/sprint roll; Lock-On `WASD + Space` combat roll; Armed compact `0.55×` defensive roll).
  - `MoveDodgeController` (1798L) + `IDodgeableThreat` (`DodgeThreatRegistry`) + `PerfectDodgeFollowUpHud` (`220×28 px` flat bar):
    - Grounded Lock-On `F`/`Shift` Perfect Timing: Neutral → `DodgeDuck`/`DodgeDuckAlt`/`DodgeLimbo` (+ mirrors); Directional → 3-way pool (`PerfectSkid`, `DirectionalStep`, `PerfectMacaco` 2-stage sideways cartwheel round-off → backflip). Mistimed → `CenterBlock`.
    - **Dodge Drive (`1.45 s`):** Unlocks Lock-On `Space` parry-timed airborne dodges: Neutral `Space` → `LockPerfectJump` (reworked `Backflip.fbx` split-whip); Directional `WASD + Space` → `LockDiveTwistFlip` (`54f`).
    - Mid-Twist-Flip two-way perfect branches: `Space` → **3-Phase Fast Corkscrew Drill** (`LockAirCorkscrewStart` `14f` → `LockAirCorkscrew` `13f` `5.0 rev/s` indefinite loop under `corkscrewLaunchVelY = 16.5` & full `fallGravity = 28` → `LockAirCorkscrewLand` `35f`); `F` → **Perfect Dive-In Roll** (`LockDiveRoll` `64f`).
  - **Separated Traversal:** `ClimbSurfaceProbe` (shared geometry), `LedgeHangController` (2205L: `Grab`, `Hang`, `Shimmy`, `90° Corner`, `PullUp`, `180° PushOff` + ledge-to-ledge catch, contact-only `CharacterLedgeHandIK`), `LedgeVaultController` (low obstacles `0.42–1.05 m`), `ClimbTraversalController` (`enableClimbing = false` by default, recoverable).
  - **Procedural / IK:** `CharacterFootIK` (grounded 2-bone, disabled in aerial/root-motion/180), `CharacterHeadAim` (live 3D lock-on head tracking, yields during dodges/specials), `CharacterProceduralPose` (banking, spring cushion).
- **Importer:** `NikoJsonClipImporter` (1919L) converts `Assets/Characters/Niko/Data/*.json` (RH Three.js → LH Unity Generic `.anim` + sagittal mirrors + root/yaw curves) into `NikoAnimationLibrary.asset`.

### 4.3 Humanoid NPC Stack (`EtherealStar.Npc`, 5 Runtime + 1 Editor Test file)
Independent Soulslike humanoid opponent foundation (zero dependency on player locomotion or `ColossusBoss`):
- `HumanoidNpcCombatConfig` (`DefaultSparringDummyConfig.asset`): `NpcWeaponHandlingStyle.TwoHanded`, `allowMixed1HAnd2H = false`, `WeaponDef_OdachiGreatsword.asset` (`1.96 m` curved katana/odachi). Active attacks:
  1. **`DoubleSpinSlash`** (`[B]`, `144f / 2.40 s @ 60fps`, adapted from Sekiro `c5060` `3048`): 2-hit (`NpcHitWindow` Hit 1 `f32–40` + mid-air hover-brake coil + Hit 2 cleave `f74–82`), `SwordSlashVfx` + `CombatSpeedLinesVfx` (arc tangent needles).
  2. **`ChargedPierce`** (`[P]`, `102f / 1.70 s @ 60fps`, overhauled from Sekiro `c5060` `3033`): grounded 2H rail-lance coil (`f0–f34`) → airborne speed-blitz hop (`f35–f50`, `>= 0.44 m` gap, `~43 m/s`, `+8.60 m` lunge) → drop-in 2H impale (`f50–f66`) → recovery. Drives **unified 4-beat VFX**: `WindMove1Runner` (`f30.2` inward inhale → `f35.7` Beat 2 wind blast + Voronoi floor cracks + flying chunks + restrained scour marks + `0.11` takeoff shake), `RadialWindWaveRunner` `v7` (`f35.5` explosive `1.12×` takeoff Mach cone + `f49.5` compact `0.66×` brake collar), `SpeedBlitzSmearDriver` (`f35.5–f48.5` localized spiky smear + 4 directional blur ghosts + 4 streaks), and `CombatSpeedLinesVfx` (blitz corridor needles). `enableBlitzGroundBreak = false`, `enableAttackMotionBlur = false`, `useTwoHandedGripIk = false`.
  3. **`TurnaroundBackSlash`** *(In Progress — Turn 262)*: 96f / `1.60 s` 2H Odachi rear-punish cleave (adapted from Sekiro `c5060` `3028`) + rear-cone AI + TAE-style `NpcTurnTrackingWindow`.
- `HumanoidNpcBrain`: State machine (`Idle`, `Approach`, `CombatStrafe`, `TurnInPlace`, `Attacking`, `DeflectedRecoil`, `Staggered`). *(Known gap identified in Turn 261: lines 255/266 currently force `TurnInPlace` at `>= 52°` and gate all attacks to `<= 36°`, to be upgraded for rear-cone `TurnaroundBackSlash`.)*
- `HumanoidNpcMotor`: Movement authority (`AiMotor`, `AttackDisplacement`, `StaggerRecoil`).
- `HumanoidNpcAnimationDriver`: 2D 8-way BlendTree + Layer 1 `CombatStanceLayer`; runtime 2H Left-Arm Hilt IK removed from `LateUpdate`.
- `HumanoidNpcCombatExecutor`: Multi-hit `NpcHitWindow` swept-blade detection (`allowDevProximityFallback = false`), `IDodgeableThreat`, `ICombatDeflectableAttacker`, `ICombatImpactReceiver`, drives `SwordSlashVfx`, `HitConfirmedSlashVfx`, `CombatSpeedLinesVfx`, `WindMove1Runner`, `RadialWindWaveRunner`, `SpeedBlitzSmearDriver`, optional `BlitzGroundBreakVfx`.

### 4.4 Colossus Boss (`EtherealStar.Boss`, 5 Runtime + 2 Editor files)
- `ColossusBossController` (1339L), `ColossusBossAnimator` (procedural rest-frame quaternion rig animation + heavyweight skid-coupled stagger), `ColossusBossConfig` (`DefaultColossusBossConfig.asset`), `RegentStrike` (5 attacks: `HighSweep`, `ReturnSweep`, `DiagonalRake`, `OverheadSlam`, `RiftStomp`), `RegentRiftVisual` (drives reusable `SeismicWaveVfx` + `SeismicWave_BossStomp.asset`; legacy `GeoEarthAscend*` retired).
- Implements `IDodgeableThreat` and `ICombatImpactReceiver`. Giant-scale Elden Ring attack commitment; confirmed Nuke Punch triggers `ForceHeavyStaggerOverride` (`8.2 m` knockback, `1.75 s` heavy stagger) driving `HeavyGroundSkidVfx` (single continuous crater + 96 procedural opaque 3D lifted ground cube slabs) and `KnockbackSmearVfx` (`KnockbackSmear_SpikyStreak.asset` + one-sided directional motion blur).
- Present in both `MovementGym.unity` (giant-scaled sparring arena) and `Island.unity` (Northern Cove).

### 4.5 Camera, Character, Lighting, Island & DevGym
- **`EtherealStar.CameraRig` (14 Runtime + 1 Test):** Pure RigelFrix `GameCameraController` (`45.71°` pitch, `225°` yaw, `6–18/s` follow, `keepInFrame`, bounded cursor peek, no wall pull-in, no auto lock-on zoom), `CameraContextDirector` + `CameraContextMath` + `CameraContextSettings`, `CameraInputHandler` (respecting `PlayerInputRouter` via `ICameraOrbitInputSource`, fixed Unity 6 `±1.0` scroll-wheel normalization), `CameraZoomController` (`0.7×–1.7×` @ `14/s`), `CameraTargeting` (`MMB`/`T`), `CameraImpulseFeedback` (unsnapped shake + landing dip), `CameraOcclusionBroadcaster` (`_PixelPassPlayerViewPos`).
- **`EtherealStar.Character` (9 Runtime + 4 Editor):** `CharacterRigController`, `CharacterWardrobe` + `CharacterWardrobeCatalog` (`NikoWardrobeCatalog.asset`: Top, Bottom, Shoes, Cape), `CharacterCloakPhysics` (5×4 `Cape{c}_{k}` spring chains), `CharacterEyeController`, `CharacterContactShadow`, `CharacterHitboxes` (15 Mixamo bone OBBs + live cylinder + `F7` wireframe), `SmoothOutlineNormals` (welded-tangent smooth outline vectors). Sample setups: `RigelFrixSetupTool`, `BaseFemaleSampleSetupTool`, `MiorineSampleSetupTool`.
- **`EtherealStar.Lighting` & `EtherealStar.World.Island`:** `StylizedSceneLighting` + `StylizedLightingPreset` (`DefaultDaylightPreset.asset`, exact Three.js `1/π` BRDF & `world-climate.js` parity, `Fair`/`Cloudy`/`Rain`/`Storm`/`Golden`/`Overcast`), `StylizedRainSystem` (GPU-instanced), `StylizedSunRays` (8-slice single-tap IGN), `StylizedWeatherTesterHud` (`F6`). `Island.unity` built from modular assets/prefabs (`Assets/Island/`) via `IslandMeshFactory` + `IslandAssetLibraryBuilder` + `IslandSceneBuilder`, with `IslandGrassField` (GPU-instanced), `IslandEnvironmentAnimator`, `IslandAtmosphereOverlay`, `IslandPollenMotes`.
- **`EtherealStar.DevGym` (9 Runtime + 7 Editor):** `MovementGymBuilder` (RH→LH `(z, y, x)` exact RigelFrix gym parity + `MovementGymCameraSettings.asset`), `MovementGymHud` (native uGUI `.dev-gym-badge` replica + `[ARMED]/[UNARMED]` badge + station warps + `[Tab]` legend), `MovementGymPlayerDebugController`, `PlayerArchitectureSetupTool` (organizes `Player/CombatVfxRig`, sets DevGym `[Tab]` toggle mode), `CombatDummySetupTool` (`V49`), `CombatSparringDummyController`, `TestMissileDrone` (`[F8]`, `2.15 m` plain cube @ `38 m/s`), `TestGunnerRobot` (`[F9]`, continuous `0.65 m` cube bullets @ `42 m/s`), `TestCubeMissile` (`IDodgeableThreat` + `ICounterableProjectile`).

### 4.6 Screen Impact (`EtherealStar.ScreenImpact`, 8 Runtime + 2 Editor)
- Single sibling URP Renderer Feature (`ScreenImpactRendererFeature`, `AfterRenderingPostProcessing + 1`) — never add a second feature.
- 3-Pass Single-Blit `ScreenImpactFilter.shader` + `ScreenImpactFrame.hlsl` + `ScreenImpactSilhouette.shader`:
  - Pass 0: Legacy tint/grade/silhouette.
  - Pass 1: **`HitImpact_AnimeVefectsHybrid.asset`** (active default) & **`HitImpact_AnimePunch.asset`** (`OriginalAnime`). Hybrid cadence: Phase 1 behind-character wedge/corona + sharp silhouettes + pinpoint fist spark + 4-edge star → Beat 2A Vefects-readable warped color-inverted 3D characters + polar torn cyan-tip streaks → Beat 2B brief stark 2-tone B&W manga impact frame → Beat 3 jagged white shock-wipe with `animeDirectionalBlurCohesion` (10-tap IGN punch-axis blur handing off into Boss knockback at `1.22×`).
  - Pass 2: **`HitImpact_VefectsOverview.asset`**.
- `M` cycles all 3 styles live in `MeleeImpactVfxDriver`. `Assets/Vefects/` remains completely untouched (read-only reference only).

---

## 5. Active VFX Subsystems & Shader Catalog

### 5.1 Major Active VFX Packages (`Assets/VFX/` & `Assets/Scripts/VFX/`)

| System | Folder / Key Scripts | Trigger / Owner | Current Version & Highlights |
|---|---|---|---|
| **Radial Wind Wave (`v7`)** | `Assets/VFX/RadialWindWave/`, `RadialStripRingMeshBuilder`, `RadialWindWaveRunner`, `RadialWindWaveSetupTool`, `RadialWindWaveGymTrigger` | `[3/O]` / `Shift+[3/O]` standalone; `ChargedPierce` (`[P]`) `f35.5` (`1.12×`) & `f49.5` (`0.66×`); **replaces legacy punch radial wave** in `CombatImpactReleaseVfx` | Image-generated seamless `2048×512` R/G/B/A strips (`Raw_WindTear_InnerStrip`, `Raw_AirDustSkirt_OuterStrip` via `Tools/pack-radial-wind-strips.py`); unwelded `56×6` vertical aerodynamic Mach-cone (`V=0` narrow lip at `+Z`, `V=1` wide ragged skirt at `-Z`); `Stylized/Radial Smoke Ring` (ortho `UNITY_REVERSED_Z` depth fade, unscrolled-`V` top guard, `IS_FRONT_VFACE`, zero `mesh.colors`, `UV2+Custom1XYZW`, pure anime white, Frame-1 87% `EaseOutExpo` burst, zero-pop fade `alpha=0` at `t=0.94`, `~3.17 m / 4.12 m` peak radius). |
| **Speed-Blitz Smear (`v7`)** | `SpeedBlitzSmearDriver.cs`, `Assets/VFX/RadialWindWave/Shaders/StylizedSpeedBlitzSmear.shader` | `ChargedPierce` (`[P]`) `f35.5 → f48.5` on `CombatDummy` + HUD preview button | Zero-GC pooled `BakeMesh` ring buffers per SMR: Layer A (`3` spiky velocity-extruded trailing smear meshes along `-blitzDir`), Layer B (`4` staggered directional blur ghosts at `0.18/0.42/0.75/1.15 m` with `1.25×→1.85×` shutter stretch & exponential alpha decay), Layer C (`4` tapered world-space streak ribbons). Zero permanent material mutation; instant clean reset on end/cancel/disable. |
| **Wind Move 1 (`v10`)** | `Assets/VFX/WindMove1/`, `WindMove1Runner`, `WindMove1VoronoiFracture`, `WindMove1DecalDriver`, `WindMove1SetupTool`, `WindMove1GymTrigger` | `[1/Z]` standalone; **`ChargedPierce` (`[P]`)** `f30.2` Beat 1 inhale → `f35.7` Beat 2 blast (replaces legacy skid-mark dash) | Pure anime white volumetric 3-track path strokes, strictly vertical `StrikeCompression2D`/`OriginArch2D`, 2 downrange `ShockCollar` rings (`2.55 m` / `5.45 m`), Voronoi floor fracture corridor (`Ground Decal` layer), **subtle flying floor-matched ground chunks (`PS_Beat3_FlyingGroundChunks`)**, directional gravel spray, **restrained feathered scour marks (`M_WindMove1_GroundSkid.mat`, `opacity 0.42`)**, Beat 2 launch shake `0.11`, leading crack glint `0.66`. Dynamic combat colliders skipped in obstacle/floor raycasts. |
| **Anime Punch Impact (`v1`)** | `Assets/VFX/AnimePunchImpact/`, `AnimePunchImpactRunner`, `AnimePunchImpactSetupTool`, `AnimePunchImpactGymTrigger` | `[2/G]` Standard / `Shift+[2/G]` Heavy Finisher standalone preview *(combat hookup pending visual sign-off)* | Full-res URP `_CameraOpaqueTexture` (`m_RequireOpaqueTexture: 1, m_OpaqueDownsampling: 0`) Type A radial refraction (`StylizedAirDistortion`), Type B 360° translucent air swirl (`StylizedAirSwirlRibbon`), 3 staggered cel-outlined radial rings + raycast cel ground dash wake (`StylizedCelRingOutline`), Heavy Finisher HDR spikes. |
| **On-Screen Impact Shockwave (`v2`)** | `Assets/VFX/ImpactShockwave/`, `ImpactShockwaveRunner`, `ImpactShockwavePreset`, `ImpactShockwaveHitDriver`, `ImpactShockwaveSetupTool` | Unarmed `[K]` 3-hit kick hits (`Player/CombatVfxRig`) | 9-layer `ZTest Always` queues `3268–3276` (`Stylized/Shockwave Ring`, `Stylized/Shockwave Sprite`, 3 intensity presets: `LightHit`, `MediumHit`, `HeavyFinisher`). |
| **Sword Slash & Hit-Confirmed Slash** | `SwordSlashVfx`, `SwordSlashFlecks`, `SwordSlashMeshKit`, `SwordSlashVfxPreset`, `SwordSlashVariant`, `HitConfirmedSlashVfx` | Player 3-hit sword combo & deflect counter; NPC Odachi swings | `SwordSlashVfx` defaults to **Gilded Brush** (`SlashVariant_GildedBrush.asset`, `GildedBrush.png`, `radiusScale 1.37`, independent world-space lingering `SwordSlashFlecks`) with **Classic** (`SlashVariant_Classic.asset`, Steps 1–7 baseline) selectable via `VariantOverride`. **`HitConfirmedSlashVfx`** is 100% isolated: straight piercing impact line midpoint-centered on exact swept-blade `HitPoint`, matching swing direction, overlay-visible on struck character. |
| **Punch Release & Boss Heavy Impacts** | `MeleeImpactVfxDriver`, `CombatImpactReleaseVfx`, `CombatRadialWindVfx`, `HeavyGroundSkidVfx`, `KnockbackSmearVfx`, `SeismicWaveVfx` | Confirmed Nuke Punch (`LMB`) & Boss `RiftStomp` / heavy knockback | `CombatImpactReleaseVfx` uses new vertical `Stylized/Radial Smoke Ring` + Mode 3 connecting line + contact smoke; `CombatRadialWindVfx` (12-slot bilateral pressure ribbons); `HeavyGroundSkidVfx` (continuous crater `Stylized/Ground Gouge` + 96 opaque 3D lifted ground cubes + `SealFurrow()` discontinuity guards); `KnockbackSmearVfx` (`KnockbackSmear_SpikyStreak.asset` + 10-tap directional motion blur); `SeismicWaveVfx` (`SeismicWave_BossStomp.asset`). |
| **Locomotion, Dodge & Utility VFX** | `PerfectDodgeVfxDirector`, `StylizedWindRibbons`, `StylizedSkinnedSmear`, `CharacterMangaMotionDeformController`, `CombatSpeedLinesVfx`, `BlitzGroundBreakVfx`, `FootDustVfx`, `FootSkidMarkVfx`, `SprintWindTearVfx`, `NpcAttackMotionBlurVfx` | Player locomotion/dodges, Boss arms, Dummy blitz | All Player VFX (except `StylizedSkinnedSmear` on Player root) live under child **`Player/CombatVfxRig`**. |

### 5.2 Active Stylized Shader Inventory
- **Core World & Character (`Assets/Shaders/Stylized/`):** `Stylized/Character Lit` (3-band cel, welded-tangent smooth outline, `StylizedSkinnedSmear.hlsl`, opt-in `StylizedMangaMotionDeform.hlsl`, `SV_IsFrontFace` hair flip, hair strand-crease ink, `_WRITE_RENDERING_LAYERS` DepthNormals), `Stylized/Character Eyes`, `Stylized/World Toon Lit`, `Stylized/Foliage Toon Lit`, `Stylized/Island Grass`, `Stylized/Island Water`, `Stylized/Sky Gradient`, `Stylized/Atmosphere Screen Grade`, `Stylized/Sun Rays`, `Stylized/Rain Drop`, `Stylized/Rain Splash`, `Stylized/Contact Shadow`, `Stylized/Shrine Beam`, `Stylized/Rigel Star Flare`, `Stylized/Soft Additive Halo`, `Stylized/Debug Wireframe`.
- **Combat & Impact (`Assets/Shaders/Stylized/` & `Assets/Scripts/ScreenImpact/Shaders/`):** `Hidden/ScreenImpact/Filter`, `Hidden/ScreenImpact/Silhouette`, `Stylized/Slash Gilded Brush`, `Stylized/Slash Flecks`, `Stylized/Slash Main`, `Stylized/Slash Edge`, `Stylized/Slash Wind`, `Stylized/Slash Spark`, `Stylized/Slash Impact`, `Stylized/Shockwave Ring`, `Stylized/Shockwave Sprite`, `Stylized/Impact Ring`, `Stylized/Impact Smoke Burst`, `Stylized/Radial Pressure Ribbon`, `Stylized/Geo Rock Lit`, `Stylized/Ground Gouge`, `Stylized/Ground Skid Mark`, `Stylized/Knockback Motion Blur`, `Stylized/Knockback Spiky Smear`, `Stylized/Manga Contour Echo`, `Stylized/Afterimage`, `Stylized/Dodge Character Smear`, `Stylized/Dodge Speed Line`, `Stylized/Wind Ribbon`, `Stylized/Wind Tear`, `Stylized/Locomotion Dust`.
- **Modular VFX Shaders (`Assets/VFX/*/Shaders/`):** `Stylized/Radial Smoke Ring`, `Stylized/Speed Blitz Smear`, `Stylized/Anime Air Distortion`, `Stylized/Anime Air Swirl Ribbon`, `Stylized/Anime Cel Ring Outline`, `Stylized/Ground Crack Decal`, `Stylized/Matte Dust Flipbook`, `Stylized/Wind 2D Flipbook`, `Stylized/Wind Particle Mesh`.

---

## 6. Character Assets, Rigging & Blender 5.2 / Python Pipeline (`Tools/`)

### 6.1 Master Character Models & Editable `.blend` Files (`Art/`)
- **Niko (`Art/Niko/Niko_Source.blend` → `Assets/Characters/Niko/Models/Niko_Body.fbx`, `Niko.prefab`):**
  - 65 Mixamo deform bones, `2.1136 m` tall, soles at `Z=0`, 168-bone Control Rig in `.blend`, 15 BlendShapes, baked custom anime cel normals, `0`-leak `Color` outline alpha mask, unified luminous anime peach skin (`RGB 252, 200, 175`), all-quad `Niko_Body` (`1,998v / 3,066p`, max ≤ 4 weights, `0` cross-bleed), modular wardrobe (`Bottom_Shorts`, `Top_Adventurer`, `Shoes_Boots`, `Cape_Wanderer`), `Niko_Hair` fitted under `Head`.
  - Body-only Cascadeur base export: `Art/Niko/Niko_Cascadeur.fbx` (via `Tools/export-niko-for-cascadeur.py`).
- **Base Female (`Art/Characters/BaseFemale_Source.blend` → `Assets/Characters/BaseFemale/Models/BaseFemale.fbx`, `BaseFemale_Sample.prefab`):**
  - `1.5212 m` tall, Miorine face preserved + Niko-rounded cranium dome + Kawaii-inspired torso + adapted Niko 5-toe feet + 170-bone Niko Mixamo Control Rig parity; idling in `MovementGym.unity` at `(5.4, 0, -2.6)`.
- **Combat Dummy (`Assets/Characters/CombatDummy/Models/CombatDummy_XBot.fbx`, `CombatDummy_XBot.prefab`):**
  - Mixamo X Bot 65-bone Humanoid scaled to Miorine proportions; wields 1.96 m `OdachiGreatsword.fbx` (plus `RunedCleaverSword`, `Longsword`, `Xiphos` via `[N]`).
  - Editable Blender 5.2 animation rigs (`Art/Characters/CombatDummy/`): `CombatDummy_DoubleSpinSlash_Anim.blend`, `CombatDummy_ChargedPierce_Anim.blend`, and *(in progress)* `CombatDummy_TurnaroundBackSlash_Anim.blend` (sparse editable Bezier actions, timeline beat markers, packed Odachi texture, exact `45.71°` ortho gameplay cameras).
- **Colossus Boss (`Assets/Characters/Boss/Models/ColossusBoss.fbx`, `ColossusBoss.prefab`):**
  - `2.4375 m` base height (giant-scaled in `MovementGym.unity`), 22 Mixamo bones, exported via `Tools/export-boss-to-unity.py`.

### 6.2 Key Python / PowerShell Scripts (`Tools/` — 43 files)
- **Verification:** `Tools/compile-check.ps1`, `Tools/niko_anim_camera_preview.py` (`45.71°` ortho multi-angle audit contact sheets).
- **Combat Dummy Animation Pipeline:** `Tools/generate-combat-dummy-attacks.py` (`XBotRigSolver` with 85% anatomical forearm pronation/supination twist sharing, singularity-free elbow/knee hinge transport, anatomical thumb-wrap hand presets, quaternion 2H↔1H blending — generates guards, `DoubleSpinSlash`, `ChargedPierce`, `DeflectedRecoil`, and now `TurnaroundBackSlash`), `Tools/build-combat-dummy-anim-blend.py`, `Tools/generate-odachi-greatsword.py`, `Tools/generate-runed-cleaver-sword.py`, `Tools/export-combat-dummy-and-weapons.py`.
- **Niko Character & Locomotion Exporters:** `Tools/export-niko-from-blend.py`, `Tools/refine-niko-body.py`, `Tools/export-basefemale-to-unity.py`, `Tools/export-ledge-hang-and-pullup.py`, `Tools/export-ledge-push-off.py`, `Tools/export-lockon-idle.py`, `Tools/export-lockon-strafe.py`, `Tools/export-dodge-duck.py`, `Tools/export-dodge-lean-back.py`, `Tools/export-dodge-macaco.py`, `Tools/export-dodge-skid-alt.py`, `Tools/export-dodge-skid-fwd.py`, `Tools/export-dodge-step-fwd-diag.py`, `Tools/export-block-and-step.py`, `Tools/export-lock-dive-roll.py`, `Tools/export-lock-dive-twist-flip.py`, `Tools/export-lock-perfect-jump.py`, `Tools/export-lock-air-corkscrew.py`, `Tools/export-lock-air-evade.py`, `Tools/export-kick-combo.py`, `Tools/export-running-flip-kick.py`, `Tools/export-deku-smash-punch.py`, `Tools/export-perfect-counter-throw.py`, `Tools/export-perfect-counter-slip.py`.
- **VFX Asset & Texture Packers:** `Tools/pack-radial-wind-strips.py`, `Tools/author-anime-punch-vfx-assets.py`, `Tools/author-wind-move1-assets.py`, `Tools/author-wind-move1-textures.py`, `Tools/author-impact-shockwave-textures.py`, `Tools/generate-gilded-brush.py`, `Tools/generate-sword-slash-textures.py`.

### 6.3 EditMode Test Suites (`Assets/Scripts/**/Editor/*Tests.cs`)
1. `DualCombatDisciplineTests.cs` (21 tests: `T01`–`T21` stance capability matrix, `[Tab]` toggle, transition safety)
2. `CombatStanceAndInputRoutingTests.cs` (12 tests: RMB/Alt+RMB/C/Tab arbitration, stance cleanup)
3. `WeaponPickupAndParryTests.cs` (pickup, equipment, Sekiro parry/deflect/late-guard/anti-spam/counter-slash)
4. `LocomotionSystemTests.cs` (6,848L — gait, 180 turn, jump, fall/land, roll, ledge hang/pull-up/push-off/catch, Dodge Drive & branches, collider, gravity)
5. `HumanoidNpcTests.cs` & `CombatSparringDummyTests.cs` (AI approach/strafe, Odachi attacks, WindMove1 + RadialWindWave v7 + SpeedBlitzSmearDriver integration, multi-cast safety, standalone `BlitzGroundBreakVfx`)
6. `ColossusBossTests.cs` (5 Regent attacks, heavy stagger, unified crater + 96 lifted 3D cubes, knockback smear)
7. `CameraSystemTests.cs` (1,004L — orbit, zoom, cursor peek, lock-on, context director)
8. `RadialWindWaveVfxTests.cs`, `WindMove1VfxTests.cs`, `AnimePunchImpactVfxTests.cs`, `ImpactShockwaveVfxTests.cs`, `SwordSlashVfxTests.cs` (2,414L, 39+ tests), `MeleeImpactVfxTests.cs`, `SeismicWaveVfxTests.cs`, `PerfectDodgeVfxTests.cs`, `MangaMotionDeformTests.cs`
9. `LightingSystemTests.cs`, `IslandMapTests.cs`, `TestMissileDroneTests.cs`

---

## 7. Repository-Wide Attack Classification & Dodge Readiness Summary

From the read-only audit artifact `attack-classification-audit.md` (Turn 238, Dec 25 — note: updated below for Dec 29 2H Odachi replacement):
- **4 Orthogonal Taxonomy Dimensions:**
  - **Dimension A (Delivery):** `DEL-MELEE-SWEEP`, `DEL-MELEE-DIAG`, `DEL-MELEE-SLAM`, `DEL-MELEE-METEOR`, `DEL-MELEE-KICK`, `DEL-MELEE-THRUST` *(now active via `ChargedPierce`!)*, `DEL-PROJ-LINEAR`, `DEL-PROJ-RETURN`, `DEL-AOE-ERUPTION`.
  - **Dimension B (Source):** `SRC-BOSS`, `SRC-NPC`, `SRC-PLAYER-ARMED`, `SRC-PLAYER-UNARMED`, `SRC-PLAYER-COUNTER`, `SRC-DEVGYM-PROTO`.
  - **Dimension C (Damage/Impact Channels):** No elemental/physical damage-type enum or player HP system exists yet. Active channels: `DMG-RAW-NUMERIC` (`CombatHitResolver` → `CombatTargetEntity`, currently test-only on scenes), `DMG-IMPULSE-STAGGER` (`ICombatImpactReceiver`), `DMG-TELEMETRY-ONLY` (Boss / Drone / Gunner), `DMG-COUNTER-STUN`, `DMG-POSTURE-PARRY`, `DMG-NONE-UNWIRED` (Unarmed kicks fire `OnAttackImpact` + hitstop + VFX, no target HP damage yet).
  - **Dimension D (Evasion Properties):** `HeightBand`, `ThreatPlane`/`SweepSide`, `EvasionConstraint` (`InPlaceDuckable` vs `RequiresLateralDisplacement` vs `RequiresZoneExitOrJump` vs `CounterCatchableAirborne`), `TrackingProfile`, `Cadence`, `DefenseFlags`.
- **Key Gaps Identified for Future Contextual Dodge Selection:**
  1. `TestMissileDrone` (`2.15 m` giant cube) defaults to `RequiresDisplacement = false` (allowing in-place duck).
  2. Boss `RiftStomp` hitbox is a stationary `r = 1.15 m` cylinder while its visual (`SeismicWaveVfx`) is a widening wedge.
  3. Player unarmed kicks (`LowKick`, `HighKick`, `ComboTornadoKick`, `GroundedTornadoKick`, `RunningFlipKick`) lack target damage dispatch (though `[K]` kicks fire `ImpactShockwaveHitDriver`).
  4. `CombatTargetEntity` is not yet attached to scene prefabs (`Niko.prefab`, `ColossusBoss.prefab`, `CombatDummy_XBot.prefab`).

---

## 8. Complete Chronological Conversation History (Turns 1–262)

### Epoch 1: Core RigelFrix Migration — Lighting, Niko, Locomotion, Gym, Boss, Island & Weather (`2026-12-05` → `12-06`, Turns 1–45, `c534dee → 8c74af2`)
- **T001–T004:** Read initial handoff (`c534dee`), fast-forwarded `Pixel_Pass` & `RigelFrix.github.io`, migrated exact RigelFrix scene lighting (`StylizedLightingPreset`, `StylizedSceneLighting`, `RigelFrixLightingRig.prefab`) and Niko character + modular wardrobe prefab pipeline; locked user's verified `Niko_Hair` fit under `Head`.
- **T005–T015:** Migrated Niko's full locomotion & animation pipeline (`NikoJsonClipImporter`, Playables graph, gait ladder, jump/fall/land, roll, foot IK, dust VFX, climbing, wind tears, ambient wind ribbons); built native `MovementGym.unity` v2 (`MovementGymBuilder`, RH→LH `(z, y, x)`), replicated `.dev-gym-badge` in uGUI (`MovementGymHud`), and fixed Unity 6 `±1.0` scroll-wheel zoom normalization.
- **T016–T025:** Fixed URP Volume persistence & ACES/Neutral calibration, migrated full `world-climate.js` weather state machine (`StylizedRainSystem`, `StylizedSunRays`, `F6` HUD), fixed post-weather FPS drop (**26 FPS → 81–84 FPS**), eliminated infinite cliff-edge fall deadlock by porting RigelFrix's flat-bottom cylinder `CharacterMoveCollider` + 15-bone `CharacterHitboxes` (`F7`), migrated `ColossusBoss` (`2.4375 m`, procedural animator, Sekiro commitment) + RigelFrix per-bone skinned Quadratic-Bezier `StylizedSkinnedSmear` (preserving PixelPass smear archived), and migrated the modular Floating Island (`Island.unity`, `Assets/Island/`).
- **T026–T045:** Diagnosed & fixed infinite Unity Editor refresh loop (`ColossusBossSetupTool` additive `OpenScene` ↔ `OnSceneOpened`) and slow Island compilation; ported GPU-instanced `IslandGrassField`, exact tree/rock/cliff placement, 5 missing atmosphere layers (sky gradient, low-elevation depth tint, 140 pollen motes, Rigel star flare & lamp halos, contact shadow), running banking, unified grass/foliage wind waves, 1:1 RigelFrix `CharacterGravityPhysics`, exact Fair daylight/shadow/Niko-look shader parity (6 shader bugs fixed); updated `session-handoff.md` and pushed `8c74af2`.

### Epoch 2: Hair Ink, Walk-180 Exploration/Removal, Separated Ledge Hang & 180° Push-Off Jump (`2026-12-08`, Turns 46–75, `ff7988d → c1a6c2c`)
- **T046–T050:** Pulled `ff7988d` (refined Niko face/body/skin + `BaseFemale` + `Miorine`), added anime strand-crease ink & inner-lock depth to `Niko_Hair.mat`, disabled arc turns/banking during walking/jogging.
- **T051–T063:** Explored custom walking 180° turn animation (adopted & saved `.agents/skills/blender-mcp-humanoid-animation/SKILL.md`), hit backward-knee & flow issues, user decided to **remove walking 180° turn completely** (`T062`, keeping sprint `Turn180` and direct walk reversals); pushed `63d3ebb`.
- **T064–T075:** Tuned weighted airborne steering/drag, **separated monolithic climbing into 3 controllers** (`LedgeHangController` active, `LedgeVaultController` active, `ClimbTraversalController` disabled by default via `enableClimbing = false`), consolidated core memory into single `.agents/rules/core-memory.md` (deleted `.cursor/rules/core-memory.mdc`), implemented **180° Ledge Push-Off Jump** (`LedgePushOff` from `Jump From Wall.fbx` via `Tools/export-ledge-push-off.py`), restored necessary **Ledge Pull-Up** from hang (`T073`, cleared bloated `dev-session.log`), added **ledge-to-ledge catching** during 180° push-off (`T074`); pushed `1a15750`, `c1a6c2c`.

### Epoch 3: Cascadeur Export, Landing Pose, Drones, Lock-On Strafes & Dodge Drive Suite (`2026-12-12` → `12-13`, Turns 76–146, `0d33d05 → 786f59f`)
- **T076–T088:** Pulled `0d33d05` (refined `Niko_Body`, 3-hit LMB kick combo, `DekuSmashPunch`, Tornado Kicks), created clean body-only Cascadeur export `Art/Niko/Niko_Cascadeur.fbx` (Cascadeur MCP timed out; diffed binary FBX directly), ported & choreographed custom 3-point superhero landing pose (`landing pose.fbx`) into `ComboTornadoKick`.
- **T089–T097:** Built colossal `TestMissileDrone` (`[F8]`, simplified to fast plain giant cube at `38 m/s`), imported `Niko_Backflip360` test key, built dedicated Lock-On `LockIdle` + 8-dir Mixamo `LockJog*`/`LockRun*` strafes + `CharacterHeadAim` live 3D head tracking, separated lock-on speeds & disabled Evolved Sprint while locked on.
- **T098–T146:** Built the complete **Dodge Drive** Lock-On combat evasion system (`MoveDodgeController`, `IDodgeableThreat`, flat `220×28` `PerfectDodgeFollowUpHud`):
  - Grounded `F` Perfect Dodges: Neutral (`DodgeDuck`, `DodgeDuckAlt`, `DodgeLimbo` from user's Cascadeur FBXs with `f0–5` snap + cancelable recovery, disabling head-aim during dodge) and Directional (`PerfectSkid` + promoted `PerfectStep` 4-way dodges; non-perfect step dashes removed in `T142` so mistimed `F` strictly falls back to `CenterBlock`).
  - Giant Boss Elden Ring attack commitment + faster swings (`T120`, `T128`) and continuous-fire heavy `TestGunnerRobot` (`[F9]`, `42 m/s` cube bullets, cooldown removed in `T137`).
  - Airborne **Dodge Drive** `Space` parry-timed branches: Neutral `LockPerfectJump` (reworked from `Backflip.fbx` f9–65 in `T144`) and Directional `LockDiveTwistFlip` (`Front Twist Flip (1).fbx` f17–51, readable sakuga pacing), branching mid-twist-flip into **3-Phase Spliced Fast Corkscrew Drill** (`Space`, `5.0 rev/s`, `corkscrewLaunchVelY = 16.5`, full `fallGravity = 28`, indefinite spin until landing) or **Perfect Dive-In Roll** (`F`, `LockDiveRoll` `64f`). Pushed `786f59f`.

*(**Interlude — Parallel Work Pulled Dec 19, `72152d7` & `cdcff1a`:** Detailed in `Docs/conversation-export-since-last-pull.md` — Handstand-Dive `DodgeMacaco` sideways cartwheel round-off → backflip, Aerial Perfect Counterattack `ProjectileCounterController`, `CameraContextDirector`, Perfect Dash ground skid marks & VFX.)*

### Epoch 4: Anime Punch Impact Frames, Boss Knockback Crater/Smear & EtherealStar Refactor (`2026-12-19` → `12-20`, Turns 147–193, `cdcff1a → 7ae2d60`)
- **T147–T150:** Pulled `cdcff1a`; reworked `StylizedWindRibbons` into progressive world-space silhouette drawing restricted strictly to **aerial Perfect Dodges**; completely **removed Perfect Dodge shockwaves**; boosted subtle ground skid visibility.
- **T151–T179:** Studied 88 frames of `31st-smash` Deku anime punch reference and Vefects Overview Scene (`Assets/Vefects/` read-only); evolved `ScreenImpactFilter.shader` + `ScreenImpactFrame.hlsl` into the **3-Pass Unified Hybrid (`HitImpact_AnimeVefectsHybrid.asset`)** combining behind-character corona + sharp silhouettes + 4-edge star + Vefects-readable color-inverted characters & polar streaks + brief stark B&W manga impact frame + live **`M`** cycling across `AnimeVefectsHybrid` / `OriginalAnime` / `VefectsOverview`; enforced **strict confirmed-hit-only gating** on `DekuSmashPunch` + Boss `ForceHeavyStaggerOverride` (`8.2 m` knockback, `1.75 s` stagger) + thick bilateral `CombatRadialWindVfx` + opt-in-only `CharacterMangaMotionDeformController` (restricted exclusively to counter-spin `T161`). Pushed `99147d5`.
- **T180–T185:** Evolved Boss knockback trails into dedicated GPU-skinned **spiky streak-line character smear** saved as `Assets/Settings/VFX/KnockbackSmear_SpikyStreak.asset` + Pass A one-sided **10-tap directional knockback motion blur** (`Stylized/Knockback Motion Blur`). Pushed `b90e6e0`.
- **T186–T193:** Executed **Repository-Wide `EtherealStar.*` Naming Convention & Reusability Refactor** (40 `git mv` pairs preserving GUIDs, decoupled value structs & interfaces); added **sequence-wide punch-axis directional blur cohesion** (`animeDirectionalBlurCohesion`) across all 3 impact modes; restored restrained contact smoke, added compact 3D curved radial wave + Mode 3 connecting line; reworked Boss ground furrow into **ONE continuous crater (`Stylized/Ground Gouge`) + 96 opaque procedural 3D lifted-ground cube slabs (`HeavyGroundSkidVfx`)**. Pushed `7ae2d60`.

### Epoch 5: X Bot Combat Dummy, Soulslike Humanoid NPC & Sekiro Precision Parry (`2026-12-21` → `12-22`, Turns 194–204, `7ae2d60 → fda35cf`)
- **T194–T198:** Improved silhouette readability in Hit Impact frames; built weapon-ready **Mixamo X Bot** sparring dummy (`CombatDummy_XBot.prefab`, matched to Miorine proportions) and regenerated game-optimized `RunedCleaverSword`. Pushed `e8b6deb`.
- **T199–T204:** Built modular Soulslike **`EtherealStar.Npc`** stack (`HumanoidNpcBrain`, `HumanoidNpcMotor`, `HumanoidNpcAnimationDriver`, `HumanoidNpcCombatExecutor`, `HumanoidNpcCombatConfig`), authored full-body weighted combat animations, implemented **World Weapon Pickup (`WorldWeaponPickup`), `CharacterEquipmentController`, `CharacterWeaponCombatController`, and Sekiro-inspired Precision Parry / Deflection (`CharacterParryController`, `ParryDeflectionFeedbackVfx`, `DeflectCounterSlash`)**. Pushed `fda35cf`.

### Epoch 6: Geo/Seismic Boss Stomp, Steps 1–7 Sword Slash + Hit-Confirmed Slash & Attack Audit (`2026-12-24` → `12-26`, Turns 205–245, `fda35cf → d82318a` + `stash@{0}`)
- **T205–T208:** Reworked Boss `RiftStomp` inspired by Geo Petra (`GeoEarthAscendVfx` → later reworked in `T227` into world-space widening wedge **`SeismicWaveVfx`** + `SeismicWave_BossStomp.asset`); purged old NPC clips and authored flagship stylized `Npc_1H_AnimeInwardSlash.fbx` (`sword-swing.fbx` → `Stable Sword Inward Slash` biomechanics).
- **T209–T237:** Analyzed *Candletales* 7-layer slash breakdown and built `SwordSlashVfx` strictly to **Steps 1–6** (`T213`) + **Step 7 Tangent Impact Line** (`T214`); isolated **Hit-Confirmed Slash (`HitConfirmedSlashVfx`)** from Main Swing Slash (`T217`), fixed false-positive hit confirmations via strict `SweptBladeCollisionUtility` (`T221`), enforced original **straight-line piercing design** midpoint-centered on exact `HitPoint` matching swing direction with overlay visibility (`T230–T235`), and refined tapered brush endpoints & crisp `0.20–0.24 s` lifetime. Pushed `5f8b800`, `6f973ed`, `d82318a`.
- **T238:** Conducted read-only **Repository-Wide Attack Classification & Dodge Readiness Audit** → saved `attack-classification-audit.md` (23 attacks across 4 dimensions).
- **T239–T245 (Stashed in `stash@{0}` before Dec 31 pull):** Built opt-in Broad Rotational Weapon Smear (`StylizedSlashBroadRibbon.shader`, `SwordSlash_BroadRotational.asset`), contextual directional `DodgeStepBack` slash Perfect Dodge (`DodgeThreatCategory`, gated off neutral input), `sword-swingV2.fbx` + 40f recovery, and removed broken left-arm IK.

*(**Interlude — Joint Merge Pulled Dec 31, `d82318a..4e03c22`:** Merged Thread A `b287d30d` & Thread B `f8cf58d2` — `CharacterCombatStanceController`, `PlayerInputRouter`, `[Tab]` Dual Combat Disciplines (`CombatStanceCapabilityProfile`), `Player/CombatVfxRig`, `MovementGymPlayerDebugController` (`B→Y`), `AnimePunchImpact` `[2/G]`, Gilded Brush slashes + `SwordSlashFlecks`, `WindMove1` v8 `[1/Z]`, `ImpactShockwave` v2 `[K]`, Sekiro `c5060` Owl Father read-only timing baseline, 1.96 m 2H `OdachiGreatsword`, `Npc_2H_DoubleSpinSlash [B]`, `Npc_2H_ChargedPierce [P]`, removed 2H left-arm IK & dummy mesh smear, fixed `HeavyGroundSkidVfx` stale furrow-bridging.)*

### Epoch 7: Wind Move 1 Blitz Integration, 2D-Strip-to-3D Radial Wind Wave (`v1 → v7`), Speed-Blitz Smear & Sekiro Rear-Target Handling (`2026-12-31`, Turns 246–262, Uncommitted on Top of `4e03c22`)
- **T246–T247:** Pulled `4e03c22` (stashed Dec 25–26 local edits into `stash@{0}`); diagnosed stale open-scene overwrite of `WindMove1Showcase` and added self-healing scene-presence guards to `WindMove1SetupTool`, `ImpactShockwaveSetupTool`, and `AnimePunchImpactSetupTool`.
- **T248–T249:** Replaced `CombatDummy`'s `ChargedPierce` (`[P]`) skid-mark dash (`BlitzGroundBreakVfx`) with **Wind Move 1 (`WindMove1Runner`)** (`enableWindThrustVfx = true`, player-collider pass-through in obstacle/floor raycasts); added **subtle floor-matched flying ground chunks (`PS_Beat3_FlyingGroundChunks`)**, directional gravel spray, **restrained feathered scour marks (`M_WindMove1_GroundSkid.mat`)**, Beat 2 takeoff shake (`0.11`), and leading crack glint (`0.66`).
- **T250–T260 (`RadialWindWave` `v1 → v7` + `SpeedBlitzSmearDriver`):**
  - **v1 (`T250–T252`):** Built reusable `Assets/VFX/RadialWindWave/` from **image-generated** 2D strips (`Raw_WindTear_InnerStrip.png`, `Raw_AirDustSkirt_OuterStrip.png`) packed via `Tools/pack-radial-wind-strips.py` into seamless `2048×512` R/G/B/A maps, `56×6` unwelded flared ring mesh, URP `Stylized/Radial Smoke Ring` (with orthographic `UNITY_REVERSED_Z` depth fade, unscrolled-`V` top guard, `IS_FRONT_VFACE` bowl dimming), `[3/O]` standalone trigger, and `ChargedPierce` takeoff/landing toggles.
  - **v2 (`T253`):** Oriented ring vertically along attack direction (`SM_RadialWindWaveRing_Vertical.asset`), brightened to anime white (`_WhiteBoost`), and **replaced legacy procedural punch radial wave** in `CombatImpactReleaseVfx` / `MeleeImpactVfxDriver`.
  - **v3 (`T254`):** Replaced one-shot `delayCall` with persistent `EditorApplication.update` polling + `Application.isPlaying` guards; neutralized palette against `SplitToning` blue cast; added explicit `_UseMpbOverride` for DX12 `Graphics.DrawMesh` safety.
  - **v4 (`T255`):** Fixed Shuriken `UV2` + `Custom1XYZW` stream-packing shift across both `RadialWindWave` and `WindMove1` (`v10`), neutralized all 13 dark-blue `WindMove1` wind materials, and unified the entire 4-beat `ChargedPierce` chronology (`f30.2` inward inhale → `f35.5` launch → `f35.5–f49` corridor scour → `f49.5` brake slam).
  - **v5 (`T256`):** Identified and fixed the exact **GPU cobalt-blue bug** (`Float32` `mesh.colors` misread as `UNorm8x4` `Color32` by Shuriken → removed `mesh.colors`, forced `useMeshColors = false` & `enableGPUInstancing = false`), bumped `#pragma target 3.5`, aligned forward.
  - **v6 (`T257–T259`):** Reversed `BuildVerticalFlaredRingMesh` Z-profile for exact **aerodynamic Mach-cone orientation** (`V=0` narrow cutting lip leading at `z = +0.25`, `V=1` wide ragged flared skirt trailing at `z = -0.70`, outward triangle winding); thinned axial depth (`0.92 / 0.74`) & airy opacity (`0.64 / 0.44`); sped up burst (`0.21 s / 0.30 s`, 85%+ spread by `t = 0.18`); enforced smooth zero-pop fade (`ColorOverLifetime` alpha `0.0` at `t = 0.94`, `Custom1.x` erosion `1.08` at `t = 0.94`, `finalAlpha *= vAlpha`).
  - **v7 (`T260`):** Scaled radial blast reach up `~1.7×` (`~3.17 m` InnerFast / `~4.12 m` OuterHeavy, `1.12×` takeoff / `0.66×` landing, `87%` spread in first 2–4 frames) while preserving `v6`'s sleek sheared thickness & fade; built zero-GC pooled **`SpeedBlitzSmearDriver.cs`** + **`StylizedSpeedBlitzSmear.shader`** (3 spiky velocity-extruded smear meshes + 4 staggered directional blur ghosts + 4 streak ribbons active across `ChargedPierce` `f35.5 → f48.5`) + HUD combined preview button.
- **T261–T262 (Sekiro Rear-Target Handling & `Npc_2H_TurnaroundBackSlash` — Live In Progress):**
  - Audited `D:\Games\Sekiro - Shadows Die Twice` read-only (`c5060`, `c5400`, `c5100`, `c1400`, `aicommon`) documenting Sekiro's 4-layer rear handling:
    1. Dedicated rear turnaround attacks: Isshin `c5400` `3076` (rear `90°`, `45→180°/s` `f5–15`, `0°/s` lock, hitbox `f17–20`), Genichiro `c5100` `3013` (2-hit spin slash `450°/s` / `360°/s`), Ashina General `c1400` `3040`, `GOAL_COMMON_SpecialTurn`.
    2. Mid-windup anti-flank cancel: Owl Father `c5060` `3027` (`SpEffect 5030` `f23–48`, rear `280°`) cancels into **`3028`** (`< 5 m`: `90°/s` `0–0.133s` → `270°/s` `0.133–0.567s` → hitbox `0.500–0.733s` → `0°/s` `0.567–1.167s` → `360°/s` recovery) or `3029` (`>= 5 m`).
    3. Distance-banded rear footwork: Owl `5202/5203` `SpinStep` close/mid (`<= 7 m`) vs `5400–5403` `TurnBattle_90/180` far (`> 7 m`).
    4. Multi-window `Type=224 SetTurnSpeed` curves (`3048`: `300°/s` → `0°/s` Hit 1 → `210°/s` inter-hit → `0°/s`; `3033`: `270°/s` → `90°/s` → `45°/s` → `0°/s`).
  - User directed (`T262`): *"we should get one animation that handles this scenario and put it in our game and we are going to refine it and make our own version on it by refining and overhauling it in our own."*
  - Selected **Owl Father `c5060` Anim `3028`** as the timing/silhouette blueprint for **`Npc_2H_TurnaroundBackSlash`** (`96f / 1.600 s @ 60fps`). Implemented `build_2h_turnaround_back_slash()` in `Tools/generate-combat-dummy-attacks.py`, added `CombatDummy_TurnaroundBackSlash_Anim.blend` to `Tools/build-combat-dummy-anim-blend.py`, baked & visually audited V1→V2 in Blender 5.2, wired Sekiro `AI_DIR_TYPE_B` rear-cone decision tree into `HumanoidNpcBrain.cs`, added TAE-style turn tracking & `Attack_TurnaroundBackSlash` in `HumanoidNpcCombatConfig.cs`/`HumanoidNpcCombatExecutor.cs`/`CombatDummySetupTool.cs`, mapped `[L]` in `CombatSparringDummyController.cs`, added rear-target + active-cleave yaw-lock EditMode tests in `HumanoidNpcTests.cs`, and launched final Roslyn `Tools\compile-check.ps1` verification at `22:07 +08:00`.

### Epoch 8: Always-On Preflight Governance, Left-Hand Audit Protocol & Complete Niko Dodge / 60fps Dash Overhaul (`2026-12-31` → `2027-01-01`, Turns 263–287+)
- **T263–T266 (Preflight Architecture & Self-Correcting Animation Audits):**
  - Created `.cursor/rules/agent-preflight.mdc` (`alwaysApply: true`), mirrored mandatory session preflight & Task → Skill Routing Table into `AGENTS.md` and `.agents/rules/core-memory.md`, and established gitignored `Logs/local-session-state.md` handoffs + `## Learned Pitfalls` self-improvement loop.
  - Added strict per-frame Blender `depsgraph` numerical audit gate + `0.72 m` close-up visual verification loop into `Tools/generate-combat-dummy-attacks.py` (`LeftHand` grip/wrist/ribcage verification) and `.agents/skills/blender-mcp-humanoid-animation/SKILL.md`.
- **T267–T287 (Complete Niko Dodge & 60fps Directional Step-Dash Suite — User-Approved in Unity Play Mode):**
  - **Perfect Dodge Cleanup:** Removed Standing Corkscrew Evade (`DodgeStepFwdDiag`) and `DodgeSkidAlt` from Perfect Dodge; all grounded directional Perfect Dodges route strictly to **Directional Perfect Skid** (`DodgeSkid` / `DodgeSkidMirror` / `DodgeSkidBackDiag` / `DodgeSkidBackDiagMirror`, authored via `Tools/export-dodge-skid-back-diag.py`). Removed `DodgeLimbo` from neutral Perfect Dodge and moved root-neutralized `DodgeSkidFwd` (`DodgeMode.PerfectSkidFwd`, `Tools/export-dodge-skid-fwd.py`) exclusively into neutral zero-WASD Perfect Dodge **`{PerfectDuck, PerfectDuckAlt, PerfectSkidFwd}`** with non-repeating Hit 1 → Hit 2 style alternation.
  - **Repurposed Regular Backstep Drift (`DodgeStepBack` / `DodgeStepBackMirror`):** Converted user-circled `user-skid-alt-pose.json` into buttery-smooth 60fps C² quintic drift (`export_backstep_drift_60fps` in `Tools/export-dodge-step-sekiro.py`, `39f / 0.6333 s`, `splitMax = 1.29 m`, `brakeSoleDiff = 0.0003 m`, `launchRfLift = 0.081 m`, `step = 23.6°`, `seam = 0.0560°`, `0` violations) wired to locked-on `S`, `S+D` (unmirrored), and `S+A` (mirrored).
  - **Original 60fps Wide-Stretch Anime Target-Locked Dashes (`Tools/export-dodge-step-sekiro.py` v15, `39f / 0.6333 s @ 60fps`, `cancelFrame = 18`):**
    - Replaced Sekiro-style locked-on Front, Front-Diagonal, and Side dashes (removing Sekiro lateral foot-crossing) with wide-stretch anime bursts (`splitMax = 1.55–1.63 m`, `55.9–56.8°` dive, asymmetric forward-cutting knife-hand + streamlined trailing fanned speed-hand, `0.0°` neutral wrists, `palmZ <= -0.40`, grounded dual-foot brake `brakeDiff <= 0.0103 m`, C² quintic recovery `< 0.1°` into `LockIdle`): locked-on `W` → `DodgeStepFwd`, `W+D`/`W+A` → `DodgeStepFwdDiag`/`Mirror`, `A`/`D` → `DodgeStepLeft`/native unmirrored `DodgeStepRight`, with target-orbiting lateral tangent and `Shift`-hold sprint exit at `f18`.
  - **Free-Roam Unlocked Sekiro-Style Forward Dash (`DodgeStepFreeFwd = 99`):**
    - Restored the Sekiro-style athletic forward quickstep **exclusively in Free-Roam camera without target lock** (`!hasLockTarget`, `CharacterClipId.DodgeStepFreeFwd`, `dodge-step-free-fwd.json` → `Niko_DodgeStepFreeFwd.anim`, `state.DodgeStepUseFreeRoam`), refined with an exaggerated gameplay-camera forward dive (**`67.6°`** peak lean, `50.9°` brake lean, dropped pelvis `0.77–0.82 m`, `neck = 52.5°`, `wrAct = (0.0°, 0.0°)`, `step = 16.5°`, `0` violations).
  - **Importer & Verification:** `NikoJsonClipImporter` bumped to `VerifiedV139` (100 clips, `CharacterClipId` `0..99`), expanded `LocomotionSystemTests.cs`, passed Blender `depsgraph` audits (`0` violations across all 6 dash clips) and `Tools\compile-check.ps1` (`EXIT:0`), and received user Play Mode sign-off on Niko's dodge movements.

---

## 9. Pushed Snapshot State (`2027-01-01`)

### 9.1 Committed & Pushed to `origin/main` and `origin/code-only`
- **All Dec 31 VFX & Combat Dummy Work:** `Assets/VFX/RadialWindWave/` (`v7`, `StylizedRadialSmokeRing`, `StylizedSpeedBlitzSmear`, `SpeedBlitzSmearDriver`, `[3/O]`), `WindMove1` (`v10`, pure-white materials, flying chunks, scour marks, wired to `ChargedPierce [P]`), `Npc_2H_TurnaroundBackSlash` (`[L]`, `.blend` + `.fbx` + rear-cone AI + TAE turn tracking + tests), self-healing setup tools, and `.cursor/rules/agent-preflight.mdc`.
- **All Jan 1 Niko Dodge & Dash Overhaul:** `Tools/export-dodge-step-sekiro.py`, `Tools/export-dodge-skid-back-diag.py`, `Tools/export-dodge-skid-fwd.py`, all 6 updated 60fps dash JSONs & imported Unity `.anim` clips (`DodgeStepFwd`, `DodgeStepFreeFwd`, `DodgeStepFwdDiag`/`Mirror`, `DodgeStepLeft`, native `DodgeStepRight`, `DodgeStepBack`/`Mirror`, `DodgeSkidBackDiag`/`Mirror`, root-neutralized `DodgeSkidFwd`), `CharacterAnimationLibrary.cs`, `CharacterLocomotionState.cs`, `MoveDodgeController.cs`, `NikoJsonClipImporter.cs` (`VerifiedV139`), and `LocomotionSystemTests.cs`.
- **Verification:** `Tools\compile-check.ps1` exited `0` (`Assembly-CSharp-check OK`, `Assembly-CSharp-Editor-check OK`); Blender 5.2 per-frame `depsgraph` audits exited `0` across all clips; user approved Niko's dodge movements in Unity Play Mode.

### 9.2 `stash@{0}` Contents (`pre-pull-backup-dec26-broadsmear-stepback-swordswingV2`)
- Preserved locally untouched (unique opt-in experiments if ever revisited: `StylizedSlashBroadRibbon.shader` / `SwordSlash_BroadRotational.asset`, `DodgeThreatCategory` contextual slash Perfect Dodge, `sword-swingV2.fbx`).

---

## 10. Immediate Next Steps & Open Roadmap

1. **Unity EditMode Test Runner & Remaining Play Mode Checks:** Run EditMode suites (`LocomotionSystemTests`, `HumanoidNpcTests`, `RadialWindWaveVfxTests`, `WindMove1VfxTests`, `DualCombatDisciplineTests`, `CombatStanceAndInputRoutingTests`, `AnimePunchImpactVfxTests`, `WeaponPickupAndParryTests`, `MeleeImpactVfxTests`, `CameraSystemTests`); finish eye-checking `[L]` `Npc_2H_TurnaroundBackSlash`, `[P]` `ChargedPierce` (`WindMove1` + `RadialWindWave` v7 + `SpeedBlitzSmearDriver`), `[Tab]` Dual Disciplines, and `[2/G]` Anime Punch Impact VFX in `MovementGym.unity`.
2. **Armed Discipline Animation Milestone (Next Major Gameplay Milestone):** Author Armed-stance clips in Blender 5.2 (sword-ready idle, deliberate Armed walk/combat stride, compact grounded defensive sidestep replacing Armed roll, draw/sheathe upper-body transitions) wired to `CharacterCombatStanceController.OnStanceChanged`.
3. **Anime Punch Impact VFX Gameplay Hookup:** Wire `AnimePunchImpactRunner` into confirmed combat hits once standalone `[2/G]` preview look is approved.
4. **Contextual Attack-Driven Dodge Selection & Player HP/Damage Unification:** Build on `attack-classification-audit.md` (attach `CombatTargetEntity` to scene prefabs, wire unarmed kick hit detection, add threat metadata to `DodgeThreatInfo` for automatic dodge-type routing).
5. **Optional Dummy Moveset Expansion:** Use read-only Sekiro `c5060` timing baseline (`3000–3002` Kesa-giri combo, `5202/5203` `SpinStepPivot`, `3027→3028` mid-windup anti-flank cancel, `Kengeki` deflection counters) for future original Blender 5.2 animations.
