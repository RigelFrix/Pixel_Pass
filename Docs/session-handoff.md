# Pixel_Pass Migration — Session Export & Machine Handoff

- **Exported:** 2026-12-04
- **Repository:** `Pixel_Pass` (`https://github.com/RigelFrix/Pixel_Pass.git`), branch `main`
- **Source Reference Repo:** sibling folder `../RigelFrix.github.io` (Three.js Niko game prototype)
- **Unity Version:** `6000.3.10f1` (URP `17.5.0`, Cinemachine `3.1.7`, Input System `1.20.0`, Test Framework `1.7.0`)

---

## 1. Quick-Start Prompt for the Next Machine

When you open this repository on the new machine, point your AI agent to this file or paste:

> Read `.agents/rules/core-memory.md`, `Docs/session-handoff.md`, `Docs/camera-migration-notes.md`, and `Docs/stylized-shader-migration.md`, then verify `SampleScene.unity` in Unity Play Mode and continue the migration from `../RigelFrix.github.io`.

### Machine Transfer Checklist
1. **Uncommitted changes exist on `main`:** Commit & push (or copy the working tree) before moving machines so all new camera scripts, stylized shaders, archived PixelPass presets, and docs travel with the repo.
2. **Clone sibling reference repo on the new machine:** Keep `RigelFrix.github.io` alongside `Pixel_Pass` (`../RigelFrix.github.io`) so future milestones (Niko GLBs, textures, JSON animations, locomotion, climbing, combat, boss) can read source files directly.
3. **Open in Unity `6000.3.10f1`:** Let Unity reimport `Assets/Shaders/Stylized/`, `Assets/Materials/Stylized/`, and `Assets/Settings/PixelPass_Archive/`, then open `Assets/Scenes/SampleScene.unity`.

---

## 2. Standing Architectural Standard (Mandatory for All Future Migrations)

Established during this session and locked into `.agents/rules/core-memory.md`:

- **Developer-first, human-editable project:** Every migrated system must feel natively built for Unity and be directly inspectable/editable by a human developer in the Unity Editor (scenes, prefabs, ScriptableObjects, native `.shader`/`.mat` assets, Inspector-exposed parameters, clear object hierarchies, modular readable scripts).
- **No AI-only workflows:** Never store maps, configs, or gameplay content in opaque generated files that require a custom AI tool or editor window just to modify.
- **No portfolio/web baggage:** Migrate gameplay systems faithfully while dropping portfolio-only web glue.
- **Verify in-engine & via Roslyn:** Run `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1` after every C# edit (must exit 0), and verify visual/gameplay behavior in Unity Play Mode (reading `Logs/dev-session.log` when Dev Log is enabled).

---

## 3. Chronological Conversation Log & Completed Work

### Request 1 — AI Agent Memory System & Workspace Skills
**Goal:** Give agents working on `Pixel_Pass` persistent memory and skills modeled on `RigelFrix.github.io`.

**Completed:**
- Updated [AGENTS.md](../AGENTS.md) to point to project memory, `Docs/`, and `.agents/skills/`.
- Created synced core memory rules (keep both in parity):
  - `.agents/rules/core-memory.md`
  - `.cursor/rules/core-memory.mdc`
- Created animation migration memory rules:
  - `.agents/rules/anim-migration-memory.md`
  - `.cursor/rules/anim-migration-memory.mdc`
- Created deep reference docs outside `Assets/` (zero `.meta` clutter):
  - `Docs/migration-reference.md`
  - `Docs/pixelpass-architecture.md`
- Created 5 workspace skills under `.agents/skills/`:
  - `unity-niko-migration/SKILL.md`
  - `unity-niko-animation/SKILL.md` (+ `turn-180-case.md`)
  - `unity-character-asset/SKILL.md`
  - `pixelpass-vfx-and-impact/SKILL.md`
  - `pixelpass-unity-verify/SKILL.md`

---

### Requests 2, 3, 4 & 5 — Pure RigelFrix Camera System Migration + Framing Center Fix
**Goal:** Migrate the entire camera system from `RigelFrix.github.io` faithfully under the developer-first standard, remove all legacy `Pixel_Pass` camera behaviors/offsets, and fix character centering.

