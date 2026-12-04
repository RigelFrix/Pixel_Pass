# Core Memory: Pixel_Pass (Unity Niko Game Migration)

Keep this file under ~80 lines (~6 KB) and synced with `.cursor/rules/core-memory.mdc`. Patch changed lines in-place; move deep specs to `Docs/`.

## Project & Migration Goal
- **Engine:** Unity `6000.3.10f1` (URP `17.5.0`, Cinemachine `3.1.7`, Input System `1.20.0`, Test Framework `1.7.0`). Branch: `main` (`https://github.com/RigelFrix/Pixel_Pass.git`).
- **Direction:** Migrate Niko's stylized movement-first action/exploration game from sibling repo `../RigelFrix.github.io` into Unity 6 URP using its **normal (non-pixelated) RigelFrix stylized shader pipeline** (`Assets/Shaders/Stylized/`, 4× MSAA, Genshin cel character + clip-space albedo-tinted outlines, 3-band world toon + see-through dither, shared Dylearn clouds + grass, sibling Screen Impact). The original PixelPass 3D pixel-art pipeline is **safely archived** (not deleted) under `Assets/PixelPass/` and `Assets/Settings/PixelPass_Archive/`.
- **Developer-first standard:** Every migrated system must be native, human-editable in the Unity Editor (scenes, prefabs, ScriptableObjects, shaders, materials, Inspector parameters, clean modular scripts), readable, and free of AI-only maintenance dependencies or web-portfolio baggage.
- **Shader & visual hygiene:** Never delete archived `Assets/PixelPass/` shaders/materials; if editing archived PixelPass files follow `.cursor/rules/pixelpass-core-visual.mdc` and `.cursor/rules/pixelpass-vertex-vfx.mdc`. Keep vertex VFX on `PixelPassApplyVertexEffects`, Screen Impact as sibling (`_BaseMap`/`_BaseColor` compatible), and URP 17 `_CLUSTER_LIGHT_LOOP` `InputData` initialized before additional light loops.

## Build, Compile & Verification
- **Mandatory C# check after every script edit:** `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1` (Unity bundled Roslyn on `Assembly-CSharp` + `Assembly-CSharp-Editor`; PowerShell uses `;`, not `&&`). Refresh `.csproj` in Unity after adding packages/assemblies.
- **Play Mode debugging:** Read `Logs/dev-session.log` (**Tools → Dev Log → Enabled**, `.cursor/rules/dev-log.mdc`) instead of asking for Console pastebacks. API: `DevLog.Event/Action/Info/Warn/Section/Block`.
- **Diagnostics & keys:** `H` dumps Screen Impact state (`ScreenImpactDiagnostics.LogReport`); `F` currently triggers `ScreenImpactTestTrigger` (rebind when wiring Niko combat `F`). Lock-on uses `MMB` / `T`; empty `MMB` aims character + camera without walking.
- **Asset tooling:** `node`, `python`, and `../RigelFrix.github.io/.impeccable/tools/` are local. Keep `Docs/` and `.agents/` outside `Assets/` (no `.meta` spam).

## Deep Reference Docs & Skills (Read On Demand)
- **Migration spec & RigelFrix inventory:** `Docs/migration-reference.md`, `Docs/camera-migration-notes.md`, `Docs/stylized-shader-migration.md`.
- **PixelPass architecture:** `Docs/pixelpass-architecture.md`, `Assets/PixelPass/World/WORLD_LIGHTING.md`, `Assets/Scripts/ScreenImpact/SCREEN_IMPACT_HANDOFF.md`.
- **Workspace skills (`.agents/skills/`):** `unity-niko-migration`, `unity-niko-animation`, `unity-character-asset`, `pixelpass-vfx-and-impact`, `pixelpass-unity-verify`.

## Ownership Map (One Owner Per Concern)
| Concern | Owner | Notes |
| --- | --- | --- |
| Active stylized shaders & materials | `Assets/Shaders/Stylized/`, `Assets/Materials/Stylized/` | Migrated RigelFrix `Stylized/Character Lit` (Genshin cel + clip-space outline) & `Stylized/World Toon Lit` (3-band ramp + rim + see-through dither); URP 17 + smear + ScreenImpact compatible |
| Archived PixelPass pixel-art look & vertex VFX | `Assets/PixelPass/`, `Assets/Settings/PixelPass_Archive/` | Safely archived (disabled on active URP renderers/camera, zero files deleted); vertex VFX via `PixelPassApplyVertexEffects` + MPB in `Awake` |
| World sun, clouds, wind, god rays | `Assets/PixelPass/World/` | `PixelPassWorldLighting`, `PixelPassWorldWind`, volumetric rays |
| Instanced grass & displacement | `Assets/PixelPass/Grass/` | `PixelPassGrassField`, `PixelPassGrassCharacterDriver` |
| Hit impact flash / silhouette floor | `Assets/Scripts/ScreenImpact/` | Sibling (`AfterRenderingPostProcessing + 1`); new effects = `ScreenImpactTintFlash` step fields |
| Camera rig, orbit, peek, zoom, targeting, impulse | `Assets/Scripts/Camera/`, `Assets/Settings/Camera/DefaultCameraSettings.asset` | Pure RigelFrix `CameraRig`: `GameCameraController` (`FollowTarget -> PlayerModel`), `CameraInputHandler`, `CameraZoomController` (scales ortho size when `PixelPerfectGrid` is disabled, or strictly via `SetRuntimeZoomMultiplier` when enabled), `CameraImpulseFeedback`, `CameraOcclusionBroadcaster`, `CameraTargeting`, `CameraTargetable` |
| Dev logging | `Assets/Scripts/DevLog/DevLog.cs` | Session telemetry at `Logs/dev-session.log` |
| Player baseline & future migrated modules | `PlayerMotor.cs`, `AnimationManager.cs` → `Assets/Scripts/{Locomotion,Character,Combat,DevGym}/` | Keep `PlayerMotor` thin; mirror RigelFrix modular split (loco, climb, wardrobe, combat, boss) |

