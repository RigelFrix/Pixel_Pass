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
- Fix any anatomical or orthographic readability issues before reporting done.