**Issues diagnosed & fixed during iteration:**
1. **Removed legacy camera offsets:** Retired `CinemachineThirdPersonTarget.cs` and `CameraCollisionResolver.cs` (which introduced legacy ground-clearance offsets and wall pull-in that differed from `RigelFrix.github.io`). Camera now places directly at `viewAnchor + sphericalOffset` looking straight at `viewAnchor`.
2. **Fixed character off-center framing:**
   - Root cause 1: `Player` root sits `2.90 m` above `PlayerModel` in `SampleScene.unity`. Fixed by wiring `GameCameraController.followTarget` to `PlayerModel` (`fileID: 826943299`) and adding an auto-resolver fallback (`playerRoot.Find("PlayerModel")`) when `followTarget` is unassigned.
   - Root cause 2: `CameraInputHandler` enabled cursor peek at Play startup before any mouse movement. Fixed by gating cursor peek behind actual pointer motion over the viewport (`hasPointerMovedSinceEnable`), plus UI/orbit/touch gating.
   - Added startup framing verification telemetry via `DevLog` logging player viewport coordinates.

**Completed camera architecture (`Assets/Scripts/Camera/` & `Assets/Settings/Camera/`):**
- `CameraRigSettings.cs` + editable ScriptableObject asset `Assets/Settings/Camera/DefaultCameraSettings.asset`
- `GameCameraController.cs` — `45.71°` pitch, `225°` initial yaw, `16 m` follow distance, speed-adaptive follow damping (`6..18/s`), `keepInFrame` (`0.35`), optional world bounds, move-gated meter-capped cursor peek (`0.80 m / 0.45 m`, `6/s`), lock-on midpoint framing + safe-viewport validation (`18 m / 18° / 0.08 / 0.2 s`), empty-MMB aim (`TryAimToward`), `ScreenUp`/`ScreenRight` movement basis.
- `CameraOrbitMath.cs` — pure spherical orbit, angle damping, and projection math helpers.
- `CameraInputHandler.cs` — RMB drag (`0.12°/px`) & gamepad orbit, mouse wheel & touch pinch zoom, move/UI/orbit/touch-gated cursor peek, `MMB` & `T` lock-on triggers.
- `CameraZoomController.cs` — smooth `14/s` wheel & instant pinch zoom (`0.588..1.429` coverage multiplier), no lock-on auto-zoom, debug zoom override support; scales `Camera.orthographicSize` around `fallbackOrthographicSize` (`7.75`) when `PixelPerfectGrid` is disabled, or strictly delegates to `PixelPerfectGrid.SetRuntimeZoomMultiplier` when enabled.
- `CameraTargeting.cs` & `CameraTargetable.cs` — lock-on candidate acquisition & targetable markers (preserved original `.meta` GUIDs when moved into `Assets/Scripts/Camera/`).
- `CameraImpulseFeedback.cs` — damped landing dip (`AddVerticalImpact`) and unsnapped combat hit shake (`AddShake`).
- `CameraOcclusionBroadcaster.cs` — publishes `_PixelPassPlayerViewPos` (player chest at `y + 0.95 m`) and `_PixelPassSeeThroughRadius` (`1.35 m`) every frame.
- `Editor/CameraSystemTests.cs` — 7 NUnit EditMode tests covering orbit math, wheel zoom, follow/cursor math, and bounds.
- Updated `Assets/Scripts/PlayerMotor.cs` to use `GameCameraController.ScreenUp` / `ScreenRight` and `TryAimToward`.
- Documented full parity table & differences in `Docs/camera-migration-notes.md`.

---

### Request 6 — Safely Archive PixelPass Style & Migrate RigelFrix Stylized Shaders
**Goal:** Switch the game from the pixelated PixelPass shader style to a normal (non-pixelated) stylized look matching `RigelFrix.github.io`, **without deleting** the existing PixelPass shaders/materials/presets.

**Completed:**
1. **Safely archived PixelPass (zero files deleted):**
   - Kept all files under `Assets/PixelPass/` completely untouched (5 shaders, 7 materials, grass, world lighting, runtime scripts).
   - Saved pipeline preset snapshots in `Assets/Settings/PixelPass_Archive/` (`PC_Renderer_PixelPass.asset`, `Mobile_Renderer_PixelPass.asset`, `PC_RPAsset_PixelPass.asset`, `SampleSceneProfile_PixelPass.asset`, plus restore guide `README.md`).
   - Updated `.cursor/rules/pixelpass-core-visual.mdc` with an archive status note while preserving its protection rules.