## Current State Summary
- **Stylized shaders migrated & PixelPass archived (Compile + GUID verified, Unity Editor visual check pending):** Active URP uses 4× MSAA (`PC_RPAsset`), `Outlined Pixelate` & `PixelPerfectGrid` disabled (original presets copied to `Assets/Settings/PixelPass_Archive/`, `Assets/PixelPass/` completely intact), `SampleScene.unity` wired to `Assets/Materials/Stylized/` (`Stylized/Character Lit` on `Y Bot`/`sword`, `Stylized/World Toon Lit` on props/blocks), Bloom `1.24 / 0.26` & Vignette `0.11`.
- **Camera system migrated (Compile + EditMode tests ready, Play Mode eye-check pending):** Pure RigelFrix `CameraRig` in `SampleScene.unity` (`FollowTarget -> PlayerModel`, `DefaultCameraSettings.asset`, `45.71°` pitch, `225°` yaw, `16 m` distance, `6..18/s` follow, `keepInFrame` `0.35`, move-gated `0.80/0.45 m` UI/orbit/touch-gated cursor peek, RMB `0.12°/px` + gamepad orbit, smooth `14/s` wheel & instant pinch zoom supporting both normal ortho mode and archived `PixelPerfectGrid`, `MMB`/`T` lock-on + empty-MMB `aimAt`, see-through shader globals, unsnapped shake & landing dip, EditMode tests in `CameraSystemTests.cs`). Retired `CinemachineThirdPersonTarget.cs` and `CameraCollisionResolver.cs`.
- **Remaining baseline (`SampleScene.unity`):** Placeholder `Assets/Characters/Y Bot.fbx` + `Player Animation.controller` + basic `PlayerMotor`/`AnimationManager`. No Niko assets, clips, wardrobe, climbing, combat, or Movement Gym imported yet.

## Migration Roadmap (Open Tasks)
1. **Niko & Wardrobe import:** `niko.glb`, `hair.glb`, `niko-eyes.png`, modular clothes (`top`, `bottom`, `shoes`, `cape`) under `Assets/Characters/Niko/` with `Stylized/Character Lit` (Genshin cel + clip-space albedo-tinted outline + Face/Hair modes), cape spring bones, and mutable-bone-safe wardrobe swaps.
2. **Animation pipeline:** Import Cascadeur/Mixamo FBXs and build deterministic Three.js JSON → Unity `.anim` + root/yaw curve importer for authored/trimmed clips (`idle`, `jump-*`, `fall-*`, `medium-land`, `climb-*`, `turn-180`, `stop-mirror`, `one-punch`, `punch-combo`).
3. **Movement Gym & Locomotion:** Build Unity Movement Gym (drop towers, `1.10/1.35/1.60/1.70/1.90/2.55 m` ledges, low vault blocks, ramps, stairs, precision pads); port gait ladder (`4.6` → `8.5` → `10.5` after `0.65 s`), `direct-180` vs `arc`, sprint stop, 3-tier real-gravity jump + coyote + `applyLandCushion`, 3-tier landings (wired to `CameraImpulseFeedback.AddVerticalImpact`), run/sprint-only roll.
4. **Climbing & Vaulting:** Port surface probe, `0.56 s` low vault, short-wall direct height-matched `climb-up` (`topY - baseY < lipOffsetY + 0.02`), hang/shimmy/wall-climb, ballistic-apex guard, movement-preserving exits (`norm >= 0.76`).
5. **Combat, VFX & Boss:** Flying Knee, One Punch, Xiphos + Longsword grips, arm/blade smear via `PixelPassApplyVertexEffects`, hitstop flashes via `ScreenImpactDirector` + `CameraImpulseFeedback.AddShake`, rebind `ScreenImpactTestTrigger` off `F`, Northern Cove boss.

## Standing Constraints & Rejected Approaches
- **Never repeat from RigelFrix:** No runtime climbing hand IK; no playback speed multipliers to "fix" pacing; no forcing short walls into overhead hang; no delayed input queues during locked states/staggers; no idle auto camera-facing; no click-to-move; no separate running-jump landing state (`applyLandCushion` only); no leg-mask mixing across incompatible hips; never assume clothing/cape bone maps stay immutable.
- **Never repeat from PixelPass:** No writing `Camera.orthographicSize` while grid drives size; no `UsePass` URP Lit shadow/depth passes; no `MaterialPropertyBlock` field initializers (create in `Awake`); no second Screen Impact renderer feature; never run Screen Impact at `AfterRendering`.
- **Workflow & replies:** Use Cursor/Antigravity, never Windsurf. Replies concise, direct, English (no Tagalog); never end with "I can…" or use "If you want". Verify C# with `Tools\compile-check.ps1` and patch both core-memory files in-place when milestones land.
