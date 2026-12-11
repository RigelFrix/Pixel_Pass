---
name: unity-niko-animation
description: >-
  Imports, converts, retargets, wires, and debugs Cascadeur/Mixamo FBX and
  authored RigelFrix Niko JSON animations in Unity (Pixel_Pass), including
  root-motion extraction, single-clock playback, phase/hemisphere matching,
  pose authoring checks, and numeric verification. Use when adding, converting,
  replacing, or debugging any character animation or when motion looks slow,
  cropped, sliding, snapping, facing the wrong way, or clipping the floor.
---

# Unity Niko Animation Pipeline & Diagnostics

How to bring Niko's Cascadeur/Mixamo `.fbx` files and authored `RigelFrix.github.io` `.json` clips into Unity (`Pixel_Pass`) so the game plays every animation faithfully. Adapted from the RigelFrix pipeline after the sprint 180° turn post-mortem; see [turn-180-case.md](turn-180-case.md) for the worked root-motion reference.

## The Principle

**The source clip is the truth. The game plays it back; it does not re-invent it.**

Whenever gameplay code substitutes guessed brake curves, arbitrary speed multipliers, mid-clip root snaps, or premature exit blends for what the animator authored, the result reads as slow, cropped, sliding, or twisting.

1. **Measure** the source before writing Unity code (frame count, authored FPS, apex/plant windows, root travel, hip/chest heading, foot floor height).
2. **Preserve or extract** root travel and root yaw into explicit data curves beside the clip.
3. **Play back** pose, root travel, and root yaw on **one shared clock**.
4. **Verify** runtime motion numerically against the source measurements via `DevLog` / Movement Gym tests.

## Two Source Paths in `../RigelFrix.github.io/assets/niko/`

Check `Docs/migration-reference.md` (§2.2) first so you pick the right source:

### Path A: Raw Cascadeur / Mixamo `.fbx`
- Archive the untouched source `.fbx` inside `Assets/Characters/Niko/SourceFBX/` (never overwrite earlier takes).
- Probe before configuring Unity's ModelImporter (`node .impeccable/tools/run-tool.mjs .impeccable/tools/anim-probe.mjs <fbxPath>` in `../RigelFrix.github.io`, then delete `.temp-tool.mjs` there).
- Decide authored FPS by **entry speed** vs game gait speeds (jog `4.6`, run `8.5`, sprint `10.5`) and sibling clips (Cascadeur scenes are often 60 fps even when re-baked at 30 fps timestamps).
- Verify whether the clip is **in-place** (`endFwd < 0.25` model units) or **root-motion** (feet plant while body travels/turns).