2. **Switched active URP pipeline to normal stylized rendering:**
   - `Assets/Settings/PC_Renderer.asset` & `Mobile_Renderer.asset`: `Outlined Pixelate` set inactive (`m_Active: 0`); `Screen Impact Filter` & `SSAO` kept active.
   - `Assets/Settings/PC_RPAsset.asset`: `m_MSAA` set to `4` (4× MSAA).
   - `Assets/Settings/SampleSceneProfile.asset`: `OutlinedPixelateVolume` set inactive (`active: 0`); Bloom (`threshold 1.24`, `intensity 0.26`) & Vignette (`intensity 0.11`) matched to `RigelFrix.github.io`'s `world-post.js`.
   - `SampleScene.unity`: disabled `PixelPerfectGrid` on `Main Camera` (`m_Enabled: 0`, component kept attached) and set `orthographic size: 7.75`.
   - Updated `CameraZoomController.cs` & `GameCameraController.cs` so wheel/pinch zoom works seamlessly both with and without `PixelPerfectGrid`.
3. **Implemented native URP 17 stylized shaders (`Assets/Shaders/Stylized/`):**
   - `ShaderLibrary/StylizedCommon.hlsl` — URP 17 `_CLUSTER_LIGHT_LOOP` `InputData` init, safe `pow`, `PixelPassWorldClouds.hlsl` cloud shade wrapper, 3-band ramp evaluator, and 4×4 Bayer see-through cutout (`_PixelPassPlayerViewPos` / `_PixelPassSeeThroughRadius`).
   - `StylizedCharacterLit.shader` + `StylizedCharacterLitInput.hlsl` (`Shader "Stylized/Character Lit"`) — faithful port of `world.js` (`withCharLight`) + `world-niko.js` (`inkMaterial`): Genshin 2-tone cel lighting (`0.32..0.48`), warm subsurface terminator (`0.40 / 0.13`, Face mode lift), stepped rim (`0.58..0.78`), Hair angel-ring sheen toggle, cloud shade, and built-in `Outline` pass (`SRPDefaultUnlit`, `Cull Front`, zoom-invariant clip-space width, `UNITY_REVERSED_Z`-safe depth bias, albedo-tinted plum-charcoal ink).
   - `StylizedWorldLit.shader` + `StylizedWorldLitInput.hlsl` (`Shader "Stylized/World Toon Lit"`) — faithful port of `world-island.js` (`makeRamp`, `withRim`, `atmos`, `occlude`): 3-band toon ramp (`0.298 / 0.620 / 0.988` at `0.46 / 0.64`, softness `0.04`), cool shadow tint, warm sunlit rim (`#ffe6c4`), optional vertex colors, cloud shade, optional low-elevation cool tint & distance aerial haze, and camera see-through dither.
   - Both shaders maintain SRP Batcher CBUFFER parity across all passes, `PixelPassApplyVertexEffects` (smear VFX), and `_BaseMap`/`_BaseColor` compatibility with `ScreenImpactSilhouette.shader`.
4. **Created native stylized materials (`Assets/Materials/Stylized/`) & wired `SampleScene.unity`:**
   - `Stylized_Character.mat` → `Y Bot`
   - `Stylized_Weapon.mat` → `sword`
   - `Stylized_Prop.mat` → `Cube`, `Capsule`, `Octahedron`, `Player`
   - `Stylized_BlockDark.mat` → `Cube (1)`
   - `Stylized_BlockAccent.mat` → `Cube (2)`
   - Existing `Grass Floor` and `Grass Instances` remain active and crisp under `PixelPassWorldLighting`.
5. **Documentation & memory updated:**
   - Created `Docs/stylized-shader-migration.md`.
   - Patched `.agents/rules/core-memory.md` and `.cursor/rules/core-memory.mdc` (in sync, 49 body lines).

---

## 4. Verification Status at Handoff

### Already Verified (Passed)
- `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`:
  - `Assembly-CSharp-check OK` (39 files)
  - `Assembly-CSharp-Editor-check OK` (11 files)
- Asset & shader static integrity scan:
  - 616 `.meta` files scanned, **0 duplicate GUIDs**, **0 missing project GUIDs** across `SampleScene.unity`, URP assets, archive presets, and stylized materials.
  - All `#include` paths in `Assets/Shaders/Stylized/` resolve on disk.
  - All archived PixelPass assets intact (5 shaders, 7 materials).

### Pending Verification on the New Machine (Unity Editor)
1. Open `Assets/Scenes/SampleScene.unity` in Unity `6000.3.10f1` and confirm **zero Console shader/compile errors** and **no pink materials** on `Y Bot`, `sword`, props, blocks, or grass.
2. Enter Play Mode and eye-check:
   - Character (`Y Bot`) sits centered on screen at startup (`FollowTarget -> PlayerModel`), with Genshin 2-tone cel shading and crisp albedo-tinted outline.
   - Props show 3-band toon shading, warm rim, cloud shadows, and see-through dither when placed between camera and player.
   - RMB drag orbits smoothly, mouse wheel zooms smoothly (`0.588..1.429` × `7.75`), cursor peek activates only after moving mouse, `MMB`/`T` lock-on and empty `MMB` aim work, and `F` Screen Impact flash still works cleanly.
