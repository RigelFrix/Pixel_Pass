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

## 3. Natural Humanoid Motion Principles
- **Drive weight from the Hips/Pelvis:** Control center-of-mass translation and subtle vertical bob from the pelvis/root bone. Keep planted feet grounded (using IK targets if present, or compensating leg math) to prevent foot sliding.
- **Block key poses first:** For locomotion (walk/run/pivot), keyframe Contact, Down, Passing, and Up (or Plant, Apex/Check, Whip, Drive-Out) poses before refining.
- **Counter-rotation & overlap:** Counter-rotate the chest/shoulders against the pelvis, and offset arm, hand, and head motion by 1–3 frames for natural follow-through.

## 4. Curves, Timing, and Seamless Loops
- Insert keyframes cleanly with `keyframe_insert(data_path=..., frame=...)`.
- Set F-Curve interpolation to smooth `BEZIER` with `AUTO_CLAMPED` handles by default (avoiding robotic `LINEAR` motion or wild overshoot).
- For looping animations (idle, walk, run), ensure the first and last frames have identical pose values and matching curve tangents.

## 5. Visual Verification via Blender MCP
- After running an animation script, scrub to key frames (start, midpoint, and peak poses) and use Blender MCP's `look` tool (`mode="frames"` or `mode="angles"`, `shading="solid"` / `"material"` / `"xray"`) to verify there are no twisted limbs, mesh clipping, or floating feet.
- Fix any visual issues before reporting done.