### Path B: Authored / Trimmed Niko-Space `.json` -> Unity `.anim`
- Clips like `idle`, `jump-walk`, `jump-big`, `fall-idle`, `fall-run`, `medium-land`, `climb-vault`, `climb-up` (`f44..f104`), `climb-grab/hang/wall/shimmy`, `turn-180`, `stop-mirror`, `one-punch`, and `punch-combo` carry bespoke poses, trimmed timing, scale squash/stretch, or root curves (`root`, `yawCurve`, `apexFrame`, `toeFloor`) that do **not** exist in raw FBXs.
- Convert them via a deterministic Unity Editor importer (`Assets/Editor/NikoJsonClipImporter.cs`) into `.anim` (`AnimationClip`) + companion ScriptableObject metadata (`NikoClipMetadata`):
  - Map the 65 bone paths (stripped `mixamorig` names -> Niko's actual Unity Transform hierarchy paths).
  - Convert right-handed Three.js local positions/quaternions to Unity's left-handed coordinate space (mirror X or Z consistently with the imported `niko` rig orientation; validate on T-pose + `idle` + `turn-180` first so limbs never invert or swap left/right).
  - Enforce quaternion hemisphere continuity (`Quaternion.Dot(q[i], q[i-1]) >= 0`, negating `q[i]` otherwise) across every keyframe and call `AnimationUtility.SetEditorCurve` with consistent tangent mode.
  - Preserve bone scale tracks when present (e.g., `one-punch` RightHand squash/stretch).
  - Strip baked vertical jump lift from jump clips so real Unity gravity drives root Y with zero double-lift.

## Playback & Transition Rules

- **Single shared clock:** For root-motion and precision clips (`turn-180`, `stop`, `climb-up`, `climb-vault`, `jump`, `roll`, `combat`), drive pose time (`PlayableGraph` / `AnimationClipPlayable.SetTime` or normalized state time), root travel deltas, and root yaw from one normalized `timer / duration` clock.
- **Root travel by curve deltas:** Move the character controller by `(sampleRoot(norm) - sampleRoot(prevNorm)) * armatureScale` along the move's start forward/left basis, plus entry-speed carry eased to zero before the first foot plant. Never integrate a made-up brake curve under planted feet.
- **Exclusive one-shot weights + pose inertia:** Do not crossfade two radically different full-body clips by Animator weight averaging (wrings limbs). Snapshot bone transforms on entry (`~0.08 s` slerp bridge) and on exact clip end (`~0.14 s` slerp bridge onto a phase-matched live running loop).
- **Jog <-> Sprint:** Soft full-body crossfade with hysteresis and phase matching. **Never** apply a leg AvatarMask from one gait over blended hips of another gait.
- **Lock out procedural overlays during root-motion / aerial moves:** Disable foot IK, lean/bank, head aim, and steering while a root-motion or aerial move owns the body.
- **Climbing & Short Walls:**
  - Keep runtime climbing hand IK **disconnected** (rejected in RigelFrix).
  - Keep `climb-up` at authored pacing (`1.541 s`, `mantleAnimScale = 1`); never speed-multiply to "fix" feel.
  - Route walls shorter than `lipOffsetY + 0.02` straight into height/toe-clearance-matched `climb-up` instead of clamping an overhead hang.
  - Exit `climb-up` and `climb-vault` early (`norm >= 0.76`) straight into jog/run when movement input is held so idle never flashes.
- **Mutable wardrobe bone safety:** When capturing/restoring bone poses around post-Animator/Playable adjustments, store the `Transform` reference alongside each bone name and skip any bone that was destroyed or replaced during cape/clothing swaps.
- **Zero delayed input queues:** Never queue jump, roll, mantle, or facing clicks pressed during locked animations or staggers.

## Pose Authoring & Visual Polish Discipline

Follow `Docs/animation-direction.md` for all newly authored or refined poses (**Believable Mechanics, Exaggerated Expression — Gameplay-Camera-First Choreography**):
1. **Choreograph for the `45.71°` orthographic gameplay camera from frame 0** (not merely as a final check). Design unmistakable silhouettes, radial limb projection, and distinct movement identity per attack (varying height plane, spin direction, weight level, and rhythm) — treat our original dramatic Grounded Tornado Kick as a benchmark for bold exaggeration, never as a one-size-fits-all template.
2. **Give every body part a deliberate martial role (zero flapping limbs):** Assign each arm a clear physical job (tight clenched-fist *hikite* torque pull, grounded open-palm tripod floor brace, compact bent-elbow counterweight guard, or earned trailing wing) and match finger poses to intent — never fling both arms straight out symmetrically to the sides.
3. **Achieve fluidity through timing contrast & staggered overlap, not slower playback:** Pair compact living anticipation with sharp 3–6 frame explosive snaps, staggered hip → torso → shoulder → weapon-limb overlap, and natural follow-through into `< 0.1°` bone-matched combo plants or poised recovery stances, while keeping runtime Squash & Stretch restrained (`0.94–1.06` body, `<= 1.12` peak whip limb, hard clamp `[0.90, 1.13]`).
4. **Never edit bone quaternions blind:** Audit every sequence with `Tools/niko_anim_camera_preview.py` across `game_front45`, `game_rear45`, `game_side90`, and `--gameplay-scale` (`1.0×` zoom) first, plus `anat_side`, `anat_front`, and `hero_3q`. Verify breakage guardrails numerically (grounded plants `Z ≈ 0.006 m` with no floating rear feet, airborne clearance `Z >= 0.015 m`, no backward knees/elbows, no fist-in-chin clipping, smooth `hipY` with zero floor-clamp pops).

## Symptom to Cause

| User reports | Usual cause | What to check |
| --- | --- | --- |
| "Looks slow" | Wrong FPS (30 vs 60) or re-bake doubled duration | Entry speed vs gait speed (`4.6` / `8.5` / `10.5`) |
| "Crops / cuts it" | Exit blend starts before last frame or trimmed range drops frames | Clip time reaches full `duration` before exit bridge starts |
| "Rotates in transition" | Root yaw at end + leftover hip twist doesn't match next clip, or mid-clip root snap | Hip heading across handoff; `yawCurve` extraction |
| "Planted feet slide / wrong direction" | Root travel/yaw not from clip curve, or running on a separate clock | Foot world-space drift during plant window vs source |
| "Snap at transition" | Opposite quaternion hemisphere, clip time jump, or blending to frozen pose | `Quaternion.Dot` across frames; live destination clock |
| "Broken ankles in jog<->sprint" | Leg mask over blended hips, or weight thrashing | Full-body soft blend + hysteresis + phase match |
| "Bug only on W<->S, not A<->D" | Same-finger key release gap (`40–160 ms`) drops speed below gate during skid | Log key-up/key-down gap in `DevLog`; support `releasedFromSprint` join |
| "Hands float above short ledge" | Full overhead hang clamped to base floor on short obstacle | Route `topY - baseY < lipOffsetY + 0.02` directly to `climb-up` |
| "NullRef on bone during climb + wardrobe strip" | Cached bone dictionary referenced disposed cape bones | Validate `Transform` identity before restoring bone pose |

## Do Not Repeat

- Guessed brake/acceleration curves under planted feet or snapping root yaw 180° at the plant frame.
- Stripping/pinning hip yaw with Euler angles on pitched hips (use projected `LeftUpLeg -> RightUpLeg` hip-line vector).
- Stretching clip duration or shipping playback speed multipliers (`1.45×`) to compensate for wrong FPS/pacing.
- Re-enabling runtime climbing hand IK or reintroducing a dedicated `run-jump-land` clip.

## Verification & Memory Update

1. Run `powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1`.
2. Log per-frame `DevLog` telemetry (normalized time, root yaw, hip heading, foot drift, toe clearance, state transitions) in the Movement Gym and inspect `Logs/dev-session.log`.
3. Patch `.agents/rules/core-memory.md` and `.cursor/rules/core-memory.mdc` with verified clip/state status.