3. Run the 7 EditMode unit tests in `Assets/Scripts/Camera/Editor/CameraSystemTests.cs` via Unity **Window → General → Test Runner → EditMode**.

---

## 5. Exact Working Tree Snapshot (`git status --short` on `main`)

```text
 M .cursor/rules/pixelpass-core-visual.mdc
 M AGENTS.md
 M Assets/Scenes/SampleScene.unity
 D Assets/Scripts/CameraTargetable.cs          (moved -> Assets/Scripts/Camera/)
 D Assets/Scripts/CameraTargetable.cs.meta     (moved -> Assets/Scripts/Camera/, GUID preserved)
 D Assets/Scripts/CameraTargeting.cs           (moved -> Assets/Scripts/Camera/)
 D Assets/Scripts/CameraTargeting.cs.meta      (moved -> Assets/Scripts/Camera/, GUID preserved)
 D Assets/Scripts/CameraZoomController.cs      (moved -> Assets/Scripts/Camera/)
 D Assets/Scripts/CameraZoomController.cs.meta (moved -> Assets/Scripts/Camera/, GUID preserved)
 D Assets/Scripts/CinemachineThirdPersonTarget.cs      (retired)
 D Assets/Scripts/CinemachineThirdPersonTarget.cs.meta (retired)
 M Assets/Scripts/PlayerMotor.cs
 M Assets/Settings/Mobile_Renderer.asset
 M Assets/Settings/PC_RPAsset.asset
 M Assets/Settings/PC_Renderer.asset
 M Assets/Settings/SampleSceneProfile.asset
 M ProjectSettings/EditorBuildSettings.asset
?? .agents/
?? .cursor/rules/anim-migration-memory.mdc
?? .cursor/rules/core-memory.mdc
?? .vsconfig
?? Assets/Materials/Stylized/
?? Assets/Scripts/Camera/
?? Assets/Settings/Camera/
?? Assets/Settings/PixelPass_Archive/
?? Assets/Shaders/Stylized/
?? Docs/
```

---

## 6. Next Migration Milestones (Where to Pick Up Next)

1. **Niko Character & Wardrobe Import** (`unity-character-asset` skill):
   - Import `niko.glb`, `hair.glb`, `niko-eyes.png`, and modular clothes (`top`, `bottom`, `shoes`, `cape`) from `../RigelFrix.github.io` into `Assets/Characters/Niko/`.
   - Wire materials with `Stylized/Character Lit` (enabling **Face Material Mode** for face/skin and **Hair Material Mode** for hair angel-ring sheen), cape spring bones, and mutable-bone-safe wardrobe swaps.
2. **Animation Pipeline** (`unity-niko-animation` skill):
   - Import Cascadeur/Mixamo FBX animations and build a deterministic Three.js JSON → Unity `.anim` importer with root/yaw extraction for authored clips (`idle`, `jump-*`, `fall-*`, `medium-land`, `climb-*`, `turn-180`, `stop-mirror`, `one-punch`, `punch-combo`).
3. **Movement Gym & Locomotion**:
   - Build a native human-editable Unity Movement Gym scene (drop towers, `1.10/1.35/1.60/1.70/1.90/2.55 m` ledges, low vault blocks, ramps, stairs, precision pads).
   - Port Niko's gait ladder (`4.6` → `8.5` → `10.5 m/s` after `0.65 s`), `direct-180` vs `arc` turns, sprint stop, 3-tier real-gravity jump + coyote + `applyLandCushion`, 3-tier landings wired to `CameraImpulseFeedback.AddVerticalImpact`, and run/sprint-only roll.
4. **Climbing & Vaulting**:
   - Port surface probe, `0.56 s` low vault, short-wall direct height-matched `climb-up` (`topY - baseY < lipOffsetY + 0.02`), hang/shimmy/wall-climb, ballistic-apex guard, and movement-preserving exits (`norm >= 0.76`).
5. **Combat, VFX & Boss**:
   - Port Flying Knee, One Punch, Xiphos + Longsword grips, arm/blade smear via `PixelPassApplyVertexEffects`, hitstop flashes via `ScreenImpactDirector` + `CameraImpulseFeedback.AddShake`, rebind `ScreenImpactTestTrigger` off `F`, and port the Northern Cove boss.
