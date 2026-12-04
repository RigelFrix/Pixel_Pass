---
name: unity-niko-migration
description: >-
  Guides migrating Niko gameplay subsystems, locomotion, climbing, wardrobe,
  combat, boss behavior, and assets from the sibling RigelFrix.github.io
  Three.js project into Pixel_Pass (Unity 6 URP). Use whenever porting a
  feature, mechanic, controller, test arena, or asset from RigelFrix.github.io
  into Pixel_Pass.
---

# Unity Niko Migration Runbook (`RigelFrix.github.io` -> `Pixel_Pass`)

Step-by-step workflow for porting any system from `../RigelFrix.github.io` into `Pixel_Pass` while preserving both RigelFrix's verified gameplay feel and PixelPass's frozen 3D pixel look.

## Before Writing Code

1. Read `.agents/rules/core-memory.md` and `Docs/migration-reference.md`.
2. Read the exact owning source file(s) in `../RigelFrix.github.io/` (never rely on older conversation excerpts when the source file is right there). Check `../RigelFrix.github.io/CONVERSATION_EXPORT.md` if the rationale behind a constraint or rejected experiment is unclear.
3. Check `.cursor/rules/pixelpass-core-visual.mdc` so the migration never violates:
   - The frozen `OutlinedPixelate` / `PixelPerfectGrid` / cel `Frag` look.
   - `CameraZoomController` → `PixelPerfectGrid.SetRuntimeZoomMultiplier` (never write `Camera.orthographicSize`).
   - Vertex VFX strictly through `PixelPassApplyVertexEffects` + `MaterialPropertyBlock` created in `Awake`.
   - Screen Impact as a sibling path (`AfterRenderingPostProcessing + 1`).

## Migration Checklist

```
- [ ] 1. Read RigelFrix source module(s) and check Docs/migration-reference.md
- [ ] 2. Confirm single-owner Unity target under Assets/Scripts/<Domain>/
- [ ] 3. Map coordinate systems, units, physics, and input bindings explicitly
- [ ] 4. Preserve verified tuning constants, state gates, and rejected-approach guards
- [ ] 5. Add structured DevLog hooks for Play Mode inspection
- [ ] 6. Run Tools\compile-check.ps1 (exit code 0)
- [ ] 7. Verify in Play Mode / Movement Gym and read Logs/dev-session.log
- [ ] 8. Patch .agents/rules/core-memory.md and .cursor/rules/core-memory.mdc
```

## Core Architecture Rules

- **Developer-first, human-editable standard (Mandatory for every migration):** Build native Unity assets (prefabs, ScriptableObjects, `.anim`, scenes, standard Inspector components) that a human developer can inspect, navigate, and edit directly in the Unity Editor without running AI-only tools or opaque generators. Keep scripts modular and readable without overengineering, expose tunable gameplay parameters in the Inspector with clear `[Header]`/`[Tooltip]` labels, and never leave dependencies on `RigelFrix.github.io` web/portfolio scaffolding.
- **One owner per concern:** Keep `Assets/Scripts/PlayerMotor.cs` thin. Place migrated modules under dedicated folders (`Assets/Scripts/Camera/`, `Assets/Scripts/Locomotion/`, `Assets/Scripts/Character/`, `Assets/Scripts/Combat/`, `Assets/Scripts/DevGym/`), mirroring `RigelFrix.github.io`'s modular `loco/*.js` and `world-*.js` split.
- **Serialize tuning in ScriptableObjects / Inspector fields:** Never leave critical gait, jump, fall, climb, or camera constants hard-coded deep inside update loops.
- **Coordinate & handedness conversion:**
  - `RigelFrix.github.io` uses Three.js (right-handed, `+Y` up; Niko model nose `+X`, left `-Z`, rotated `-90°` Y to face gameplay `+Z`; `yaw = atan2(x, z)`).
  - Unity uses left-handed coordinates (`+Y` up, `+Z` forward, `+X` right). Verify facing, turn signs, and mirror symmetry numerically rather than eyeballing.
- **Input binding hygiene:** Reconcile `Assets/InputSystem_Actions.inputactions` with existing debug keys (`ScreenImpactTestTrigger` currently uses `F` and `CameraTargeting` uses `G`, which collide with Niko's `F` Flying Knee and `G` One Punch). Never introduce delayed input queues (`jumpBuffer`, `rollBuffer`, `mantleQueued`) during locked animations or staggers.
- **PixelPass integration:**
  - Character & clothing shaders: `PixelPass/Cel Character Lit` (`Shade Steps = 3`, `Band Softness = 0`).
  - Environment / gym props: `PixelPass/Stylized Toon Lit` (`Shade Steps = 3`, `Band Softness = 0`).
  - Grass trampling: connect Niko's root/feet to `PixelPassGrassCharacterDriver` instead of porting Three.js trail RTs.
  - Arm/weapon smear: route through `PixelPassSmearEffect` / `PixelPassApplyVertexEffects` (see `pixelpass-vfx-and-impact`).
  - Hit impact frames: call `ScreenImpactDirector.Play(...)` (see `pixelpass-vfx-and-impact`).

## Subsystem Cross-References

- Animations, root motion, JSON->`.anim` conversion, and transitions: read `.agents/skills/unity-niko-animation/SKILL.md`.
- GLB/FBX character rigs, hair, eyes, modular clothes, cape bones, and weapons: read `.agents/skills/unity-character-asset/SKILL.md`.
- Smear, hit flash, zoom punch, lighting, and grass hooks: read `.agents/skills/pixelpass-vfx-and-impact/SKILL.md`.
- Compile checking, `DevLog` probes, and Movement Gym verification: read `.agents/skills/pixelpass-unity-verify/SKILL.md`.

## Finish Cleanly

1. Run `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1` and confirm zero errors on both runtime and editor assemblies.
2. Report what was ported, what constants/invariants were preserved, what still needs Unity Editor scene/asset wiring or Play Mode eye-check, and any binding/key changes.
3. Patch the changed line in `.agents/rules/core-memory.md` and `.cursor/rules/core-memory.mdc` (and `Docs/migration-reference.md` if architecture ownership changed).
