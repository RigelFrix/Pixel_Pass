# Niko Animation Direction: Gameplay-Camera Choreography & Stylized Anime Combat

This document is the canonical creative and technical standard for all character animations in `Pixel_Pass`.

---

## 1. Core Philosophy: Believable Mechanics, Exaggerated Expression

Every animation must feel **deliberately choreographed** — never mechanically assembled from generic martial-arts templates or stiffly patched keyframes.

1. **Choreograph first; tune curves second:**
   - Before touching bone angles, design the move's **physical story and silhouette progression**: where the weight starts, how the hips build torque, which limb is the weapon, what every supporting limb is doing to stabilize or power it, and where the momentum goes afterward.
   - Treat each animation as its own distinct character moment. Our original dramatic low-crouch **Grounded Tornado Kick** (`GroundedTornadoKickAlt`) is a great benchmark for *how bold exaggeration and explosive timing can feel*, **not** a universal template to copy onto every kick, punch, or movement.
2. **Believable mechanics power the exaggeration:**
   - Grounded weight transfer, planted pivot feet (`Z ≈ 0.006 m`), hip-driven torque, and counter-rotation give stylized poses physical weight.
   - Never use conservative real-world range-of-motion caps to flatten a crouch or dull an impact silhouette — and never break anatomical clarity (no backward knees/elbows, no floating rear feet on grounded plants, no fist-in-chin/chest clipping, no mid-air floor-clamp pops).
3. **Pose-driven drama over rubbery mesh scaling:**
   - Silhouettes, angular arcs, and timing contrast carry the anime feel. Keep runtime Squash & Stretch restrained and solid-bodied (`0.94–1.06` pelvis/spine, `<= 1.12` peak striking limb on whip frames only, near-`1.00` Head counter-scale, hard clamp `[0.90, 1.13]`).

---

## 2. Gameplay-Camera-First Choreography (`45.71°` Orthographic)

Gameplay-camera readability is a **primary design constraint from frame 0**, not merely a final sign-off check.

| Parameter | Exact Project Value | Choreography Consequence |
| --- | --- | --- |
| Projection | **Orthographic** | Zero perspective foreshortening toward the camera; height and distance read purely through silhouette shape, limb separation, ground shadow offset, and radial extension. |
| Pitch (`pitchDegrees`) | **`45.710593°`** (`atan2(58, sqrt(40² + 40²))`) | Steep top-down diagonal. Purely vertical/upright actions collapse under the head and shoulders (`cos 45.71° ≈ 0.70`), whereas **angled torso inclination, low ground-skimming radial sweeps, and long diagonal lances** project boldly across screen space (`sin 45.71° ≈ 0.72`). |
| Initial Yaw (`initialYawDegrees`) | **`225°`** (free `360°` orbit) | Poses must read unmistakably from `game_front45`, `game_rear45`, and `game_side90`, never relying on one lucky angle. |
| Framing | `playerChestHeight = 1.2 m`, `orthoHalfH = 7.75 m` (`15.5 m` tall @ `1.0×`) | Niko occupies **`~10–14%` of viewport height**. One dominant weapon line plus clean negative space beats busy, cluttered flailing every time. |

### Exact Blender Evaluation Camera Vectors (`Niko_Body.fbx` Space)
In Blender (`Niko_Body.fbx`), Niko faces **`-Y`**, Niko's right is **`-X`**, up is **`+Z`**. Around anchor `T = (0, -0.05, 1.05)` at `followDistance = 16.0 m`:
- **`game_front45`** *(Unity `initialYaw = 225°` when Niko faces `+Z`)*: `T + (-7.900, -7.900, +11.453)` | `ORTHO`
- **`game_rear45`** *(moving diagonally away/up-screen)*: `T + (-7.900, +7.900, +11.453)` | `ORTHO`
- **`game_side90`** *(moving laterally across screen)*: `T + (-11.172, 0.000, +11.453)` | `ORTHO`

---

## 3. Purposeful Whole-Body Roles (Zero Flapping Limbs)

Every body part must have an **intentional mechanical and visual job** on every frame — never decorative secondary flailing:

