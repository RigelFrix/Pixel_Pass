---
name: blender-mcp-humanoid-animation
description: >-
  Guides live Blender MCP 3D humanoid rigging and keyframe animation workflows:
  inspecting the active scene and armature before writing code, safe POSE-mode
  Action authoring, pelvis-driven weight & counter-rotation principles, smooth
  BEZIER/AUTO_CLAMPED F-Curves, seamless loops, and visual viewport verification
  via Blender MCP. Use for all character rigging and animation tasks in Blender.
---

# Blender MCP 3D Humanoid Animation Workflow

Mandatory workflow for all character rigging and animation tasks using live Blender MCP in this workspace.

## 1. Inspect the Live Scene First (Never Guess Bone Names)
- Before writing any animation code, use Blender MCP (`get_scene_info`, `execute_blender_code`) to inspect the active scene, locate the target Armature, and list its exact bone names (e.g., Rigify, Mixamo `mixamorig:`, `CTRL_`/`DEF-` control rigs, or custom rigs), hierarchy, and current scene FPS / frame range.
- Check each target bone's `rotation_mode` (`QUATERNION` vs `XYZ`/Euler) and local axes before setting transforms.

## 2. Safe `bpy` Pose & Transform Rules
- Always operate in `POSE` mode on `armature.pose.bones` and create or assign a clean `Action` (or dedicated slot/action in Blender 5.x) so existing animations are never accidentally overwritten.
- Convert all angles with `math.radians()`.
- Respect natural human joint limits—never bend knees or elbows backward, and avoid gimbal lock on shoulders, hips, and neck.

## 3. Animation Philosophy: Gameplay-Camera Choreography & Stylized Anime Combat
Follow `Docs/animation-direction.md` on every new or refined animation:
- **Believable mechanics, exaggerated expression:** Choreograph each move with its own physical identity, weight transfer, and silhouette progression — treat the original dramatic Grounded Tornado Kick as a reference for effective exaggeration, never a universal template for unrelated moves.
- **Gameplay-camera-first posing (`45.71°` pitch, `ORTHO`, `initialYaw = 225°`, free 360° orbit, `fallbackOrthographicSize = 7.75`):** Design poses primarily for how they project from `45.71°` above across all orbit angles (`game_front45`, `game_rear45`, `game_side90`, `1.0×` zoom). Use bold inclination, clear radial extension, and uncluttered weapon silhouettes rather than flat upright stances.
- **Purposeful whole-body roles (zero flapping arms):** Every limb must serve a physical purpose — tight bent-elbow *hikite* torque pull, open-palm floor/tripod brace, compact martial counterweight guard, or earned trailing wing, with matching clenched-fist or open-palm hand shapes. Never throw both arms straight out symmetrically like flapping wings.
- **Fluidity via timing, spacing, and staggered overlap (not slower playback):** Build compact living anticipation, sharp 3–6 frame explosive snaps, staggered pelvis → torso → shoulder → limb overlap, and natural momentum follow-through into `< 0.1°` chained plants or clean recovery poses.
- **Pose-driven exaggeration with restrained Squash & Stretch:** Keep runtime mesh S&S solid-bodied (`0.94–1.06` body, `<= 1.12` peak limb whip only, hard clamp `[0.90, 1.13]`), and enforce clean breakage guardrails (no backward knees/elbows, no fist-in-chin clipping, grounded plants `Z ≈ 0.006 m`, zero landing pops).

## 4. Curves, Timing, and Seamless Loops
- Insert keyframes cleanly with `keyframe_insert(data_path=..., frame=...)`.
- Set F-Curve interpolation to smooth `BEZIER` with `AUTO_CLAMPED` handles by default (avoiding robotic `LINEAR` motion or wild overshoot), or PCHIP spline authoring in Python exporters.
- For looping animations (idle, walk, run), ensure the first and last frames have identical pose values and matching curve tangents; for chained clips, verify `< 0.1°` bone handoff error.

## 5. Multi-View Visual Verification (Gameplay Camera First)
- Always evaluate poses from **multiple viewpoints** via `Tools/niko_anim_camera_preview.py` (or matching Blender MCP `look` cameras):
  1. **Primary — Actual Gameplay Orthographic Views (`45.71°` pitch, `ORTHO`):** Front-Right 45° (`initialYaw = 225°` parity), Rear-Right 45°, and Cross-Screen Lateral 90° (plus `--gameplay-scale` for true `ortho_scale = 15.5` legibility). Judge silhouette, limb overlap, airborne separation, and visual impact here first.
  2. **Secondary — Level Side & Front Views:** Verify joint angles, proportions, lean, center of mass, and ground contact.
  3. **Tertiary — Low 3/4 Perspective View:** Inspect depth overlap, self-clipping, and 3D rotational continuity.