1. **Arms and hands (explicit martial roles — NEVER random wing-flapping):**
   - Do **not** fling both arms straight out symmetrically to the sides (`roll ±85°`, straight elbows) just to "fill space." From a `45.71°` overhead camera, symmetrical straight arms read like awkward bird-flapping and visually fight the kicking/striking limb.
   - Assign each arm a clear, asymmetric physical job per phase:
     - **Torque *Hikite* Pull:** Clenched fist snapped tight to the ribcage/hip with a crisp bent elbow (`65°–105°`) to drive hip rotation and keep the striking leg's silhouette razor-clean.
     - **Tripod / Floor Brace:** Reaching decisively down toward the ground with an open bracing palm during ultra-low sweeps or superhero crouch landings.
     - **Compact Counterweight / Guard:** Purposeful bent-elbow counterweight (`35°–65°`) balancing a steep high-kick torso tilt or framing an aerial launch.
     - **Leading Sight / Follow-Through Trail:** Extended only when physically earned (e.g., an open lead sighting hand on a smash punch wind-up, or a trailing balance wing on a heavy landing crouch).
   - **Match hand shape to intent:** Clenched boxing fists for torque/guard/strikes, open splayed palm for floor braces or sighting — never leave slack idle fingers on combat moves.
2. **Pelvis, hips, and legs:**
   - Lead every strike from the **pelvis and supporting foot**. Grounded plants stay planted (`Z ≈ 0.006 m`) while the kicking leg travels along a clear, readable radial arc (`low sweep`, `diagonal rising slash`, `overhead aerial volley`) whose height and direction communicate force immediately.
3. **Torso, shoulders, and clavicles:**
   - Drive deliberate compression, twist, and counter-rotation across `Spine` → `Spine1` → `Spine2` and `LeftShoulder`/`RightShoulder` so the upper body amplifies the strike rather than riding like a rigid cylinder.
4. **Head and gaze:**
   - Connect head pitch/yaw to the torso's momentum while spotting the target cleanly through anticipation and contact — never bobbing independently.

---

## 4. Timing, Spacing, Overlap & Combo Identity

Smoothness comes from **deliberate timing contrast, clean spacing, and staggered overlapping action** — never from slowing the entire clip down.

1. **Distinct timing per phase (never uniform pacing):**
   - **Anticipation:** Compact, coiled, readable weight shift (living motion, zero frozen robotic pauses).
   - **Acceleration & Impact:** Sharp 3–6 frame explosive snap (`40–65°/f` on the weapon limb) into a high-contrast contact silhouette with clear reach and impact emphasis.
   - **Follow-Through & Recovery:** Carry momentum naturally past the strike line into either a **bone-matched combo chain plant (`< 0.1°` seam)** or a poised, balanced recovery stance.
2. **Staggered overlapping action:**
   - Offset the chain so body parts fire in physical order rather than locking together like an action figure: supporting foot & hips lead (`0f`), torso/shoulders whip through (`+1–2f`), weapon limb snaps last with rubber-band acceleration, and recoil settles progressively back to balance.
3. **Distinct identity across combo hits:**
   - Vary **height plane, rotational direction, weight level, and rhythm** across consecutive attacks (for example: Hit 1 = ultra-low CCW tripod ground-skimming sweep → Hit 2 = tall rising CW diagonal high crescent slash → Hit 3 = soaring CCW aerial tornado volley into a grounded heroic crouch landing). Each hit must look unmistakably different from the previous one at `1.0×` zoom.

---

## 5. Multi-View Verification Protocol (Mandatory Before Shipping)

Audit every new or reworked clip with **`Tools/niko_anim_camera_preview.py`** before wiring or declaring done:

1. **Primary — Actual Gameplay Orthographic Views (`45.71°` pitch, `ORTHO`):** `game_front45`, `game_rear45`, `game_side90`, plus `--gameplay-scale` (`ortho_scale = 15.5`, true `1.0×` zoom). Reject any clip with flapping/purposeless arms, confusing limb overlap, flat vertical collapse, or unclear attack direction.
2. **Secondary — Level Side & Front Views (`anat_side`, `anat_front`):** Verify line of action, joint bend cleanliness, grounded foot contact (`Z ≈ 0.006 m`, zero floating rear feet on grounded plants), and self-clipping.
3. **Tertiary — Low 3/4 Hero View (`hero_3q`):** Verify 3D depth, hip/shoulder counter-rotation, and rotational continuity.
4. **Seam & Guardrail Check:** Verify `< 0.1°` bone delta at every chained transition, quaternion hemisphere continuity (`dot >= 0`), continuous `hipY` (zero floor-clamp pops), and clean deformation on the refined all-quad `Niko_Body.fbx`.

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools\niko_anim_camera_preview.py -- `
  --clip Assets\Characters\Niko\Data\low-kick.json `
  --out <output_png_path> `
  --gameplay-scale --audit-all
```