- **Tight Hand & Hilt Close-Up Verification (Mandatory for Weapon/Hand Poses):** Never sign off on hand or wrist poses from a `4.2–4.6 m` full-body contact sheet alone. Render a dedicated `hand_closeup` orthographic camera (`ortho_scale <= 0.90 m`, `512×512`) tracking the target hand and weapon hilt, and visually inspect finger wrap, palm contact, and wrist alignment before sign-off.
- **Evaluated `depsgraph` Numerical Hand & Joint Audit (Pre-Export Gate):** Before exporting any CombatDummy or character `.fbx`, run an evaluated `depsgraph` per-frame audit checking:
  - Grip contact distance (`<= 0.015 m` between secondary grip socket and off-hand on 2H frames)
  - Palm/blade axis alignment
  - Anatomical wrist bend/twist limits
  - Elbow bend range (`15°–165°`) and torso ribcage clearance (`>= 16.5 cm` from `Hips→Neck`)
  - Unity Humanoid Hand twist budget (`<= 10°` axial roll on `*Hand`; absorb pronation/supination into `*ForeArm`)
  - Quaternion hemisphere continuity (`dot >= 0` across consecutive frames)
  Loop internally on fixes until **both** the numerical audit and the `hand_closeup` visual check pass.
- Fix any anatomical or orthographic readability issues before reporting done.

## Learned Pitfalls
- **Blender CLI silently succeeds on Python audit failure** -> `blender --background --python` exits `0` even when Python raises `RuntimeError` -> Always pass `--python-exit-code 1` when gating Blender exports or `depsgraph` audits in shell pipelines.
- **Unity Humanoid drops `Hand` twist / double-write quat flips** -> Unity Humanoid `Hand` has 0 axial twist DOF and calling `set_bone_world_rot` twice on `ForeArm` in one frame corrupts `_prev_quat` hemisphere continuity -> Absorb `>= 98%` forearm twist into `ForeArm`, write `ForeArm` once per frame, and re-solve 2-bone IK after any hand-orientation clamp so 2H palms stay locked on hilts.
- **Unconstrained 2H elbow swivel clips the torso** -> Swiveling the off-hand elbow pole freely toward `-hand_fwd` passes numeric wrist/grip checks while driving `LeftForeArm` through the abdomen, and discrete clearance thresholds cause single-frame wrist pops -> Enforce continuous minimum-displacement ribcage push-out and verify `512×512` close-ups before export.
- **2-bone IK shin/arm `180°` axial flips on deep bends** -> Building limb frames via `orient_bone_y_z(limb_dir, pole_hint)` hits a collinear singularity when a deeply bent shin points anti-parallel to the forward knee pole or an upper arm aligns with `-chest_up` -> Orient 2-bone hinges from the bend-plane normal (`shin × thigh` for knee `+X`; `ua × fa` / `fa × ua` for elbow `+Z`) and gate exporters on per-frame `maxStepDeg <= 48°`.
- **World-up arm poles on pitched torsos cause `180°` shoulder twist** -> Solving arm IK with a world-space `-Z` pole while `Spine2` pitches forward rotates `*Arm` up to `179°` axially in the shoulder socket and hyperextends the humerus behind the torso -> Solve arm targets and elbow poles in `Spine2`'s evaluated chest-local basis `(ch_left, ch_fwd, ch_up)` and gate exporters on per-frame `depsgraph` shoulder twist (`<= 65°`) and back-extension (`<= 34°`).
- **Inverted forearm pronation / uncompensated wrist rest offset / mirrored asymmetric idle seams** -> Writing `ha_pb` to `q_fa` directly ignores `ForeArm->Hand` rest offset (`~14°` kink/`9°` twist), using `-sgn * pron_deg` around `fa_dir` supinates palms upward on forward-pointing arms while swept-back rear-pointing forearms reverse the pronation sign, and sagittally mirroring a clip whose endpoints blend to asymmetric `LockIdle` flips arms violently on entry/exit -> Apply `+sgn * pron_deg` on forward-reaching arms (flip sign / use negative `pron_deg` on swept-back arms and verify evaluated `palmZ <= 0.25`), orient neutral hands via `q_fa @ (rest_fa.inverted() @ rest_hand)`, author native right-side clips when recovering to asymmetric `LockIdle`, and gate on `0.72 m` hand close-ups + `depsgraph` palm/wrist/hand-knee audits.
- **Direct arm slerp across `~90–105°` spine pitch flip causes overhead windmill or `180°` shoulder twist** -> Slerping `*Arm` directly between upright `LockIdle` and a deep backward/forward torso arch arcs arms overhead (`handZ > 1.4 m`) in local space, while world-space slerp twists the humerus `~178°` inside the rotating shoulder socket -> Anchor launch and recovery transition waypoints on Cascadeur's own authored mid-transition frames (or mid-arc FK waypoints) and gate exporters on `handZ` ceiling + per-frame `depsgraph` shoulder twist.
