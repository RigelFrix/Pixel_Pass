"""
Anatomically verified 2-bone analytical IK + FK Blender 5.2 exporter for Niko's 60fps
Directional Step-Dodge suite (`Niko_Body.fbx`, 39 frames / lastFrame=38 / 0.6333s @ 60fps):

  1. `Assets/Characters/Niko/Data/dodge-step-fwd.json`      (`Niko_DodgeStepFwd.anim` — Straight Forward `W` + Free-Roam)
  2. `Assets/Characters/Niko/Data/dodge-step-fwd-diag.json` (`Niko_DodgeStepFwdDiag.anim` / `Mirror` — Locked `W+D` / `W+A`)
  3. `Assets/Characters/Niko/Data/dodge-step-back.json`     (`Niko_DodgeStepBack.anim` / `Mirror` — Locked `S`, `S+A`, `S+D`, untouched approved drift)
  4. `Assets/Characters/Niko/Data/dodge-step-left.json`     (`Niko_DodgeStepLeft.anim` — Locked `A`)
  5. `Assets/Characters/Niko/Data/dodge-step-right.json`    (`Niko_DodgeStepRight.anim` — Locked `D`, native un-mirrored recovery into `LockIdle`)

v14 Original 60fps Anime Wide-Stretch Dash Suite (Replacing Sekiro Front / Front-Diag / Side):
  - Replaces the cramped Sekiro cross-step shuffle and folded-leg forward hop with original
    anime jet-dash choreography built for our 45.71 deg orthographic gameplay camera:
    * Ultra-low aerodynamic dive (`hipZ ~ 0.64-0.67 m`, `spineLean ~ 54-58 deg`).
    * Massive stretched dash foot separation (`>= 1.28-1.44 m` peak stride split, ZERO foot-crossing
      on side dashes) transitioning into a crisp wide dual-foot grounded slide-brake (`f15..f23`).
    * Asymmetric anime open-hand language: taut forward-cutting knife-hand lead guard paired
      with streamlined rearward-swept fanned speed-hand counterweight (zero wrist kink `0.0 deg`,
      palm anti-supination verified, zero symmetrical wing-flapping).
    * Silky staggered C2 quintic recovery (`f24..f38`) landing `< 0.1 deg` on `lock-idle.json[f00]`.
  - Preserves `export_backstep_drift_60fps` (`dodge-step-back.json`) and exact `39f / 0.6333s @ 60fps`
    (`cancelFrame=18`) timing untouched.

Mandatory per-frame evaluated `depsgraph` audit gate verifies foot split, dual-foot brake lock,
shoulders, clavicles, elbows, forearm twist, neutral wrists, palm orientation, fingertip & hand
floor clearance, hand-to-knee & ribcage clearance, neck ROM, knees, quaternion continuity, seam
error, and single-frame rotation steps.

Usage (Blender 5.2 headless):
  blender --background --python-exit-code 1 --python Tools/export-dodge-step-sekiro.py
"""
import importlib.util
import json
import math
import os
import sys
from mathutils import Matrix, Quaternion, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(SCRIPT_DIR, ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")
USER_SKID_ALT_POSE_JSON = os.path.join(LOCAL_DATA, "user-skid-alt-pose.json")

OUT_FWD_JSON = os.path.join(LOCAL_DATA, "dodge-step-fwd.json")
OUT_FREE_FWD_JSON = os.path.join(LOCAL_DATA, "dodge-step-free-fwd.json")
OUT_FWD_DIAG_JSON = os.path.join(LOCAL_DATA, "dodge-step-fwd-diag.json")
OUT_BACK_JSON = os.path.join(LOCAL_DATA, "dodge-step-back.json")
OUT_LEFT_JSON = os.path.join(LOCAL_DATA, "dodge-step-left.json")
OUT_RIGHT_JSON = os.path.join(LOCAL_DATA, "dodge-step-right.json")

_spec = importlib.util.spec_from_file_location("block_step_helpers", os.path.join(SCRIPT_DIR, "export-block-and-step.py"))
_mod = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_mod)

FPS = _mod.FPS  # 60.0
clamp = _mod.clamp
smoothstep = _mod.smoothstep
pchip_eval = _mod.pchip_eval
bl_q_to_gltf = _mod.bl_q_to_gltf
gltf_q_to_bl = _mod.gltf_q_to_bl
make_euler_gltf = _mod.make_euler_gltf
apply_world_overlays = _mod.apply_world_overlays
slerp_q = _mod.slerp_q
load_rest_pose = _mod.load_rest_pose
load_clip_f0 = _mod.load_clip_f0
setup_niko_armature = _mod.setup_niko_armature
apply_pose_to_niko = _mod.apply_pose_to_niko
measure_soles = _mod.measure_soles
build_hand_finger_quats = _mod.build_hand_finger_quats
write_clip_json = _mod.write_clip_json

N_FRAMES = 39      # lastFrame = 38 -> duration = 38/60 = 0.63333s @ 60fps
CANCEL_FRAME = 18  # 0.300s @ 60fps

# Snappy front-loaded displacement profiles over f00..f38 (unchanged timing & wiring parity)
ROOT_CURVE_FWD = [
    (0.0, 0.000), (2.0, 0.068), (4.0, 0.175), (6.0, 0.305), (8.0, 0.435),
    (10.0, 0.545), (12.0, 0.645), (16.0, 0.815), (20.0, 0.905), (24.0, 0.960),
    (28.0, 0.990), (30.0, 1.000), (38.0, 1.000),
]

ROOT_CURVE_BACK = [
    (0.0, 0.000), (2.0, 0.056), (4.0, 0.150), (6.0, 0.268), (8.0, 0.395),
    (10.0, 0.515), (12.0, 0.625), (16.0, 0.798), (20.0, 0.896), (24.0, 0.956),
    (28.0, 0.988), (30.0, 1.000), (38.0, 1.000),
]

ROOT_CURVE_SIDE = [
    (0.0, 0.000), (2.0, 0.072), (4.0, 0.172), (6.0, 0.292), (8.0, 0.415),
    (10.0, 0.525), (12.0, 0.630), (16.0, 0.802), (20.0, 0.898), (24.0, 0.958),
    (28.0, 0.988), (30.0, 1.000), (38.0, 1.000),
]


def eval_track(keys, t):
    """PCHIP evaluates either a scalar or a tuple of scalars from [(frame, val), ...]."""
    first = keys[0][1]
    if isinstance(first, (tuple, list)):
        return tuple(pchip_eval([(k[0], k[1][i]) for k in keys], t) for i in range(len(first)))
    return pchip_eval(keys, t)


def to_bl(left_m, fwd_m, up_m):
    """Maps biomechanical (Left=+X, Forward=+F, Up=+Z) -> Niko Blender world (+X=Left, -Y=Fwd, +Z=Up)."""
    return Vector((left_m, -fwd_m, up_m))


def bl_rot_yaw_pitch_roll(yaw_left_deg=0.0, pitch_fwd_deg=0.0, roll_right_deg=0.0):
    """
    World rotation delta in Niko Blender space (+X=Left, -Y=Fwd, +Z=Up):
      - yaw_left_deg   > 0 : rotates character facing CCW toward Left (+X) around +Z
      - pitch_fwd_deg  > 0 : pitches character forward toward -Y (around +X)
      - roll_right_deg > 0 : banks top of torso toward Right (-X) (around -Y)
    """
    qy = Quaternion(Vector((0.0, 0.0, 1.0)), math.radians(yaw_left_deg))
    qr = Quaternion(Vector((0.0, -1.0, 0.0)), math.radians(roll_right_deg))
    qp = Quaternion(Vector((1.0, 0.0, 0.0)), math.radians(pitch_fwd_deg))
    return (qy @ qr @ qp).normalized()


def set_bone_world_rot(arm, pb, target_world_q, deps):
    """Writes a pose bone's local rotation_quaternion to achieve exact `target_world_q`."""
    if pb.parent is not None:
        par_w = (arm.matrix_world @ pb.parent.matrix).to_3x3().to_quaternion().normalized()
        rest_rel = (
            pb.parent.bone.matrix_local.to_3x3().to_quaternion().inverted()
            @ pb.bone.matrix_local.to_3x3().to_quaternion()
        ).normalized()
        cur_local = (par_w.inverted() @ target_world_q).normalized()
        pb.rotation_quaternion = (rest_rel.inverted() @ cur_local).normalized()
    else:
        rest_root = (
            arm.matrix_world.to_3x3().to_quaternion()
            @ pb.bone.matrix_local.to_3x3().to_quaternion()
        ).normalized()
        pb.rotation_quaternion = (rest_root.inverted() @ target_world_q).normalized()
    deps.update()


def orient_bone_x_y(x_dir, y_dir):
    """Singularity-free orthonormal frame with exact local +X = x_dir (hinge axis) and +Y = y_dir (bone axis)."""
    y = y_dir.normalized()
    x = x_dir - y * x_dir.dot(y)
    if x.length < 1e-5:
        fallback = Vector((-1.0, 0.0, 0.0)) if abs(y.x) < 0.9 else Vector((0.0, -1.0, 0.0))
        x = fallback - y * fallback.dot(y)
    x.normalize()
    z = x.cross(y).normalized()
    m = Matrix((
        (x.x, y.x, z.x),
        (x.y, y.y, z.y),
        (x.z, y.z, z.z),
    ))
    return m.to_quaternion().normalized()


def orient_bone_y_z(y_dir, z_hint):
    """Builds an orthonormal rotation quaternion with local +Y = y_dir and local +Z aligned toward z_hint."""
    y = y_dir.normalized()
    z = z_hint - y * z_hint.dot(y)
    if z.length < 1e-5:
        fallback = Vector((0.0, 0.0, -1.0)) if abs(y.z) < 0.9 else Vector((0.0, -1.0, 0.0))
        z = fallback - y * fallback.dot(y)
    z.normalize()
    x = y.cross(z).normalized()
    z = x.cross(y).normalized()
    m = Matrix((
        (x.x, y.x, z.x),
        (x.y, y.y, z.y),
        (x.z, y.z, z.z),
    ))
    return m.to_quaternion().normalized()


def swing_twist_deg(q_rel, axis):
    """Decomposes relative rotation `q_rel` into swing angle (deg) and signed twist angle (deg) around `axis`."""
    q = q_rel.normalized()
    if q.w < 0.0:
        q = -q
    a = axis.normalized()
    v = Vector((q.x, q.y, q.z))
    proj = a * v.dot(a)
    qt = Quaternion((q.w, proj.x, proj.y, proj.z))
    if qt.magnitude < 1e-6:
        qt = Quaternion((1.0, 0.0, 0.0, 0.0))
    else:
        qt.normalize()
    qs = (q @ qt.inverted()).normalized()
    twist = math.degrees(2.0 * math.atan2(Vector((qt.x, qt.y, qt.z)).length, abs(qt.w)))
    if Vector((qt.x, qt.y, qt.z)).dot(a) < 0.0:
        twist = -twist
    swing = math.degrees(2.0 * math.atan2(Vector((qs.x, qs.y, qs.z)).length, abs(qs.w)))
    return swing, twist


def solve_two_bone_ik_world(p_root, l1, l2, p_target, pole_dir, min_bend_deg=8.0, max_bend_deg=140.0):
    """Exact analytical 2-bone IK returning (p_mid, p_end) in world space with guaranteed bend bounds."""
    to_t = p_target - p_root
    dist = to_t.length
    if dist < 1e-5:
        dir_t = Vector((0.0, 0.0, -1.0))
        dist = 0.05
    else:
        dir_t = to_t / dist

    cos_min_int = math.cos(math.radians(180.0 - max_bend_deg))
    cos_max_int = math.cos(math.radians(180.0 - min_bend_deg))
    d_min = math.sqrt(max(1e-4, l1 * l1 + l2 * l2 - 2.0 * l1 * l2 * cos_min_int))
    d_max = math.sqrt(max(1e-4, l1 * l1 + l2 * l2 - 2.0 * l1 * l2 * cos_max_int))
    d = clamp(dist, d_min, d_max)
    p_end = p_root + dir_t * d

    pole = pole_dir - dir_t * pole_dir.dot(dir_t)
    if pole.length < 1e-5:
        fallback = Vector((0.0, -1.0, 0.0)) if abs(dir_t.y) < 0.9 else Vector((1.0, 0.0, 0.0))
        pole = fallback - dir_t * fallback.dot(dir_t)
    pole.normalize()

    a = (l1 * l1 - l2 * l2 + d * d) / (2.0 * d)
    h = math.sqrt(max(0.0, l1 * l1 - a * a))
    p_mid = p_root + dir_t * a + pole * h
    return p_mid, p_end


def build_anime_dash_hand(rest_local, order, parents, side, style="trail"):
    """
    Expressive anime dash hand poses preserving clean finger anatomy:
      - 'trail': streamlined fanned speed-hand (expressive splayed/arched counterweight)
      - 'lead' : taut forward-cutting knife-hand (grouped aerodynamic blade-palm guard)
    """
    s = 1.0 if side == "Right" else -1.0
    wd = {}
    if style == "lead":
        # Grouped aerodynamic slicing knife-hand (subtle natural arch, thumb tucked along edge)
        specs = [
            ("Index",   5.0,  7.0,  5.0,  5.0),
            ("Middle",  7.0,  9.0,  6.0,  1.0),
            ("Ring",   12.0, 15.0, 10.0, -3.0),
            ("Pinky",  18.0, 22.0, 14.0, -7.0),
        ]
        thumb = (-6.0, -14.0, 10.0, -8.0, 6.0, -6.0, 4.0)
    else:
        # Expressive fanned anime speed-hand (wide clean silhouette against 45.71 deg ortho camera)
        specs = [
            ("Index",   8.0, 10.0,  6.0,  19.0),
            ("Middle", 11.0, 13.0,  8.0,   4.0),
            ("Ring",   17.0, 19.0, 12.0,  -8.0),
            ("Pinky",  24.0, 26.0, 16.0, -21.0),
        ]
        thumb = (-7.0, -23.0, 9.0, -5.0, 5.0, -4.0, 4.0)

    for fname, r1, r2, r3, splay_yaw in specs:
        wd[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * splay_yaw, roll_deg=s * r1)
        wd[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * r2)
        wd[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * r3)

    t1p, t1y, t1r, t2y, t2r, t3y, t3r = thumb
    wd[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=t1p, yaw_deg=s * t1y, roll_deg=s * t1r)
    wd[f"{side}HandThumb2"] = make_euler_gltf(yaw_deg=s * t2y, roll_deg=s * t2r)
    wd[f"{side}HandThumb3"] = make_euler_gltf(yaw_deg=s * t3y, roll_deg=s * t3r)

    posed = apply_world_overlays(rest_local, order, parents, wd)
    return {k: posed[k] for k in wd if k in posed}


class NikoIkPoser:
    """Solves anatomically constrained FK spine/head + singularity-free 2-bone IK legs/arms on Niko_Body.fbx."""

    def __init__(self, arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, scale_factor, deps):
        self.arm = arm
        self.bmap = bmap
        self.rest_w_bl = rest_w_bl
        self.rest_local = rest_local
        self.rest_world = rest_world
        self.order = order
        self.parents = parents
        self.scale_factor = scale_factor
        self.deps = deps

        def hpos(cn):
            return arm.matrix_world @ arm.pose.bones[bmap[cn]].head

        def tpos(cn):
            return arm.matrix_world @ arm.pose.bones[bmap[cn]].tail

        self.l_femur = (hpos("LeftLeg") - hpos("LeftUpLeg")).length
        self.l_tibia = (hpos("LeftFoot") - hpos("LeftLeg")).length
        self.l_upper_arm = (hpos("LeftForeArm") - hpos("LeftArm")).length
        self.l_forearm = (hpos("LeftHand") - hpos("LeftForeArm")).length
        self.sole_offset = hpos("LeftFoot").z - min(hpos("LeftToeBase").z, tpos("LeftToeBase").z)
        self.rest_hips_z = hpos("Hips").z

        # Exact rest-pose ForeArm -> Hand relative rotation so neutral wrists have 0.0 deg kink/twist
        self.rest_fa_to_hand = {
            side: (rest_w_bl[f"{side}ForeArm"].inverted() @ rest_w_bl[f"{side}Hand"]).normalized()
            for side in ("Left", "Right")
        }

        # Expressive anime open hands (trailing fanned speed-hand + lead cutting knife-hand) & settle/fist blends
        self.trail_l = build_anime_dash_hand(rest_local, order, parents, "Left", style="trail")
        self.trail_r = build_anime_dash_hand(rest_local, order, parents, "Right", style="trail")
        self.lead_l = build_anime_dash_hand(rest_local, order, parents, "Left", style="lead")
        self.lead_r = build_anime_dash_hand(rest_local, order, parents, "Right", style="lead")
        self.open_l = build_hand_finger_quats(rest_local, rest_world, order, parents, "Left", fist_w=0.18, spread_w=0.0)
        self.open_r = build_hand_finger_quats(rest_local, rest_world, order, parents, "Right", fist_w=0.18, spread_w=0.0)
        self.fist_l = build_hand_finger_quats(rest_local, rest_world, order, parents, "Left", fist_w=0.96, spread_w=0.0)
        self.fist_r = build_hand_finger_quats(rest_local, rest_world, order, parents, "Right", fist_w=0.96, spread_w=0.0)

    def reset_to_rest(self):
        for pb in self.arm.pose.bones:
            pb.rotation_mode = "QUATERNION"
            pb.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))
            pb.location = Vector((0.0, 0.0, 0.0))
        self.deps.update()

    def solve_frame(self, spec):
        self.reset_to_rest()
        arm, bmap, deps = self.arm, self.bmap, self.deps

        # 1. Position & orient Hips
        pelv_bl = to_bl(*spec["pelv_pos"])
        hips_pb = arm.pose.bones[bmap["Hips"]]
        q_hips_d = bl_rot_yaw_pitch_roll(spec["hip_yaw"], spec["hip_pitch"], spec["hip_roll"])
        set_bone_world_rot(arm, hips_pb, (q_hips_d @ self.rest_w_bl["Hips"]).normalized(), deps)

        cur_hips_ws = arm.matrix_world @ hips_pb.head
        d_hips = pelv_bl - cur_hips_ws
        hips_mat_inv = (arm.matrix_world @ hips_pb.bone.matrix_local).to_3x3().inverted()
        hips_pb.location = hips_mat_inv @ d_hips
        deps.update()

        # 2. Spine chain drives steep, sleek downward aerodynamic dash lean
        q_chest_d = bl_rot_yaw_pitch_roll(spec["sh_yaw"], spec["spine_fwd"], spec["spine_roll"])
        for bn, frac in (("Spine", 0.34), ("Spine1", 0.68), ("Spine2", 1.00)):
            q_seg = q_hips_d.slerp(q_chest_d, frac).normalized()
            set_bone_world_rot(arm, arm.pose.bones[bmap[bn]], (q_seg @ self.rest_w_bl[bn]).normalized(), deps)

        # 3. Neck & Head fierce counter-lift spotting forward/target cleanly inside cervical ROM
        q_head_d = bl_rot_yaw_pitch_roll(
            spec.get("head_yaw_world", 0.0),
            spec.get("head_pitch_world", 12.0),
            spec.get("head_roll_world", 0.0),
        )
        q_neck_d = q_chest_d.slerp(q_head_d, 0.50).normalized()
        set_bone_world_rot(arm, arm.pose.bones[bmap["Neck"]], (q_neck_d @ self.rest_w_bl["Neck"]).normalized(), deps)
        set_bone_world_rot(arm, arm.pose.bones[bmap["Head"]], (q_head_d @ self.rest_w_bl["Head"]).normalized(), deps)

        # 4. Singularity-free 2-bone analytical Leg IK (knee hinge axis = shin x thigh)
        hips_fwd_world = (q_hips_d @ Vector((0.0, -1.0, 0.0))).normalized()

        for side, fkey, pkey, ykey, okey, sgn in (
            ("Left", "lf_pos", "lf_pitch", "lf_yaw", "lf_knee_out", +1.0),
            ("Right", "rf_pos", "rf_pitch", "rf_yaw", "rf_knee_out", -1.0),
        ):
            up_pb = arm.pose.bones[bmap[f"{side}UpLeg"]]
            lo_pb = arm.pose.bones[bmap[f"{side}Leg"]]
            ft_pb = arm.pose.bones[bmap[f"{side}Foot"]]
            toe_pb = arm.pose.bones[bmap[f"{side}ToeBase"]]

            p_hip = (arm.matrix_world @ up_pb.head).copy()
            fx_l, fx_f, sole_z = spec[fkey]
            foot_pitch = spec.get(pkey, 0.0)
            foot_yaw = spec.get(ykey, spec["hip_yaw"])
            knee_out_w = spec.get(okey, 0.30)

            ankle_z = sole_z + self.sole_offset * (1.0 - 0.22 * abs(math.sin(math.radians(foot_pitch))))
            p_ankle_target = to_bl(fx_l, fx_f, ankle_z)

            q_foot_dir = bl_rot_yaw_pitch_roll(yaw_left_deg=foot_yaw)
            foot_fwd = (q_foot_dir @ Vector((0.0, -1.0, 0.0))).normalized()
            foot_out = (q_foot_dir @ Vector((sgn, 0.0, 0.0))).normalized()
            pole_dir = (foot_fwd * 0.78 + hips_fwd_world * 0.34 + foot_out * knee_out_w + Vector((0.0, 0.0, 0.10))).normalized()

            p_knee, p_ankle_solved = solve_two_bone_ik_world(
                p_hip, self.l_femur, self.l_tibia, p_ankle_target, pole_dir,
                min_bend_deg=18.0, max_bend_deg=134.0
            )

            thigh_dir = (p_knee - p_hip).normalized()
            shin_dir = (p_ankle_solved - p_knee).normalized()
            knee_hinge_x = shin_dir.cross(thigh_dir)
            if knee_hinge_x.length < 1e-4:
                knee_hinge_x = (p_ankle_solved - p_hip).normalized().cross(pole_dir)
            knee_hinge_x.normalize()

            set_bone_world_rot(arm, up_pb, orient_bone_x_y(knee_hinge_x, thigh_dir), deps)
            set_bone_world_rot(arm, lo_pb, orient_bone_x_y(knee_hinge_x, shin_dir), deps)

            q_ft_d = bl_rot_yaw_pitch_roll(yaw_left_deg=foot_yaw, pitch_fwd_deg=-foot_pitch, roll_right_deg=0.0)
            set_bone_world_rot(arm, ft_pb, (q_ft_d @ self.rest_w_bl[f"{side}Foot"]).normalized(), deps)
            toe_pitch = 0.0 if sole_z <= 0.025 else -foot_pitch * 0.6
            q_toe_d = bl_rot_yaw_pitch_roll(yaw_left_deg=foot_yaw, pitch_fwd_deg=toe_pitch, roll_right_deg=0.0)
            set_bone_world_rot(arm, toe_pb, (q_toe_d @ self.rest_w_bl[f"{side}ToeBase"]).normalized(), deps)

        # 5. CHEST-LOCAL Aerodynamic Swept-Back Arm IK (matches reference silhouette strictly inside shoulder ROM!)
        m_spine2 = (arm.matrix_world @ arm.pose.bones[bmap["Spine2"]].matrix).to_3x3()
        chest_origin = (arm.matrix_world @ arm.pose.bones[bmap["Spine2"]].head).copy()
        ch_left = (m_spine2 @ Vector((1.0, 0.0, 0.0))).normalized()
        ch_up = (m_spine2 @ Vector((0.0, 1.0, 0.0))).normalized()
        ch_fwd = (m_spine2 @ Vector((0.0, 0.0, 1.0))).normalized()

        for side, hkey, pkey, polekey, sgn in (
            ("Left", "lh_chest", "l_pron_deg", "lpole_chest", +1.0),
            ("Right", "rh_chest", "r_pron_deg", "rpole_chest", -1.0),
        ):
            sh_pb = arm.pose.bones[bmap[f"{side}Shoulder"]]
            ua_pb = arm.pose.bones[bmap[f"{side}Arm"]]
            fa_pb = arm.pose.bones[bmap[f"{side}ForeArm"]]
            ha_pb = arm.pose.bones[bmap[f"{side}Hand"]]

            hl, hf, hu = spec[hkey]
            p_hand_target = chest_origin + ch_left * hl + ch_fwd * hf + ch_up * hu
            if p_hand_target.z < 0.28:
                p_hand_target.z = 0.28

            # Natural scapular protraction/retraction & subtle lift matching forward-cutting vs swept-back arm role
            sh_retract = clamp(-hf * 24.0, -9.0, 10.0)
            sh_elev = clamp((hu + 0.22) * 16.0, -6.0, 7.0)
            q_sh_d = bl_rot_yaw_pitch_roll(
                yaw_left_deg=sgn * sh_retract,
                pitch_fwd_deg=0.0,
                roll_right_deg=sgn * sh_elev,
            )
            set_bone_world_rot(arm, sh_pb, (q_sh_d @ q_chest_d @ self.rest_w_bl[f"{side}Shoulder"]).normalized(), deps)

            p_sh = (arm.matrix_world @ ua_pb.head).copy()
            # Chest-local elbow pole (fwd, up, out): defaults to anatomical rearward-downward-outward plane
            pf, pu, po = spec.get(polekey, (-0.42, -0.86, 0.28))
            pole_arm = (ch_fwd * pf + ch_up * pu + ch_left * (sgn * po)).normalized()
            p_el, p_ha = solve_two_bone_ik_world(
                p_sh, self.l_upper_arm, self.l_forearm, p_hand_target, pole_arm,
                min_bend_deg=22.0, max_bend_deg=118.0
            )

            # Continuous ribcage push-out safety (guarantees elbow clears Hips->Neck by >= 19 cm!)
            a_seg = arm.matrix_world @ arm.pose.bones[bmap["Hips"]].head
            b_seg = arm.matrix_world @ arm.pose.bones[bmap["Neck"]].head
            ab = b_seg - a_seg
            t_s = clamp((p_el - a_seg).dot(ab) / max(1e-6, ab.length_squared), 0.0, 1.0)
            closest = a_seg + ab * t_s
            el_sep = p_el - closest
            if el_sep.length < 0.195:
                push = ch_left * sgn - ch_fwd * 0.45
                push.normalize()
                p_el_safe = closest + push * 0.195
                pole_safe = (p_el_safe - p_sh).normalized()
                p_el, p_ha = solve_two_bone_ik_world(
                    p_sh, self.l_upper_arm, self.l_forearm, p_hand_target, pole_safe,
                    min_bend_deg=20.0, max_bend_deg=118.0
                )

            ua_dir = (p_el - p_sh).normalized()
            fa_dir = (p_ha - p_el).normalized()
            # Exact anatomical elbow hinge axis (+Z_bone on Niko_Body.fbx):
            # Left: +Z = ua x fa ; Right: +Z = fa x ua
            elbow_z = ua_dir.cross(fa_dir) if sgn > 0 else fa_dir.cross(ua_dir)
            if elbow_z.length < 1e-4:
                elbow_z = -ch_up
            elbow_z.normalize()

            q_ua = orient_bone_y_z(ua_dir, elbow_z)
            set_bone_world_rot(arm, ua_pb, q_ua, deps)

            # Verified right-hand-rule forearm pronation (+sgn * pron_deg turns palm inward -> downward!)
            q_fa_base = orient_bone_y_z(fa_dir, elbow_z)
            pron_deg = spec.get(pkey, 18.0)
            q_pron = Quaternion(fa_dir, math.radians(sgn * pron_deg))
            q_fa = (q_pron @ q_fa_base).normalized()
            set_bone_world_rot(arm, fa_pb, q_fa, deps)

            # Neutral wrist preserving ForeArm->Hand rest frame (0.0 deg kink, 0.0 deg twist!)
            q_ha = (q_fa @ self.rest_fa_to_hand[side]).normalized()
            set_bone_world_rot(arm, ha_pb, q_ha, deps)

        # 6. Extract exact glTF local quaternions from posed Blender armature
        deps.update()
        w_gltf = {}
        for cn in self.order:
            if cn in bmap:
                pb = arm.pose.bones[bmap[cn]]
                cur_w_bl = (arm.matrix_world @ pb.matrix).to_3x3().to_quaternion().normalized()
                d_bl = (cur_w_bl @ self.rest_w_bl[cn].inverted()).normalized()
                w_gltf[cn] = (bl_q_to_gltf(d_bl) @ self.rest_world[cn]).normalized()
            else:
                w_gltf[cn] = self.rest_world[cn].copy()

        q_loc = {}
        for cn in self.order:
            p = self.parents[cn]
            q_loc[cn] = (w_gltf[p].inverted() @ w_gltf[cn]).normalized() if (p and p in w_gltf) else w_gltf[cn].copy()

        lf_w = clamp(spec.get("l_fist", 0.08), 0.0, 1.0)
        rf_w = clamp(spec.get("r_fist", 0.08), 0.0, 1.0)
        l_mode = spec.get("l_hand_mode", "fist")
        r_mode = spec.get("r_hand_mode", "fist")
        l_open_ref = self.lead_l if l_mode == "lead" else (self.trail_l if l_mode == "trail" else self.open_l)
        r_open_ref = self.lead_r if r_mode == "lead" else (self.trail_r if r_mode == "trail" else self.open_r)
        for k, fq in self.fist_l.items():
            q_loc[k] = slerp_q(l_open_ref.get(k, fq), fq, lf_w)
        for k, fq in self.fist_r.items():
            q_loc[k] = slerp_q(r_open_ref.get(k, fq), fq, rf_w)

        lf_z, rf_z, hz = measure_soles(arm, bmap)
        low_z = min(lf_z, rf_z)
        desired_low = min(spec["lf_pos"][2], spec["rf_pos"][2])
        if desired_low <= 0.015 or low_z < 0.0060:
            hz_adj = hz + (0.0060 - low_z)
        else:
            hz_adj = hz

        cur_h = arm.matrix_world @ hips_pb.head
        hp_gltf = Vector((-cur_h.y / self.scale_factor, hz_adj / self.scale_factor, -cur_h.x / self.scale_factor))
        return q_loc, hp_gltf


def joint_angle_deg(p0, p1, p2):
    v1 = (p1 - p0).normalized()
    v2 = (p2 - p1).normalized()
    return math.degrees(math.acos(clamp(v1.dot(v2), -1.0, 1.0)))


def audit_and_export(name, out_path, tracks, root_curve, dist_fwd_m, dist_left_m,
                     poser, order, parents, rest_world, scale_factor, lock_idle_q, lock_idle_hp,
                     arm, bmap, rest_w_bl, deps, hand_modes=None,
                     min_peak_split_m=1.20, require_dual_brake=True):
    frames_q, frames_hp, frames_root = [], [], []
    dist_fwd_gltf = dist_fwd_m / scale_factor
    dist_lat_gltf = -dist_left_m / scale_factor

    spine_bones = {"Spine", "Spine1", "Spine2", "Neck", "Head"}
    arm_bones = {
        "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand",
        "RightShoulder", "RightArm", "RightForeArm", "RightHand",
    }
    finger_bones = {bn for bn in order if any(x in bn for x in ("Thumb", "Index", "Middle", "Ring", "Pinky"))}

    for f in range(N_FRAMES):
        tf = float(f)
        if f == N_FRAMES - 1:
            q_f = {bn: lock_idle_q[bn].copy() for bn in order}
            hp_f = lock_idle_hp.copy()
        else:
            spec = {k: eval_track(v, tf) for k, v in tracks.items()}
            if hand_modes:
                spec.update(hand_modes)
            q_ik, hp_ik = poser.solve_frame(spec)

            # Silky C2 quintic staggered recovery into exact un-mirrored LockIdle (pelvis/legs -> spine -> arms/hands)!
            w_hips = 1.0 - quintic_smoothstep(24.0, float(N_FRAMES - 1), tf)
            w_sp   = 1.0 - quintic_smoothstep(25.0, float(N_FRAMES - 1), tf)
            w_arm  = 1.0 - quintic_smoothstep(25.8, float(N_FRAMES - 1), tf)
            q_f = {}
            for bn in order:
                if bn in spine_bones:
                    wb = w_sp
                elif bn in arm_bones or bn in finger_bones:
                    wb = w_arm
                else:
                    wb = w_hips
                q_f[bn] = slerp_q(lock_idle_q[bn], q_ik[bn], wb)
            hp_f = lock_idle_hp.lerp(hp_ik, w_hips)

            nom_z = hp_f.y * scale_factor
            apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_f, order, parents, nom_z, deps)
            lf_z, rf_z, _ = measure_soles(arm, bmap)
            low_z = min(lf_z, rf_z)
            desired_low = min(spec["lf_pos"][2], spec["rf_pos"][2])
            if desired_low <= 0.015 or w_hips < 0.999 or low_z < 0.0060:
                pin_z = nom_z + (0.0060 - low_z)
            else:
                pin_z = nom_z
            hp_f = Vector((hp_f.x, pin_z / scale_factor, hp_f.z))

        prog = pchip_eval(root_curve, tf)
        frames_q.append(q_f)
        frames_hp.append(hp_f)
        frames_root.append((dist_fwd_gltf * prog, dist_lat_gltf * prog))

    # Enforce strict quaternion hemisphere continuity across every single bone before auditing & writing
    for bn in order:
        for f in range(1, N_FRAMES):
            if frames_q[f - 1][bn].dot(frames_q[f][bn]) < 0.0:
                frames_q[f][bn] = -frames_q[f][bn]

    # ==========================================================================
    # MANDATORY PER-FRAME EVALUATED DEPSGRAPH ANATOMICAL & HAND POSE AUDIT GATE
    # ==========================================================================
    errors = []
    min_sole, max_sole = 999.0, -999.0
    peak_foot_split = 0.0
    max_brake_sole_diff = 0.0
    min_hip, max_hip = 999.0, -999.0
    min_knee_z = 999.0
    min_hand_z, min_tip_z = 999.0, 999.0
    min_hand_knee = 999.0
    min_rib = 999.0
    max_hand_ch_dodge = 0.0
    max_palm_up_dodge = -999.0
    max_clav = 0.0
    max_sh_swing, max_sh_twist, max_sh_ext_back = 0.0, 0.0, 0.0
    min_elb, max_elb = 999.0, 0.0
    max_fa_twist, max_wr_bend_act, max_wr_twist_act = 0.0, 0.0, 0.0
    max_neck = 0.0
    min_kn, max_kn = 999.0, 0.0
    max_step_deg, max_step_info = 0.0, ""
    step_check_bones = (
        "Hips", "Spine", "Spine2", "Head",
        "LeftUpLeg", "LeftLeg", "RightUpLeg", "RightLeg",
        "LeftArm", "LeftForeArm", "RightArm", "RightForeArm",
    )

    for f, (q_f, hp_f) in enumerate(zip(frames_q, frames_hp)):
        if f > 0:
            prev_q = frames_q[f - 1]
            for bn in order:
                if prev_q[bn].dot(q_f[bn]) < 0.0:
                    errors.append(f"{name} f{f:02d} {bn}: quaternion hemisphere sign flip!")
            for bn in step_check_bones:
                ang = math.degrees(2.0 * math.acos(clamp(abs(prev_q[bn].dot(q_f[bn])), 0.0, 1.0)))
                if ang > max_step_deg:
                    max_step_deg = ang
                    max_step_info = f"f{f:02d}:{bn}"
                if ang > 40.0:
                    errors.append(f"{name} f{f:02d} {bn}: single-frame rotation snap {ang:.1f}deg (>40deg)")

        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_f, order, parents, hp_f.y * scale_factor, deps)
        M = arm.matrix_world
        lf_z, rf_z, hz = measure_soles(arm, bmap)
        low = min(lf_z, rf_z)
        min_sole = min(min_sole, low)
        max_sole = max(max_sole, low)
        min_hip = min(min_hip, hz)
        max_hip = max(max_hip, hz)

        if low < -0.003:
            errors.append(f"{name} f{f:02d}: sole clipped floor low={low:.4f}m")
        if (f == 0 or f >= 16) and abs(low - 0.006) > 0.015:
            errors.append(f"{name} f{f:02d}: braking/recovery sole floated low={low:.4f}m")
        if 17 <= f <= 22:
            max_brake_sole_diff = max(max_brake_sole_diff, abs(lf_z - rf_z))
            if require_dual_brake and (abs(lf_z - 0.006) > 0.022 or abs(rf_z - 0.006) > 0.022):
                errors.append(f"{name} f{f:02d}: dual-foot brake plant floated L={lf_z:.4f}m R={rf_z:.4f}m")

        def bpos(bn): return M @ arm.pose.bones[bmap[bn]].head
        def btail(bn): return M @ arm.pose.bones[bmap[bn]].tail
        def bmat(bn): return (M @ arm.pose.bones[bmap[bn]].matrix).to_3x3()
        def bdelta(bn): return arm.pose.bones[bmap[bn]].rotation_quaternion.normalized()

        foot_split = (bpos("LeftFoot") - bpos("RightFoot")).xy.length
        peak_foot_split = max(peak_foot_split, foot_split)

        m_ch = bmat("Spine2")
        ch_fwd = (m_ch @ Vector((0.0, 0.0, 1.0))).normalized()
        chest = bpos("Spine2")
        a_seg, b_seg = bpos("Hips"), bpos("Neck")
        ab = b_seg - a_seg
        p_lkn, p_rkn = bpos("LeftLeg"), bpos("RightLeg")

        # Neck + Head combined deflection relative to Spine2 (comfortable human extension <= 58 deg)
        q_ch_w = m_ch.to_quaternion().normalized()
        q_hd_w = bmat("Head").to_quaternion().normalized()
        q_nh_rel = (rest_w_bl["Spine2"].inverted() @ rest_w_bl["Head"]).inverted() @ (q_ch_w.inverted() @ q_hd_w)
        nh_ang = math.degrees(2.0 * math.acos(clamp(abs(q_nh_rel.w), 0.0, 1.0)))
        max_neck = max(max_neck, nh_ang)
        if nh_ang > 58.0:
            errors.append(f"{name} f{f:02d}: neck+head over-deflected {nh_ang:.1f}deg (>58deg)")

        # Print exact peak-burst & brake telemetry to verify wide-stretch dash metrics directly
        if f in (9, 19):
            ch_up_w = (m_ch @ Vector((0.0, 1.0, 0.0))).normalized()
            spine_lean_deg = math.degrees(math.acos(clamp(ch_up_w.z, -1.0, 1.0)))
            lk_f = joint_angle_deg(bpos("LeftUpLeg"), bpos("LeftLeg"), bpos("LeftFoot"))
            rk_f = joint_angle_deg(bpos("RightUpLeg"), bpos("RightLeg"), bpos("RightFoot"))
            le_f = joint_angle_deg(bpos("LeftArm"), bpos("LeftForeArm"), bpos("LeftHand"))
            re_f = joint_angle_deg(bpos("RightArm"), bpos("RightForeArm"), bpos("RightHand"))
            print(
                f"  [BEAT f{f:02d} {name}] hipZ={hz:.3f}m split={foot_split:.2f}m lean={spine_lean_deg:.1f}deg "
                f"soles=(L:{lf_z:.4f}, R:{rf_z:.4f}) | kn=({lk_f:.0f},{rk_f:.0f}) elb=({le_f:.0f},{re_f:.0f}) "
                f"haZ=({bpos('LeftHand').z:.2f},{bpos('RightHand').z:.2f})"
            )

        is_active_dodge = (0 <= f <= 25)

        for side, sgn in (("Left", +1.0), ("Right", -1.0)):
            # 1. Clavicle rotation
            clav = math.degrees(2.0 * math.acos(clamp(abs(bdelta(f"{side}Shoulder").w), 0.0, 1.0)))
            max_clav = max(max_clav, clav)
            if clav > 24.0:
                errors.append(f"{name} f{f:02d} {side}Shoulder over-rotated {clav:.1f}deg (>24deg)")

            # 2. Upper arm swing, axial twist, and backward hyperextension behind chest plane
            ua_sw, ua_tw = swing_twist_deg(bdelta(f"{side}Arm"), Vector((0.0, 1.0, 0.0)))
            max_sh_swing = max(max_sh_swing, ua_sw)
            max_sh_twist = max(max_sh_twist, abs(ua_tw))
            if ua_sw > 98.0:
                errors.append(f"{name} f{f:02d} {side}Arm swing {ua_sw:.1f}deg (>98deg)")
            if abs(ua_tw) > 65.0:
                errors.append(f"{name} f{f:02d} {side}Arm axial twist {ua_tw:.1f}deg (>65deg)")

            p_sh, p_el, p_ha = bpos(f"{side}Arm"), bpos(f"{side}ForeArm"), bpos(f"{side}Hand")
            ua_dir = (p_el - p_sh).normalized()
            fa_dir = (p_ha - p_el).normalized()
            ext_back = math.degrees(math.asin(clamp(-ua_dir.dot(ch_fwd), -1.0, 1.0)))
            max_sh_ext_back = max(max_sh_ext_back, ext_back)
            if ext_back > 42.0:
                errors.append(f"{name} f{f:02d} {side}Arm hyperextended behind torso {ext_back:.1f}deg (>42deg)")

            # 3. Elbow bend [18..145] + anatomical bend-direction sign check (no backward elbow!)
            eb = joint_angle_deg(p_sh, p_el, p_ha)
            min_elb = min(min_elb, eb)
            max_elb = max(max_elb, eb)
            if eb < 18.0 or eb > 145.0:
                errors.append(f"{name} f{f:02d} {side}Elbow out of natural range {eb:.1f}deg")
            cross_arm = ua_dir.cross(fa_dir)
            if cross_arm.length > 0.15:
                ua_z = (bmat(f"{side}Arm") @ Vector((0.0, 0.0, 1.0))).normalized()
                hinge_dot = cross_arm.normalized().dot(ua_z) * sgn
                if hinge_dot < 0.55:
                    errors.append(f"{name} f{f:02d} {side}Elbow inverted hinge sign ({hinge_dot:+.2f})")

            # 4. Forearm twist, Wrist bend/twist, & Palm anti-supination check
            _, fa_tw = swing_twist_deg(bdelta(f"{side}ForeArm"), Vector((0.0, 1.0, 0.0)))
            max_fa_twist = max(max_fa_twist, abs(fa_tw))
            if abs(fa_tw) > 78.0:
                errors.append(f"{name} f{f:02d} {side}ForeArm twist {fa_tw:.1f}deg (>78deg)")

            wr_sw, wr_tw = swing_twist_deg(bdelta(f"{side}Hand"), Vector((0.0, 1.0, 0.0)))
            if is_active_dodge:
                max_wr_bend_act = max(max_wr_bend_act, wr_sw)
                max_wr_twist_act = max(max_wr_twist_act, abs(wr_tw))
                if wr_sw > 14.0:
                    errors.append(f"{name} f{f:02d} {side}Hand wrist kink {wr_sw:.1f}deg (>14deg)")
                if abs(wr_tw) > 3.0:
                    errors.append(f"{name} f{f:02d} {side}Hand wrist twist {wr_tw:.1f}deg (>3deg)")
                palm_world = (bmat(f"{side}Hand") @ Vector((0.0, 0.0, 1.0))).normalized()
                max_palm_up_dodge = max(max_palm_up_dodge, palm_world.z)
                if palm_world.z > 0.25:
                    errors.append(f"{name} f{f:02d} {side}Hand palm supinated upward (palmZ={palm_world.z:+.2f})")
            else:
                if wr_sw > 28.0:
                    errors.append(f"{name} f{f:02d} {side}Hand wrist bend {wr_sw:.1f}deg (>28deg)")
                if abs(wr_tw) > 10.5:
                    errors.append(f"{name} f{f:02d} {side}Hand wrist twist {wr_tw:.1f}deg (>10.5deg)")

            # 5. Hand & fingertip floor clearance, reach, hand-to-knee, and ribcage clearance
            min_hand_z = min(min_hand_z, p_ha.z)
            if p_ha.z < 0.24:
                errors.append(f"{name} f{f:02d} {side}Hand too close to floor z={p_ha.z:.3f}m (<0.24m)")
            for fname in ("Index3", "Middle3", "Ring3", "Pinky3"):
                tbn = f"{side}Hand{fname}"
                if tbn in bmap:
                    tz = btail(tbn).z
                    min_tip_z = min(min_tip_z, tz)
                    if tz < 0.14:
                        errors.append(f"{name} f{f:02d} {tbn} clipped floor z={tz:.3f}m (<0.14m)")

            hc = (p_ha - chest).length
            if is_active_dodge:
                max_hand_ch_dodge = max(max_hand_ch_dodge, hc)
                if hc > 0.74:
                    errors.append(f"{name} f{f:02d} {side}Hand over-extended from chest {hc:.3f}m (>0.74m)")
                dk = min((p_ha - p_lkn).length, (p_ha - p_rkn).length)
                min_hand_knee = min(min_hand_knee, dk)
                if dk < 0.20:
                    errors.append(f"{name} f{f:02d} {side}Hand clipped knee d={dk:.3f}m (<0.20m)")
            for pt in (p_el, p_ha, 0.5 * (p_el + p_ha)):
                t_s = clamp((pt - a_seg).dot(ab) / max(1e-6, ab.length_squared), 0.0, 1.0)
                d_rib = (pt - (a_seg + ab * t_s)).length
                min_rib = min(min_rib, d_rib)
                if d_rib < 0.165:
                    errors.append(f"{name} f{f:02d} {side}Arm clipped ribcage d={d_rib:.3f}m (<0.165m)")

            # 6. Knee bend [16..136] + anatomical bend sign + floor clearance
            p_hip, p_kn, p_an = bpos(f"{side}UpLeg"), bpos(f"{side}Leg"), bpos(f"{side}Foot")
            min_knee_z = min(min_knee_z, p_kn.z)
            if p_kn.z < 0.20:
                errors.append(f"{name} f{f:02d} {side}Knee dropped near floor z={p_kn.z:.3f}m (<0.20m)")
            kb = joint_angle_deg(p_hip, p_kn, p_an)
            min_kn = min(min_kn, kb)
            max_kn = max(max_kn, kb)
            if kb < 16.0 or kb > 136.0:
                errors.append(f"{name} f{f:02d} {side}Knee out of natural range {kb:.1f}deg")
            cross_leg = (p_an - p_kn).normalized().cross((p_kn - p_hip).normalized())
            if cross_leg.length > 0.15:
                up_x = (bmat(f"{side}UpLeg") @ Vector((1.0, 0.0, 0.0))).normalized()
                if cross_leg.normalized().dot(up_x) < 0.55:
                    errors.append(f"{name} f{f:02d} {side}Knee inverted backward!")

    if peak_foot_split < min_peak_split_m:
        errors.append(f"{name}: Peak foot split too narrow ({peak_foot_split:.2f}m < {min_peak_split_m:.2f}m)")

    seam_err = max(
        math.degrees(2.0 * math.acos(clamp(abs(frames_q[N_FRAMES - 1][bn].dot(lock_idle_q[bn])), 0.0, 1.0)))
        for bn in order
    )
    if seam_err > 0.1:
        errors.append(f"{name}: lock-idle end seam error {seam_err:.3f}deg (>0.1deg)")

    print(
        f"[AUDIT {name}] {N_FRAMES}f splitMax={peak_foot_split:.2f}m brakeDiff={max_brake_sole_diff:.4f}m "
        f"soleZ=[{min_sole:.4f}..{max_sole:.4f}] hipZ=[{min_hip:.3f}..{max_hip:.3f}] kneeZmin={min_knee_z:.3f}m "
        f"haZmin={min_hand_z:.2f}m tipZmin={min_tip_z:.2f}m haKn={min_hand_knee:.2f}m rib={min_rib:.3f}m | "
        f"palmZ={max_palm_up_dodge:+.2f} clav={max_clav:.1f} shSw={max_sh_swing:.1f} shTw={max_sh_twist:.1f} shBack={max_sh_ext_back:.1f} "
        f"elb=[{min_elb:.1f}..{max_elb:.1f}] faTw={max_fa_twist:.1f} wrAct=({max_wr_bend_act:.1f},{max_wr_twist_act:.1f}) "
        f"neck={max_neck:.1f} knee=[{min_kn:.1f}..{max_kn:.1f}] step={max_step_deg:.1f}({max_step_info}) "
        f"seam={seam_err:.4f}deg | violations={len(errors)}"
    )
    if errors:
        for e in errors[:24]:
            print("  ERROR:", e)
        raise RuntimeError(f"Anatomical depsgraph audit failed for {name} ({len(errors)} violations)")

    write_clip_json(out_path, name, order, frames_q, frames_hp, frames_root, cancel_frame=CANCEL_FRAME)


# ==============================================================================
# 1. FORWARD ANIME JET-DASH (39f / 0.6333s @ 60fps — Straight `W` + Free-Roam)
#    Original wide-stretched anime sprint-dash built for 45.71 deg ortho readability:
#    - Razor-low aerodynamic dive (`hipZ ~ 0.61 m`, `spineLean ~ 56-58 deg`) with
#      fierce forward target gaze (`head_pitch_world = 14 deg`).
#    - Massive stretched stride split (`~1.52-1.56 m`): Lead Left leg lunging far
#      ahead (`+0.76 m`, `~50 deg` loaded lunge) while trailing Right leg stretches
#      LONG and sleek behind (`-0.78 m`, `~28-36 deg` near-straight push-off jet leg!).
#    - Asymmetric open hands clearing torso & knees cleanly from all 45.71 deg views:
#      Right elevated forward-cutting knife-hand guard (`haKn >= 0.40 m`) paired with
#      Left streamlined rearward fanned speed-hand (`~28-36 deg` elbow).
#    - Crisp dual-foot grounded slide-brake (`f16..f23`) -> C2 staggered recovery.
# ==============================================================================
def build_fwd_tracks():
    return {
        "pelv_pos": [
            (0.0,  ( 0.00,  0.00, 0.82)),
            (3.0,  ( 0.00,  0.03, 0.65)),
            (6.0,  ( 0.00,  0.04, 0.61)),
            (10.0, ( 0.00,  0.04, 0.60)),  # Razor-low anime jet-dash CoG!
            (14.0, ( 0.00,  0.02, 0.64)),
            (18.0, ( 0.00,  0.00, 0.64)),  # Deep grounded dual-foot slide brake
            (22.0, ( 0.00,  0.00, 0.68)),
            (26.0, ( 0.00,  0.00, 0.78)),
            (32.0, ( 0.00,  0.00, 0.94)),
            (38.0, ( 0.00,  0.00, 1.10)),
        ],
        "hip_yaw":   [(0, 4), (4, -10), (10, -14), (15, -10), (20, -14), (25, -10), (31, -4), (38, 0)],
        "hip_pitch": [(0, 18), (4, 34), (10, 38), (16, 32), (21, 26), (26, 18), (32, 10), (38, 6)],
        "hip_roll":  [(0, 0), (4, -3), (10, -5), (16, -4), (21, -5), (26, -3), (32, -1), (38, 0)],
        # Sleek aggressive downward anime dive (~56-58 deg evaluated world lean at peak -> ~42 deg slide brake)!
        "spine_fwd": [(0, 30), (4, 58), (9, 63), (13, 60), (18, 49), (22, 42), (26, 32), (32, 20), (38, 14)],
        "spine_roll":[(0, 0), (4, -3), (10, -6), (16, -4), (22, -5), (26, -3), (32, -1), (38, 0)],
        "sh_yaw":    [(0, 4), (4, 12), (10, 16), (16, 6), (21, 2), (26, 0), (32, 0), (38, 0)],
        "head_yaw_world":   [(0, 0), (10, -2), (21, -1), (38, 0)],
        "head_pitch_world": [(0, 10), (10, 14), (21, 10), (38, 4)],
        "lf_pos": [
            (0.0,  ( 0.20,  0.24, 0.006)),
            (3.0,  ( 0.19,  0.54, 0.030)),
            (7.0,  ( 0.18,  0.74, 0.026)),
            (10.0, ( 0.18,  0.76, 0.016)),  # Far-reaching forward lead lunge!
            (14.0, ( 0.19,  0.68, 0.006)),  # Crisp front braking heel-plant
            (18.0, ( 0.20,  0.62, 0.006)),  # Grounded wide front slide-brake
            (22.0, ( 0.20,  0.54, 0.006)),
            (26.0, ( 0.20,  0.40, 0.006)),
            (32.0, ( 0.20,  0.24, 0.006)),
            (38.0, ( 0.20,  0.14, 0.006)),
        ],
        "rf_pos": [
            (0.0,  (-0.18, -0.24, 0.006)),
            (3.0,  (-0.18, -0.52, 0.006)),  # Explosive rearward push-off drive
            (7.0,  (-0.18, -0.74, 0.042)),  # Stretches LONG & STRAIGHT behind (~30 deg bend!)
            (10.0, (-0.18, -0.78, 0.052)),  # Peak split: (+0.18,+0.76) vs (-0.18,-0.78) = 1.58m spread!
            (14.0, (-0.19, -0.66, 0.024)),  # Pulls in crisply into dual-foot brake catch
            (17.0, (-0.20, -0.56, 0.006)),  # Flat dual-foot brake anchor (~1.22m wide!)
            (22.0, (-0.20, -0.46, 0.006)),
            (26.0, (-0.19, -0.34, 0.006)),
            (32.0, (-0.18, -0.24, 0.006)),
            (38.0, (-0.18, -0.18, 0.006)),
        ],
        "lf_pitch":    [(0, 0), (6, -10), (10, -8), (14, 4), (18, 3), (24, 0), (38, 0)],
        "rf_pitch":    [(0, 0), (3, -10), (10, -24), (14, -10), (17, 0), (24, 0), (38, 0)],
        "lf_yaw":      [(0, 4), (10, 4), (18, 6), (38, 4)],
        "rf_yaw":      [(0, -6), (10, -10), (18, -16), (38, -6)],
        "lf_knee_out": [(0, 0.24), (10, 0.16), (18, 0.24), (38, 0.28)],
        "rf_knee_out": [(0, 0.26), (10, 0.18), (18, 0.28), (38, 0.28)],
        # Left arm: sleek extended trailing fanned speed-hand (~38-48 deg elbow) streaming cleanly behind!
        "lh_chest": [
            (0.0,  ( 0.36,  0.04, -0.34)),
            (4.0,  ( 0.52, -0.15, -0.30)),
            (10.0, ( 0.54, -0.16, -0.32)),
            (16.0, ( 0.51, -0.14, -0.34)),
            (22.0, ( 0.47, -0.07, -0.35)),
            (29.0, ( 0.41,  0.14, -0.32)),
            (38.0, ( 0.36,  0.34, -0.28)),
        ],
        # Right arm: forward-slicing anime knife-hand at chest-forward height (zero knee clip, shTw <= 55 deg)!
        "rh_chest": [
            (0.0,  (-0.38,  0.08, -0.10)),
            (4.0,  (-0.46,  0.14,  0.12)),
            (10.0, (-0.48,  0.14,  0.16)),
            (16.0, (-0.45,  0.14,  0.06)),
            (22.0, (-0.44,  0.10, -0.12)),
            (29.0, (-0.49,  0.04, -0.24)),
            (38.0, (-0.54,  0.00, -0.32)),
        ],
        "lpole_chest": [(0, (-0.42, -0.86, 0.28)), (10, (-0.44, -0.84, 0.32)), (38, (-0.42, -0.86, 0.28))],
        "rpole_chest": [(0, (-0.42, -0.84, 0.34)), (10, (-0.34, -0.82, 0.46)), (22, (-0.38, -0.84, 0.38)), (38, (-0.42, -0.86, 0.28))],
        "l_pron_deg": [(0, 6), (4, -22), (10, -24), (20, -20), (38, 16)],
        "r_pron_deg": [(0, 14), (4, 24), (10, 28), (18, 22), (24, 14), (38, 16)],
        "l_fist": [(0, 0.16), (4, 0.00), (20, 0.04), (28, 0.25), (38, 0.35)],
        "r_fist": [(0, 0.18), (4, 0.00), (20, 0.06), (28, 0.55), (38, 0.92)],
    }


# ==============================================================================
# 1A. FREE-ROAM SEKÍRO-STYLE FORWARD QUICKSTEP (39f / 0.6333s @ 60fps — Unlocked Only)
#     Restored v13 athletic shinobi dash used exclusively in Free-Roam camera without
#     target lock (`DodgeStepFreeFwd` / `dodge-step-free-fwd.json`):
#     - Athletic forward dash lean (~40-44 deg spine inclination) with dropped pelvis
#       and subtle contralateral hip/chest counter-twist.
#     - Lead Left leg reaching forward (~18-24 deg micro-bend) + strongly tucked
#       trailing Right push-off leg (~108-118 deg bend) -> grounded Right brake catch.
#     - Compact rearward-swept clenched-fist arms with neutral 0.0 deg wrists.
# ==============================================================================
def build_free_roam_sekiro_fwd_tracks():
    return {
        "pelv_pos": [
            (0.0,  ( 0.00,  0.00, 0.86)),
            (3.0,  ( 0.00,  0.04, 0.76)),
            (6.0,  ( 0.00,  0.05, 0.76)),
            (10.0, ( 0.00,  0.05, 0.77)),
            (14.0, ( 0.00,  0.03, 0.73)),
            (18.0, (-0.01,  0.02, 0.71)),
            (22.0, (-0.01,  0.01, 0.72)),
            (26.0, (-0.01,  0.00, 0.79)),
            (32.0, (-0.01,  0.00, 0.95)),
            (38.0, ( 0.00,  0.00, 1.10)),
        ],
        "hip_yaw":   [(0, 4), (4, -6), (10, -12), (16, -8), (22, -12), (26, -8), (32, -4), (38, 0)],
        "hip_pitch": [(0, 20), (4, 40), (10, 46), (16, 40), (22, 34), (26, 23), (32, 12), (38, 6)],
        "hip_roll":  [(0, 0), (4, -3), (10, -5), (16, -4), (22, -5), (26, -3), (32, -1), (38, 0)],
        # Exaggerated gameplay-camera dive (~66-68 deg evaluated lean at peak -> ~52 deg brake catch, not flat!)
        "spine_fwd": [(0, 32), (4, 65), (8, 73), (11, 75), (15, 67), (18, 59), (22, 52), (26, 37), (32, 22), (38, 14)],
        "spine_roll":[(0, 0), (4, -3), (10, -6), (16, -4), (22, -5), (26, -3), (32, -1), (38, 0)],
        "sh_yaw":    [(0, 4), (4, 8), (10, 8), (16, -2), (22, -6), (26, -4), (32, -2), (38, 0)],
        # Counter-pitched gaze staying locked ahead while strictly inside 58 deg cervical ROM
        "head_yaw_world":   [(0, 0), (10, 0), (22, -1), (38, 0)],
        "head_pitch_world": [(0, 10), (10, 23), (22, 16), (38, 4)],
        "lf_pos": [
            (0.0,  (0.20,  0.14, 0.006)),
            (3.0,  (0.18,  0.32, 0.040)),
            (6.0,  (0.16,  0.58, 0.042)),
            (10.0, (0.14,  0.71, 0.008)),
            (14.0, (0.16,  0.50, 0.006)),
            (18.0, (0.17,  0.16, 0.006)),
            (22.0, (0.18, -0.18, 0.006)),
            (26.0, (0.18, -0.14, 0.006)),
            (32.0, (0.19,  0.02, 0.006)),
            (38.0, (0.20,  0.14, 0.006)),
        ],
        "rf_pos": [
            (0.0,  (-0.18, -0.14, 0.006)),
            (3.0,  (-0.18, -0.26, 0.006)),
            (6.0,  (-0.12, -0.34, 0.145)),
            (10.0, (-0.05, -0.30, 0.230)),
            (14.0, (-0.12, -0.18, 0.180)),
            (18.0, (-0.18,  0.18, 0.065)),
            (21.0, (-0.20,  0.44, 0.006)),
            (25.0, (-0.20,  0.42, 0.006)),
            (32.0, (-0.19,  0.14, 0.006)),
            (38.0, (-0.18, -0.18, 0.006)),
        ],
        "lf_pitch":    [(0, 0), (6, -12), (10, -16), (14, 0), (22, 0), (38, 0)],
        "rf_pitch":    [(0, 0), (3, -6), (10, -34), (14, -22), (21, 6), (25, 4), (38, 0)],
        "lf_yaw":      [(0, 4), (10, 4), (16, 2), (22, -4), (38, 4)],
        "rf_yaw":      [(0, -6), (10, -24), (15, -14), (21, -10), (38, -6)],
        "lf_knee_out": [(0, 0.26), (10, 0.16), (22, 0.28), (38, 0.30)],
        "rf_knee_out": [(0, 0.30), (6, 0.56), (10, 0.72), (15, 0.45), (22, 0.28), (38, 0.30)],
        "lh_chest": [
            (0.0,  ( 0.34,  0.08, -0.34)),
            (4.0,  ( 0.52, -0.09, -0.38)),
            (10.0, ( 0.55, -0.10, -0.38)),
            (16.0, ( 0.51, -0.09, -0.40)),
            (22.0, ( 0.48, -0.07, -0.40)),
            (29.0, ( 0.40,  0.12, -0.34)),
            (38.0, ( 0.36,  0.34, -0.28)),
        ],
        "rh_chest": [
            (0.0,  (-0.36,  0.00, -0.34)),
            (4.0,  (-0.46, -0.13, -0.415)),
            (10.0, (-0.48, -0.14, -0.425)),
            (16.0, (-0.45, -0.12, -0.43)),
            (22.0, (-0.44, -0.10, -0.43)),
            (29.0, (-0.47, -0.04, -0.36)),
            (38.0, (-0.54,  0.00, -0.32)),
        ],
        "l_pron_deg": [(0, 10), (4, -22), (10, -24), (22, -22), (38, 16)],
        "r_pron_deg": [(0, 10), (4, -24), (10, -26), (22, -22), (38, 16)],
        "l_fist": [(0, 0.75), (3, 1.00), (24, 1.00), (32, 0.55), (38, 0.35)],
        "r_fist": [(0, 0.85), (3, 1.00), (24, 1.00), (32, 0.94), (38, 0.92)],
    }


# ==============================================================================
# 1B. FRONT-DIAGONAL 45-DEG FLANK-CARVE ANIME DASH (39f / 0.6333s @ 60fps)
#     Locked-On `W+D` (`DodgeStepFwdDiag`) & `W+A` (`DodgeStepFwdDiagMirror`):
#     - Root stays oriented toward the locked target while Niko carves diagonally
#       45 deg Forward-Right (`hip_yaw = -34 deg`, `spine_roll = +14 deg` banking
#       into the cut, `spine_fwd = 62 deg` low dive, eyes locked straight onto target).
#     - Massive `~1.58 m` diagonal foot stretch: Lead Right leg lunging far
#       forward-right (`-0.56, +0.58`) while trailing Left leg stretches LONG &
#       STRAIGHT far back-left (`+0.58, -0.58`) — zero leg-crossing!
#     - Asymmetric carving arms clearing chest & knees: Target-side elevated Left
#       cutting knife-hand guard + Outer Right streamlined fanned speed-hand trailing.
# ==============================================================================
def build_fwd_diag_tracks():
    return {
        "pelv_pos": [
            (0.0,  ( 0.00,  0.00, 0.82)),
            (3.0,  ( 0.00,  0.02, 0.65)),
            (6.0,  ( 0.00,  0.02, 0.61)),
            (10.0, ( 0.00,  0.02, 0.60)),  # Razor-low flank-carve cornering CoG!
            (14.0, ( 0.00,  0.00, 0.64)),
            (18.0, ( 0.00,  0.00, 0.64)),  # Wide diagonal dual-foot skid brake
            (22.0, ( 0.00,  0.00, 0.68)),
            (26.0, ( 0.00,  0.00, 0.78)),
            (32.0, ( 0.00,  0.00, 0.94)),
            (38.0, ( 0.00,  0.00, 1.10)),
        ],
        "hip_yaw":   [(0, -4), (4, -26), (10, -34), (15, -32), (20, -28), (25, -20), (31, -10), (38, 0)],
        "hip_pitch": [(0, 18), (4, 32), (10, 36), (16, 30), (21, 25), (26, 18), (32, 10), (38, 6)],
        "hip_roll":  [(0, 0), (4, 8), (10, 12), (14, 4), (18, -8), (22, -10), (26, -6), (32, -2), (38, 0)],
        "spine_fwd": [(0, 30), (4, 57), (9, 62), (13, 58), (18, 48), (22, 40), (26, 31), (32, 20), (38, 14)],
        "spine_roll":[(0, 0), (4, 10), (10, 14), (14, 4), (18, -10), (22, -12), (26, -7), (32, -2), (38, 0)],
        "sh_yaw":    [(0, -2), (4, -14), (10, -18), (15, -18), (20, -16), (25, -12), (31, -5), (38, 0)],
        "head_yaw_world":   [(0, 0), (10, 4), (18, 3), (38, 0)],
        "head_pitch_world": [(0, 10), (10, 14), (20, 10), (38, 4)],
        "head_roll_world":  [(0, 0), (10, 4), (20, -4), (38, 0)],
        "rf_pos": [
            (0.0,  (-0.22,  0.14, 0.006)),
            (3.0,  (-0.42,  0.42, 0.030)),
            (7.0,  (-0.54,  0.56, 0.026)),
            (10.0, (-0.56,  0.58, 0.016)),  # Massive 45-deg forward-right lead lunge!
            (14.0, (-0.50,  0.52, 0.006)),  # Hard diagonal front brake plant
            (18.0, (-0.48,  0.46, 0.006)),
            (22.0, (-0.42,  0.36, 0.006)),
            (26.0, (-0.34,  0.16, 0.006)),
            (32.0, (-0.24, -0.04, 0.006)),
            (38.0, (-0.18, -0.18, 0.006)),
        ],
        "lf_pos": [
            (0.0,  ( 0.22, -0.14, 0.006)),
            (3.0,  ( 0.40, -0.40, 0.006)),  # Explosive diagonal push-off
            (7.0,  ( 0.55, -0.55, 0.040)),  # Stretched LONG & STRAIGHT rear jet leg!
            (10.0, ( 0.58, -0.58, 0.048)),  # Peak split: (-0.56,+0.58) vs (+0.58,-0.58) = 1.62m!
            (14.0, ( 0.48, -0.48, 0.022)),
            (17.0, ( 0.44, -0.40, 0.006)),  # Wide grounded dual-foot diagonal brake!
            (22.0, ( 0.40, -0.30, 0.006)),
            (26.0, ( 0.32, -0.14, 0.006)),
            (32.0, ( 0.24,  0.02, 0.006)),
            (38.0, ( 0.20,  0.14, 0.006)),
        ],
        "rf_pitch":    [(0, 0), (6, -10), (10, -8), (14, 4), (18, 3), (24, 0), (38, 0)],
        "lf_pitch":    [(0, 0), (3, -10), (10, -24), (14, -10), (17, 0), (24, 0), (38, 0)],
        "rf_yaw":      [(0, -10), (10, -40), (18, -36), (26, -22), (38, -6)],
        "lf_yaw":      [(0, 4), (10, -28), (18, -14), (26, -4), (38, 4)],
        "rf_knee_out": [(0, 0.24), (10, 0.18), (18, 0.26), (38, 0.28)],
        "lf_knee_out": [(0, 0.24), (10, 0.18), (18, 0.28), (38, 0.28)],
        # Left arm (target-side lead): forward-slicing anime knife-hand at chest-forward height (zero knee clip)!
        "lh_chest": [
            (0.0,  ( 0.38,  0.08, -0.10)),
            (4.0,  ( 0.46,  0.14,  0.12)),
            (10.0, ( 0.48,  0.14,  0.16)),
            (16.0, ( 0.45,  0.14,  0.06)),
            (22.0, ( 0.42,  0.14, -0.12)),
            (29.0, ( 0.39,  0.24, -0.24)),
            (38.0, ( 0.36,  0.34, -0.28)),
        ],
        # Right arm (outer carve): sleek extended trailing fanned speed-hand streaming cleanly behind!
        "rh_chest": [
            (0.0,  (-0.36,  0.02, -0.34)),
            (4.0,  (-0.52, -0.15, -0.30)),
            (10.0, (-0.54, -0.16, -0.32)),
            (16.0, (-0.51, -0.14, -0.34)),
            (22.0, (-0.48, -0.08, -0.35)),
            (29.0, (-0.50, -0.04, -0.33)),
            (38.0, (-0.54,  0.00, -0.32)),
        ],
        "lpole_chest": [(0, (-0.42, -0.84, 0.34)), (10, (-0.34, -0.82, 0.46)), (22, (-0.38, -0.84, 0.38)), (38, (-0.42, -0.86, 0.28))],
        "rpole_chest": [(0, (-0.42, -0.86, 0.28)), (10, (-0.44, -0.84, 0.32)), (38, (-0.42, -0.86, 0.28))],
        "l_pron_deg": [(0, 14), (4, 24), (10, 28), (18, 22), (38, 16)],
        "r_pron_deg": [(0, 6), (4, -22), (10, -24), (20, -20), (38, 16)],
        "l_fist": [(0, 0.16), (4, 0.00), (20, 0.06), (28, 0.25), (38, 0.35)],
        "r_fist": [(0, 0.18), (4, 0.00), (20, 0.04), (28, 0.55), (38, 0.92)],
    }


# ==============================================================================
# 2. BACKWARD & DIAGONAL-BACKWARD TARGET-LOCK STEP-DODGE (39f / 0.6333s @ 60fps)
#    Repurposes the user's approved wide-stretched drift pose (`user-skid-alt-pose.json`
#    / `dodge-skid-alt.json` peak silhouette — removed from Perfect Dodge) into a
#    buttery-smooth 60fps regular target-locked Straight-Back (`S`) & Diagonal-Back
#    (`S+A` mirrored / `S+D` unmirrored) dash (`DodgeStepBack` / `DodgeStepBackMirror`):
#      - Beat 1 — Explosive Push-Off Launch (f00..f05): Front Left foot stays planted
#        driving Niko backward (Z=0.006m) while trailing Right foot lifts cleanly
#        (~0.11m) sweeping far back-right as hips drop and torso leans into the drift.
#      - Beat 2A — Stretched-Stride Dash Glide (f06..f10): Hits the exact wide-stretched
#        `user-skid-alt` anime drift silhouette (~1.26m foot spread, bent open-hand
#        counterbalance arms, gaze locked straight onto target) with low skim clearance
#        (~0.035m) selling true high-speed dash travel rather than a glued slide.
#      - Beat 2B — Dual-Foot Grounded Drift Brake (f11..f23): BOTH soles plant dead-flat
#        at Z=0.0060m (bisection-leveled, diff<=0.002m) with living deceleration knee
#        compression & subtle upper-body/arm recoil follow-through.
#      - Beat 3 — Smooth Staggered 60fps Recovery (f24..f38): Pelvis/legs -> Spine ->
#        Arms/fingers uncurl smoothly back into exact <0.1 deg `lock-idle.json[f00]`
#        with low per-frame angular velocity (step <= 34 deg/f, zero pops).
# ==============================================================================
def quintic_smoothstep(e0, e1, x):
    """C2-continuous quintic Hermite step (0 velocity & 0 acceleration at endpoints for silky 60fps motion!)."""
    t = clamp((x - e0) / max(1e-6, e1 - e0), 0.0, 1.0)
    return t * t * t * (t * (t * 6.0 - 15.0) + 10.0)


def load_user_skid_alt_pose(order, parents, rest_world):
    with open(USER_SKID_ALT_POSE_JSON, "r", encoding="utf-8") as f:
        data = json.load(f)
    rest_w = data["rest_w"]
    pose_w = data["pose_w"]

    gltf_w = {}
    for cn in order:
        if cn in pose_w and cn in rest_w:
            rw = Quaternion(rest_w[cn]).normalized()
            pw = Quaternion(pose_w[cn]).normalized()
            d_bl = (pw @ rw.inverted()).normalized()
            d_gltf = bl_q_to_gltf(d_bl)
            gltf_w[cn] = (d_gltf @ rest_world[cn]).normalized()
        else:
            gltf_w[cn] = rest_world[cn].copy()

    q_loc = {}
    for cn in order:
        p = parents[cn]
        q_loc[cn] = (gltf_w[p].inverted() @ gltf_w[cn]).normalized() if (p and p in gltf_w) else gltf_w[cn].copy()
    return q_loc


def absorb_hand_twist_into_forearm(q_pose, order, parents, rest_world, arm, bmap, rest_w_bl, deps, max_wr_swing_deg=18.0):
    """Transfers 100% of axial wrist twist from *Hand into *ForeArm while preserving splayed hand orientation."""
    apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_pose, order, parents, 0.85, deps)
    M = arm.matrix_world
    for side in ("Left", "Right"):
        fa_pb = arm.pose.bones[bmap[f"{side}ForeArm"]]
        ha_pb = arm.pose.bones[bmap[f"{side}Hand"]]
        wr_delta = ha_pb.rotation_quaternion.normalized()
        if wr_delta.w < 0.0:
            wr_delta = -wr_delta
        wr_sw, wr_tw = swing_twist_deg(wr_delta, Vector((0.0, 1.0, 0.0)))

        q_tw_loc = Quaternion(Vector((0.0, 1.0, 0.0)), math.radians(wr_tw))
        q_sw_loc = (wr_delta @ q_tw_loc.inverted()).normalized()
        if q_sw_loc.w < 0.0:
            q_sw_loc = -q_sw_loc
        if wr_sw > max_wr_swing_deg and wr_sw > 1e-3:
            q_sw_loc = Quaternion((1.0, 0.0, 0.0, 0.0)).slerp(q_sw_loc, max_wr_swing_deg / wr_sw).normalized()

        fa_w = (M @ fa_pb.matrix).to_3x3().to_quaternion().normalized()
        fa_axis_w = ((M @ fa_pb.matrix).to_3x3() @ Vector((0.0, 1.0, 0.0))).normalized()
        q_fa_new = (Quaternion(fa_axis_w, math.radians(wr_tw)) @ fa_w).normalized()
        set_bone_world_rot(arm, fa_pb, q_fa_new, deps)

        ha_pb.rotation_quaternion = q_sw_loc
        deps.update()

    w_gltf = {}
    for cn in order:
        if cn in bmap:
            pb = arm.pose.bones[bmap[cn]]
            cur_w_bl = (arm.matrix_world @ pb.matrix).to_3x3().to_quaternion().normalized()
            d_bl = (cur_w_bl @ rest_w_bl[cn].inverted()).normalized()
            w_gltf[cn] = (bl_q_to_gltf(d_bl) @ rest_world[cn]).normalized()
        else:
            w_gltf[cn] = rest_world[cn].copy()

    out = {}
    for cn in order:
        p = parents[cn]
        out[cn] = (w_gltf[p].inverted() @ w_gltf[cn]).normalized() if (p and p in w_gltf) else w_gltf[cn].copy()
    return out


def level_right_sole_bisect(q_base, order, parents, rest_world, arm, bmap, rest_w_bl, deps):
    """Bisection-levels RightFoot to match LeftFoot height simultaneously (exact flat dual-foot brake!)."""
    lo, hi = -22.0, 22.0
    for _ in range(18):
        mid = 0.5 * (lo + hi)
        q_try = apply_world_overlays(q_base, order, parents, {
            "RightLeg":  make_euler_gltf(pitch_deg=mid),
            "RightFoot": make_euler_gltf(pitch_deg=-0.5 * mid),
        })
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_try, order, parents, 0.85, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        if rf_z < lf_z:
            hi = mid
        else:
            lo = mid
    fix = 0.5 * (lo + hi)
    q_lvl = apply_world_overlays(q_base, order, parents, {
        "RightLeg":  make_euler_gltf(pitch_deg=fix),
        "RightFoot": make_euler_gltf(pitch_deg=-0.5 * fix),
    })
    return q_lvl, fix


def export_backstep_drift_60fps(order, parents, rest_local, rest_world, scale_factor,
                                lock_idle_q, lock_idle_hp, arm, bmap, rest_w_bl, deps):
    name = "dodgeStepBack"
    q_user_raw = load_user_skid_alt_pose(order, parents, rest_world)
    q_user = absorb_hand_twist_into_forearm(
        q_user_raw, order, parents, rest_world, arm, bmap, rest_w_bl, deps, max_wr_swing_deg=18.0
    )

    # Expressive splayed open drift hands (matching identify_skid_shot.png Row 3!) + subtle recovery relaxation
    open_l = build_hand_finger_quats(rest_local, rest_world, order, parents, "Left", fist_w=0.0, spread_w=0.92)
    open_r = build_hand_finger_quats(rest_local, rest_world, order, parents, "Right", fist_w=0.0, spread_w=0.92)
    settle_l = build_hand_finger_quats(rest_local, rest_world, order, parents, "Left", fist_w=0.35, spread_w=0.30)
    settle_r = build_hand_finger_quats(rest_local, rest_world, order, parents, "Right", fist_w=0.45, spread_w=0.25)

    # 1. Exact approved peak pose (`identify_skid_shot.png` Row 3 — built from user-skid-alt-pose.json):
    #    Wide-stretched legs (~1.25m split!), sleek lean-back drift torso with fierce target-locked gaze,
    #    expressive bent-elbow open-hand counterbalance arms, forearm-absorbed clean wrists, flat dual soles!
    ov_peak = {
        "Hips":          make_euler_gltf(pitch_deg=0.0, yaw_deg=7.5, roll_deg=0.0),
        "Spine":         make_euler_gltf(pitch_deg=7.0, yaw_deg=3.5, roll_deg=-3.0),
        "Spine1":        make_euler_gltf(pitch_deg=7.5, yaw_deg=3.5, roll_deg=-3.0),
        "Spine2":        make_euler_gltf(pitch_deg=6.5, yaw_deg=3.0, roll_deg=-2.5),
        "Neck":          make_euler_gltf(pitch_deg=-11.5, yaw_deg=-5.0, roll_deg=3.5),
        "Head":          make_euler_gltf(pitch_deg=-14.0, yaw_deg=-6.5, roll_deg=4.0),
        "LeftUpLeg":     make_euler_gltf(pitch_deg=10.0, roll_deg=8.0),
        "LeftLeg":       make_euler_gltf(pitch_deg=-14.0),
        "LeftFoot":      make_euler_gltf(pitch_deg=4.0, roll_deg=-6.5),
        "RightUpLeg":    make_euler_gltf(pitch_deg=7.5, roll_deg=-9.5),
        "RightLeg":      make_euler_gltf(pitch_deg=-11.0),
        "RightFoot":     make_euler_gltf(pitch_deg=3.5, roll_deg=7.5),
        "LeftShoulder":  make_euler_gltf(pitch_deg=3.5, yaw_deg=8.0, roll_deg=-8.0),
        "LeftArm":       make_euler_gltf(pitch_deg=6.0, yaw_deg=13.0, roll_deg=14.0),
        "LeftForeArm":   make_euler_gltf(yaw_deg=12.0),
        "RightShoulder": make_euler_gltf(pitch_deg=-4.5, yaw_deg=-9.5, roll_deg=9.5),
        "RightArm":      make_euler_gltf(pitch_deg=-7.0, yaw_deg=-15.0, roll_deg=-15.0),
        "RightForeArm":  make_euler_gltf(yaw_deg=-12.0),
    }
    q_peak_raw = apply_world_overlays(q_user, order, parents, ov_peak)
    q_peak, rk_peak_fix = level_right_sole_bisect(
        q_peak_raw, order, parents, rest_world, arm, bmap, rest_w_bl, deps
    )
    for k, fq in open_l.items():
        q_peak[k] = slerp_q(q_peak[k], fq, 0.92)
    for k, fq in open_r.items():
        q_peak[k] = slerp_q(q_peak[k], fq, 0.92)

    # 2. Beat 1 — Snappy Push-Off Launch (f02..f05):
    #    Front Left foot drives firmly into floor (Z=0.006m) while trailing Right leg lifts ~0.10m
    #    sweeping wide-back as Niko drops cleanly from LockIdle through q_user into the backstep!
    q_launch_base = {bn: slerp_q(lock_idle_q[bn], q_user[bn], 0.62) for bn in order}
    q_launch = apply_world_overlays(q_launch_base, order, parents, {
        "LeftUpLeg":  make_euler_gltf(pitch_deg=-6.0),
        "LeftLeg":    make_euler_gltf(pitch_deg=9.0),
        "LeftFoot":   make_euler_gltf(pitch_deg=-4.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=32.0, roll_deg=-8.0),
        "RightLeg":   make_euler_gltf(pitch_deg=-48.0),
        "RightFoot":  make_euler_gltf(pitch_deg=-12.0),
    })
    for k, fq in open_l.items():
        q_launch[k] = slerp_q(q_launch[k], fq, 0.55)
    for k, fq in open_r.items():
        q_launch[k] = slerp_q(q_launch[k], fq, 0.55)

    # 3. Beat 2A — Explosive Stretched Dash Glide (f06..f09):
    #    Full q_peak wide-stretched silhouette with crisp trailing-foot reach right before braking catch!
    q_glide = apply_world_overlays(q_peak, order, parents, {
        "RightUpLeg": make_euler_gltf(pitch_deg=-3.0, roll_deg=-4.0),
        "RightLeg":   make_euler_gltf(pitch_deg=6.0),
        "RightFoot":  make_euler_gltf(pitch_deg=-10.0),
    })

    # 4. Beat 2B — Living Drift-Brake Settle (f15..f23):
    #    Both soles stay locked dead-flat at Z=0.006m while momentum gently rocks the torso slightly
    #    forward out of the peak back-arch, knees absorb +5 deg braking weight, and arms coil cleanly!
    ov_brake = {
        "Hips":        make_euler_gltf(pitch_deg=0.0, yaw_deg=1.5, roll_deg=0.0),
        "Spine":       make_euler_gltf(pitch_deg=-6.0, yaw_deg=-1.5, roll_deg=1.0),
        "Spine1":      make_euler_gltf(pitch_deg=-6.0, yaw_deg=-1.5, roll_deg=1.0),
        "Spine2":      make_euler_gltf(pitch_deg=-5.0, yaw_deg=-1.0, roll_deg=1.0),
        "Neck":        make_euler_gltf(pitch_deg=8.0, yaw_deg=2.0),
        "Head":        make_euler_gltf(pitch_deg=9.5, yaw_deg=2.5),
        "LeftUpLeg":   make_euler_gltf(pitch_deg=4.0),
        "LeftLeg":     make_euler_gltf(pitch_deg=-6.0),
        "LeftFoot":    make_euler_gltf(pitch_deg=2.0),
        "RightUpLeg":  make_euler_gltf(pitch_deg=4.0),
        "RightLeg":    make_euler_gltf(pitch_deg=-6.0),
        "RightFoot":   make_euler_gltf(pitch_deg=2.0),
        "LeftArm":     make_euler_gltf(pitch_deg=-6.0, yaw_deg=-6.0, roll_deg=-9.0),
        "LeftForeArm": make_euler_gltf(yaw_deg=-10.0),
        "RightArm":    make_euler_gltf(pitch_deg=-6.0, yaw_deg=6.0, roll_deg=9.0),
        "RightForeArm":make_euler_gltf(yaw_deg=10.0),
    }
    q_brake_raw = apply_world_overlays(q_peak, order, parents, ov_brake)
    q_brake, rk_brake_fix = level_right_sole_bisect(
        q_brake_raw, order, parents, rest_world, arm, bmap, rest_w_bl, deps
    )
    for k, fq in settle_l.items():
        q_brake[k] = slerp_q(q_brake[k], fq, 0.45)
    for k, fq in settle_r.items():
        q_brake[k] = slerp_q(q_brake[k], fq, 0.45)

    # 5. Beat 3 — Smooth Gather Step Recovery Waypoint (f29):
    #    Halfway back toward LockIdle with gentle rear-foot gather lift (~0.04m) so Niko steps
    #    smoothly back into combat readiness rather than sliding feet rigidly inward!
    q_rec_base = {bn: slerp_q(q_brake[bn], lock_idle_q[bn], 0.52) for bn in order}
    q_recover = apply_world_overlays(q_rec_base, order, parents, {
        "RightUpLeg": make_euler_gltf(pitch_deg=7.0),
        "RightLeg":   make_euler_gltf(pitch_deg=-11.0),
        "RightFoot":  make_euler_gltf(pitch_deg=-4.0),
    })

    print(f"  [dodgeStepBack user-skid-alt 60fps] rk_peak_fix={rk_peak_fix:+.1f}deg rk_brake_fix={rk_brake_fix:+.1f}deg")

    # Bone groups for fluid staggered overlapping action (legs/hips 0f -> spine +1.0f -> arms/hands +1.6f!)
    spine_bones = {"Spine", "Spine1", "Spine2", "Neck", "Head"}
    arm_bones = {
        "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand",
        "RightShoulder", "RightArm", "RightForeArm", "RightHand",
    }
    finger_bones = {bn for bn in order if any(x in bn for x in ("Thumb", "Index", "Middle", "Ring", "Pinky"))}

    frames_q, frames_hp, frames_root = [], [], []
    dist_fwd_gltf = -3.65 / scale_factor

    for f in range(N_FRAMES):
        tf = float(f)
        if f == 0 or f == N_FRAMES - 1:
            q_f = {bn: lock_idle_q[bn].copy() for bn in order}
            hp_f = lock_idle_hp.copy()
        else:
            def eval_smooth_60fps(bn, s_in, s_brake, s_out):
                # Quintic C2-smooth envelopes for buttery 60fps acceleration/deceleration across every beat!
                w_launch = quintic_smoothstep(0.0, 3.6 + 0.4 * s_in, tf)
                w_glide  = quintic_smoothstep(2.8 + 0.4 * s_in, 7.6 + 0.5 * s_in, tf)
                w_plant  = quintic_smoothstep(7.2 + 0.3 * s_in, 11.4 + 0.3 * s_in, tf)
                w_brake  = quintic_smoothstep(13.0 + s_brake, 22.5 + s_brake, tf)
                w_rec    = quintic_smoothstep(22.5 + 0.6 * s_out, 30.0 + 0.6 * s_out, tf)
                w_out    = quintic_smoothstep(29.0 + 0.4 * s_out, float(N_FRAMES - 1), tf)

                q_a = slerp_q(lock_idle_q[bn], q_launch[bn], w_launch)
                q_b = slerp_q(q_a, q_glide[bn], w_glide)
                q_c = slerp_q(q_b, q_peak[bn], w_plant)
                q_d = slerp_q(q_c, q_brake[bn], w_brake)
                q_e = slerp_q(q_d, q_recover[bn], w_rec)
                return slerp_q(q_e, lock_idle_q[bn], w_out)

            q_f = {}
            for bn in order:
                if bn in spine_bones:
                    q_f[bn] = eval_smooth_60fps(bn, s_in=0.9, s_brake=1.2, s_out=0.8)
                elif bn in arm_bones or bn in finger_bones:
                    q_f[bn] = eval_smooth_60fps(bn, s_in=1.5, s_brake=1.8, s_out=1.3)
                else:
                    q_f[bn] = eval_smooth_60fps(bn, s_in=0.0, s_brake=0.0, s_out=0.0)

            nom_z = lock_idle_hp.y * scale_factor
            apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_f, order, parents, nom_z, deps)
            lf_z, rf_z, _ = measure_soles(arm, bmap)
            # Subtle dash skim clearance right at peak glide burst (f05..f09 ONLY: +0.032m),
            # dead-flat grounded pin (Z=0.0060m) on launch push-off (f00..f04) AND dual-foot brake/recovery (f11..f38)!
            hop_w = quintic_smoothstep(4.2, 6.8, tf) * (1.0 - quintic_smoothstep(7.8, 10.8, tf))
            target_low_z = 0.0060 + 0.032 * hop_w
            pin_z = nom_z + (target_low_z - min(lf_z, rf_z))
            hp_f = Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z))

        prog = pchip_eval(ROOT_CURVE_BACK, tf)
        frames_q.append(q_f)
        frames_hp.append(hp_f)
        frames_root.append((dist_fwd_gltf * prog, 0.0))

    # Strict quaternion hemisphere continuity across every bone
    for bn in order:
        for f in range(1, N_FRAMES):
            if frames_q[f - 1][bn].dot(frames_q[f][bn]) < 0.0:
                frames_q[f][bn] = -frames_q[f][bn]

    # ==========================================================================
    # MANDATORY PER-FRAME EVALUATED DEPSGRAPH ANATOMICAL & SMOOTHNESS AUDIT GATE
    # ==========================================================================
    errors = []
    min_sole, max_sole = 999.0, -999.0
    max_brake_sole_diff = 0.0
    max_launch_rf_lift = 0.0
    peak_foot_split = 0.0
    min_hip, max_hip = 999.0, -999.0
    min_knee_z = 999.0
    min_hand_z, max_hand_z = 999.0, -999.0
    min_rib = 999.0
    max_clav = 0.0
    max_sh_swing, max_sh_twist = 0.0, 0.0
    min_elb, max_elb = 999.0, 0.0
    max_fa_twist, max_wr_bend, max_wr_twist = 0.0, 0.0, 0.0
    max_neck = 0.0
    min_kn, max_kn = 999.0, 0.0
    max_step_deg, max_step_info = 0.0, ""
    step_check_bones = (
        "Hips", "Spine", "Spine2", "Head",
        "LeftUpLeg", "LeftLeg", "RightUpLeg", "RightLeg",
        "LeftArm", "LeftForeArm", "RightArm", "RightForeArm",
    )

    for f, (q_f, hp_f) in enumerate(zip(frames_q, frames_hp)):
        if f > 0:
            prev_q = frames_q[f - 1]
            for bn in order:
                if prev_q[bn].dot(q_f[bn]) < 0.0:
                    errors.append(f"{name} f{f:02d} {bn}: quaternion hemisphere sign flip!")
            for bn in step_check_bones:
                ang = math.degrees(2.0 * math.acos(clamp(abs(prev_q[bn].dot(q_f[bn])), 0.0, 1.0)))
                if ang > max_step_deg:
                    max_step_deg = ang
                    max_step_info = f"f{f:02d}:{bn}"
                if ang > 38.0:
                    errors.append(f"{name} f{f:02d} {bn}: single-frame rotation snap {ang:.1f}deg (>38deg)")

        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_f, order, parents, hp_f.y * scale_factor, deps)
        M = arm.matrix_world
        lf_z, rf_z, hz = measure_soles(arm, bmap)
        low = min(lf_z, rf_z)
        min_sole = min(min_sole, low)
        max_sole = max(max_sole, low)
        min_hip = min(min_hip, hz)
        max_hip = max(max_hip, hz)

        if low < -0.003:
            errors.append(f"{name} f{f:02d}: sole clipped floor low={low:.4f}m")
        if (f <= 3 or f >= 12) and abs(low - 0.006) > 0.012:
            errors.append(f"{name} f{f:02d}: launch/brake/recovery sole floated low={low:.4f}m")
        if 2 <= f <= 5:
            max_launch_rf_lift = max(max_launch_rf_lift, rf_z)
        if 12 <= f <= 23:
            sdiff = abs(lf_z - rf_z)
            max_brake_sole_diff = max(max_brake_sole_diff, sdiff)
            if abs(lf_z - 0.006) > 0.014 or abs(rf_z - 0.006) > 0.014:
                errors.append(f"{name} f{f:02d}: brake catch dual-foot lock broken L={lf_z:.4f}m R={rf_z:.4f}m")

        def bpos(bn): return M @ arm.pose.bones[bmap[bn]].head
        def bmat(bn): return (M @ arm.pose.bones[bmap[bn]].matrix).to_3x3()
        def bdelta(bn): return arm.pose.bones[bmap[bn]].rotation_quaternion.normalized()

        foot_split = (bpos("LeftFoot") - bpos("RightFoot")).xy.length
        peak_foot_split = max(peak_foot_split, foot_split)

        m_ch = bmat("Spine2")
        a_seg, b_seg = bpos("Hips"), bpos("Neck")
        ab = b_seg - a_seg

        q_ch_w = m_ch.to_quaternion().normalized()
        q_hd_w = bmat("Head").to_quaternion().normalized()
        q_nh_rel = (rest_w_bl["Spine2"].inverted() @ rest_w_bl["Head"]).inverted() @ (q_ch_w.inverted() @ q_hd_w)
        nh_ang = math.degrees(2.0 * math.acos(clamp(abs(q_nh_rel.w), 0.0, 1.0)))
        max_neck = max(max_neck, nh_ang)
        if nh_ang > 56.0:
            errors.append(f"{name} f{f:02d}: neck+head over-deflected {nh_ang:.1f}deg (>56deg)")

        if f in (3, 8, 13, 21, 30):
            ch_up_w = (m_ch @ Vector((0.0, 1.0, 0.0))).normalized()
            lk = joint_angle_deg(bpos("LeftUpLeg"), bpos("LeftLeg"), bpos("LeftFoot"))
            rk = joint_angle_deg(bpos("RightUpLeg"), bpos("RightLeg"), bpos("RightFoot"))
            le = joint_angle_deg(bpos("LeftArm"), bpos("LeftForeArm"), bpos("LeftHand"))
            re = joint_angle_deg(bpos("RightArm"), bpos("RightForeArm"), bpos("RightHand"))
            print(
                f"  [BEAT f{f:02d} {name}] hipZ={hz:.3f}m split={foot_split:.2f}m "
                f"soles=(L:{lf_z:.4f}, R:{rf_z:.4f}) chUp=({ch_up_w.x:+.2f},{ch_up_w.y:+.2f},{ch_up_w.z:+.2f}) | "
                f"kn=({lk:.0f},{rk:.0f}) elb=({le:.0f},{re:.0f}) haZ=({bpos('LeftHand').z:.2f},{bpos('RightHand').z:.2f})"
            )

        for side in ("Left", "Right"):
            clav = math.degrees(2.0 * math.acos(clamp(abs(bdelta(f"{side}Shoulder").w), 0.0, 1.0)))
            max_clav = max(max_clav, clav)
            if clav > 24.0:
                errors.append(f"{name} f{f:02d} {side}Shoulder over-rotated {clav:.1f}deg (>24deg)")

            ua_sw, ua_tw = swing_twist_deg(bdelta(f"{side}Arm"), Vector((0.0, 1.0, 0.0)))
            max_sh_swing = max(max_sh_swing, ua_sw)
            max_sh_twist = max(max_sh_twist, abs(ua_tw))
            if ua_sw > 98.0:
                errors.append(f"{name} f{f:02d} {side}Arm swing {ua_sw:.1f}deg (>98deg)")
            if abs(ua_tw) > 65.0:
                errors.append(f"{name} f{f:02d} {side}Arm axial twist {ua_tw:.1f}deg (>65deg)")

            p_sh, p_el, p_ha = bpos(f"{side}Arm"), bpos(f"{side}ForeArm"), bpos(f"{side}Hand")
            eb = joint_angle_deg(p_sh, p_el, p_ha)
            min_elb = min(min_elb, eb)
            max_elb = max(max_elb, eb)
            if eb < 18.0 or eb > 150.0:
                errors.append(f"{name} f{f:02d} {side}Elbow out of natural range {eb:.1f}deg")

            _, fa_tw = swing_twist_deg(bdelta(f"{side}ForeArm"), Vector((0.0, 1.0, 0.0)))
            max_fa_twist = max(max_fa_twist, abs(fa_tw))
            if abs(fa_tw) > 75.0:
                errors.append(f"{name} f{f:02d} {side}ForeArm twist {fa_tw:.1f}deg (>75deg)")

            wr_sw, wr_tw = swing_twist_deg(bdelta(f"{side}Hand"), Vector((0.0, 1.0, 0.0)))
            max_wr_bend = max(max_wr_bend, wr_sw)
            max_wr_twist = max(max_wr_twist, abs(wr_tw))
            if wr_sw > 22.0:
                errors.append(f"{name} f{f:02d} {side}Hand wrist bend {wr_sw:.1f}deg (>22deg)")
            if abs(wr_tw) > 10.5:
                errors.append(f"{name} f{f:02d} {side}Hand wrist twist {wr_tw:.1f}deg (>10.5deg)")

            min_hand_z = min(min_hand_z, p_ha.z)
            max_hand_z = max(max_hand_z, p_ha.z)
            if p_ha.z < 0.24:
                errors.append(f"{name} f{f:02d} {side}Hand too close to floor z={p_ha.z:.3f}m (<0.24m)")

            for pt in (p_el, p_ha, 0.5 * (p_el + p_ha)):
                t_s = clamp((pt - a_seg).dot(ab) / max(1e-6, ab.length_squared), 0.0, 1.0)
                d_rib = (pt - (a_seg + ab * t_s)).length
                min_rib = min(min_rib, d_rib)
                if d_rib < 0.165:
                    errors.append(f"{name} f{f:02d} {side}Arm clipped ribcage d={d_rib:.3f}m (<0.165m)")

            p_hip, p_kn, p_an = bpos(f"{side}UpLeg"), bpos(f"{side}Leg"), bpos(f"{side}Foot")
            min_knee_z = min(min_knee_z, p_kn.z)
            if p_kn.z < 0.20:
                errors.append(f"{name} f{f:02d} {side}Knee dropped near floor z={p_kn.z:.3f}m (<0.20m)")
            kb = joint_angle_deg(p_hip, p_kn, p_an)
            min_kn = min(min_kn, kb)
            max_kn = max(max_kn, kb)
            if kb < 15.0 or kb > 136.0:
                errors.append(f"{name} f{f:02d} {side}Knee out of natural range {kb:.1f}deg")

    if max_launch_rf_lift < 0.06:
        errors.append(f"{name}: Beat 1 launch lacked rear-foot push-off clearance (max={max_launch_rf_lift:.3f}m < 0.06m)")
    if peak_foot_split < 1.20:
        errors.append(f"{name}: Peak foot spread too narrow ({peak_foot_split:.2f}m < 1.20m)")

    seam_err = max(
        math.degrees(2.0 * math.acos(clamp(abs(frames_q[fi][bn].dot(lock_idle_q[bn])), 0.0, 1.0)))
        for fi in (0, N_FRAMES - 1) for bn in order
    )
    if seam_err > 0.1:
        errors.append(f"{name}: lock-idle seam error {seam_err:.3f}deg (>0.1deg)")

    print(
        f"[AUDIT {name}] {N_FRAMES}f splitMax={peak_foot_split:.2f}m soleZ=[{min_sole:.4f}..{max_sole:.4f}] "
        f"brakeSoleDiff={max_brake_sole_diff:.4f}m launchRfLift={max_launch_rf_lift:.3f}m "
        f"hipZ=[{min_hip:.3f}..{max_hip:.3f}] kneeZmin={min_knee_z:.3f}m handZ=[{min_hand_z:.2f}..{max_hand_z:.2f}] "
        f"ribMin={min_rib:.3f}m | clav={max_clav:.1f} shSw={max_sh_swing:.1f} shTw={max_sh_twist:.1f} "
        f"elb=[{min_elb:.1f}..{max_elb:.1f}] faTw={max_fa_twist:.1f} wr=({max_wr_bend:.1f},{max_wr_twist:.1f}) "
        f"neck={max_neck:.1f} knee=[{min_kn:.1f}..{max_kn:.1f}] step={max_step_deg:.1f}({max_step_info}) "
        f"seam={seam_err:.4f}deg | violations={len(errors)}"
    )
    if errors:
        for e in errors[:24]:
            print("  ERROR:", e)
        raise RuntimeError(f"Anatomical depsgraph audit failed for {name} ({len(errors)} violations)")

    write_clip_json(OUT_BACK_JSON, name, order, frames_q, frames_hp, frames_root, cancel_frame=CANCEL_FRAME)


# ==============================================================================
# 3. LEFT LATERAL ANIME WIDE-SPLIT DASH (39f / 0.6333s @ 60fps — Locked `A`)
#    ZERO Sekiro foot-crossing! Blazing wide-stretched lateral jet burst:
#    - Razor-low diving torso (`hipZ ~ 0.60 m`, `spine_fwd ~ 61 deg`) banking hard
#      into the Left dash (`spine_roll = -15 deg`) then counter-banking (`+14 deg`)
#      into a massive wide grounded lateral slide-brake (`1.22 m` dual-foot plant!).
#    - Peak lateral foot spread `~1.54 m`: Lead Left leg lunges far Left (`+0.75 m`)
#      while trailing Right leg stretches LONG & STRAIGHT far Right (`-0.78 m`, `~30 deg`!)
#    - Asymmetric open hands clearing knees & chest: Left elevated cutting knife-hand
#      guard + Right streamlined rearward fanned speed-hand, eyes locked on target!
# ==============================================================================
def build_left_tracks():
    return {
        "pelv_pos": [
            (0.0,  ( 0.00,  0.00, 0.82)),
            (3.0,  ( 0.01, -0.01, 0.64)),
            (6.0,  ( 0.02, -0.02, 0.60)),
            (10.0, ( 0.02, -0.02, 0.59)),  # Razor-low lateral burst CoG!
            (14.0, ( 0.01, -0.02, 0.63)),
            (18.0, ( 0.00, -0.02, 0.64)),  # Wide grounded dual-foot lateral brake
            (22.0, ( 0.00, -0.02, 0.68)),
            (26.0, ( 0.00, -0.02, 0.77)),
            (32.0, ( 0.00, -0.01, 0.94)),
            (38.0, ( 0.00,  0.00, 1.10)),
        ],
        "hip_yaw":   [(0, 4), (4, 24), (10, 34), (15, 30), (20, 26), (25, 18), (31, 8), (38, 0)],
        "hip_pitch": [(0, 18), (4, 32), (10, 36), (16, 30), (21, 24), (26, 18), (32, 10), (38, 6)],
        "hip_roll":  [(0, 0), (4, -9), (10, -13), (14, -4), (18, 9), (22, 12), (26, 7), (32, 3), (38, 0)],
        "spine_fwd": [(0, 30), (4, 56), (9, 61), (13, 57), (18, 47), (22, 40), (26, 31), (32, 20), (38, 14)],
        "spine_roll":[(0, 0), (4, -10), (10, -15), (14, -4), (18, 11), (22, 14), (26, 8), (32, 3), (38, 0)],
        "sh_yaw":    [(0, 4), (4, 14), (10, 18), (15, 18), (20, 16), (25, 11), (31, 5), (38, 0)],
        "head_yaw_world":   [(0, 0), (10, -3), (18, -2), (38, 0)],
        "head_pitch_world": [(0, 10), (10, 14), (20, 10), (38, 4)],
        "head_roll_world":  [(0, 0), (10, -4), (20, 4), (38, 0)],
        "lf_pos": [
            (0.0,  ( 0.24,  0.14, 0.006)),
            (3.0,  ( 0.52,  0.16, 0.030)),
            (7.0,  ( 0.72,  0.14, 0.026)),
            (10.0, ( 0.75,  0.12, 0.016)),  # Far-reaching Left lead lunge!
            (14.0, ( 0.68,  0.14, 0.006)),  # Hard lateral front brake plant
            (18.0, ( 0.64,  0.16, 0.006)),  # Grounded wide brake (~1.22m split!)
            (22.0, ( 0.56,  0.16, 0.006)),
            (26.0, ( 0.42,  0.16, 0.006)),
            (32.0, ( 0.30,  0.15, 0.006)),
            (38.0, ( 0.20,  0.14, 0.006)),
        ],
        "rf_pos": [
            (0.0,  (-0.22, -0.18, 0.006)),
            (3.0,  (-0.48, -0.18, 0.006)),  # Explosive lateral push-off drive
            (7.0,  (-0.74, -0.14, 0.040)),  # Stretched LONG & STRAIGHT trailing jet leg!
            (10.0, (-0.78, -0.12, 0.046)),  # Peak split: (+0.75,+0.12) vs (-0.78,-0.12) = 1.55m!
            (14.0, (-0.64, -0.18, 0.022)),
            (17.0, (-0.56, -0.22, 0.006)),  # Flat dual-foot lateral brake catch!
            (22.0, (-0.48, -0.24, 0.006)),
            (26.0, (-0.36, -0.22, 0.006)),
            (32.0, (-0.26, -0.20, 0.006)),
            (38.0, (-0.18, -0.18, 0.006)),
        ],
        "lf_pitch":    [(0, 0), (6, -10), (10, -8), (14, 5), (18, 3), (24, 0), (38, 0)],
        "rf_pitch":    [(0, 0), (3, -10), (10, -24), (14, -10), (17, 0), (24, 0), (38, 0)],
        "lf_yaw":      [(0, 10), (10, 52), (18, 42), (26, 24), (38, 4)],
        "rf_yaw":      [(0, -6), (10, 34), (18, 8), (26, -2), (38, -6)],
        "lf_knee_out": [(0, 0.24), (10, 0.18), (18, 0.26), (38, 0.28)],
        "rf_knee_out": [(0, 0.24), (10, 0.16), (18, 0.26), (38, 0.28)],
        # Left lead arm: forward-slicing anime knife-hand high & clear of banked Left knee (`+hu`, small `+hf`)!
        "lh_chest": [
            (0.0,  ( 0.38,  0.08, -0.10)),
            (4.0,  ( 0.46,  0.14,  0.12)),
            (10.0, ( 0.48,  0.14,  0.16)),
            (16.0, ( 0.45,  0.14,  0.06)),
            (22.0, ( 0.42,  0.14, -0.12)),
            (29.0, ( 0.39,  0.24, -0.24)),
            (38.0, ( 0.36,  0.34, -0.28)),
        ],
        # Right trailing arm: sleek extended fanned speed-hand streaming cleanly behind!
        "rh_chest": [
            (0.0,  (-0.36,  0.02, -0.34)),
            (4.0,  (-0.52, -0.15, -0.30)),
            (10.0, (-0.54, -0.16, -0.32)),
            (16.0, (-0.51, -0.14, -0.34)),
            (22.0, (-0.48, -0.08, -0.35)),
            (29.0, (-0.50, -0.04, -0.33)),
            (38.0, (-0.54,  0.00, -0.32)),
        ],
        "lpole_chest": [(0, (-0.42, -0.84, 0.34)), (10, (-0.34, -0.82, 0.46)), (22, (-0.38, -0.84, 0.38)), (38, (-0.42, -0.86, 0.28))],
        "rpole_chest": [(0, (-0.42, -0.86, 0.28)), (10, (-0.44, -0.84, 0.32)), (38, (-0.42, -0.86, 0.28))],
        "l_pron_deg": [(0, 14), (4, 24), (10, 28), (18, 22), (38, 16)],
        "r_pron_deg": [(0, 6), (4, -22), (10, -24), (20, -20), (38, 16)],
        "l_fist": [(0, 0.16), (4, 0.00), (20, 0.06), (28, 0.25), (38, 0.35)],
        "r_fist": [(0, 0.18), (4, 0.00), (20, 0.04), (28, 0.55), (38, 0.92)],
    }


# ==============================================================================
# 4. RIGHT LATERAL ANIME WIDE-SPLIT DASH (39f / 0.6333s @ 60fps — NATIVE CLIP!)
#    ZERO Sekiro foot-crossing! True native Right-direction anime burst with exact
#    un-mirrored recovery into asymmetric `LockIdle` (zero mirrored arm-cross snap):
#    - Peak lateral foot spread `~1.54 m`: Lead Right leg lunges far Right (`-0.75 m`)
#      while trailing Left leg stretches LONG & STRAIGHT far Left (`+0.78 m`, `~30 deg`!)
#    - Asymmetric open hands clearing knees & chest: Right elevated cutting knife-hand
#      guard + Left streamlined rearward fanned speed-hand, eyes locked on target!
# ==============================================================================
def build_right_tracks():
    return {
        "pelv_pos": [
            (0.0,  ( 0.00,  0.00, 0.82)),
            (3.0,  (-0.01, -0.01, 0.64)),
            (6.0,  (-0.02, -0.02, 0.60)),
            (10.0, (-0.02, -0.02, 0.59)),  # Razor-low lateral burst CoG!
            (14.0, (-0.01, -0.02, 0.63)),
            (18.0, ( 0.00, -0.02, 0.64)),  # Wide grounded dual-foot lateral brake
            (22.0, ( 0.00, -0.02, 0.68)),
            (26.0, ( 0.00, -0.02, 0.77)),
            (32.0, ( 0.00, -0.01, 0.94)),
            (38.0, ( 0.00,  0.00, 1.10)),
        ],
        "hip_yaw":   [(0, -4), (4, -24), (10, -34), (15, -30), (20, -26), (25, -18), (31, -8), (38, 0)],
        "hip_pitch": [(0, 18), (4, 32), (10, 36), (16, 30), (21, 24), (26, 18), (32, 10), (38, 6)],
        "hip_roll":  [(0, 0), (4, 9), (10, 13), (14, 4), (18, -9), (22, -12), (26, -7), (32, -3), (38, 0)],
        "spine_fwd": [(0, 30), (4, 56), (9, 61), (13, 57), (18, 47), (22, 40), (26, 31), (32, 20), (38, 14)],
        "spine_roll":[(0, 0), (4, 10), (10, 15), (14, 4), (18, -11), (22, -14), (26, -8), (32, -3), (38, 0)],
        "sh_yaw":    [(0, -4), (4, -14), (10, -18), (15, -18), (20, -16), (25, -11), (31, -5), (38, 0)],
        "head_yaw_world":   [(0, 0), (10, 3), (18, 2), (38, 0)],
        "head_pitch_world": [(0, 10), (10, 14), (20, 10), (38, 4)],
        "head_roll_world":  [(0, 0), (10, 4), (20, -4), (38, 0)],
        "rf_pos": [
            (0.0,  (-0.24,  0.08, 0.006)),
            (3.0,  (-0.52,  0.14, 0.030)),
            (7.0,  (-0.72,  0.14, 0.026)),
            (10.0, (-0.75,  0.12, 0.016)),  # Far-reaching Right lead lunge!
            (14.0, (-0.68,  0.14, 0.006)),  # Hard lateral front brake plant
            (18.0, (-0.64,  0.16, 0.006)),  # Grounded wide brake (~1.22m split!)
            (22.0, (-0.56,  0.12, 0.006)),
            (26.0, (-0.42,  0.02, 0.006)),
            (32.0, (-0.28, -0.10, 0.006)),
            (38.0, (-0.18, -0.18, 0.006)),
        ],
        "lf_pos": [
            (0.0,  ( 0.22, -0.10, 0.006)),
            (3.0,  ( 0.48, -0.14, 0.006)),  # Explosive lateral push-off drive
            (7.0,  ( 0.74, -0.14, 0.040)),  # Stretched LONG & STRAIGHT trailing jet leg!
            (10.0, ( 0.78, -0.12, 0.046)),  # Peak split: (-0.75,+0.12) vs (+0.78,-0.12) = 1.55m!
            (14.0, ( 0.64, -0.18, 0.022)),
            (17.0, ( 0.56, -0.22, 0.006)),  # Flat dual-foot lateral brake catch!
            (22.0, ( 0.48, -0.18, 0.006)),
            (26.0, ( 0.36, -0.06, 0.006)),
            (32.0, ( 0.26,  0.06, 0.006)),
            (38.0, ( 0.20,  0.14, 0.006)),
        ],
        "rf_pitch":    [(0, 0), (6, -10), (10, -8), (14, 5), (18, 3), (24, 0), (38, 0)],
        "lf_pitch":    [(0, 0), (3, -10), (10, -24), (14, -10), (17, 0), (24, 0), (38, 0)],
        "rf_yaw":      [(0, -10), (10, -52), (18, -42), (26, -24), (38, -6)],
        "lf_yaw":      [(0, 6), (10, -34), (18, -8), (26, 2), (38, 4)],
        "rf_knee_out": [(0, 0.24), (10, 0.18), (18, 0.26), (38, 0.28)],
        "lf_knee_out": [(0, 0.24), (10, 0.16), (18, 0.26), (38, 0.28)],
        # Left trailing arm: sleek extended fanned speed-hand streaming cleanly behind!
        "lh_chest": [
            (0.0,  ( 0.36,  0.04, -0.34)),
            (4.0,  ( 0.52, -0.15, -0.30)),
            (10.0, ( 0.54, -0.16, -0.32)),
            (16.0, ( 0.51, -0.14, -0.34)),
            (22.0, ( 0.47, -0.07, -0.35)),
            (29.0, ( 0.41,  0.14, -0.32)),
            (38.0, ( 0.36,  0.34, -0.28)),
        ],
        # Right lead arm: forward-slicing anime knife-hand high & clear of banked Right knee (`+hu`, small `+hf`)!
        "rh_chest": [
            (0.0,  (-0.38,  0.08, -0.10)),
            (4.0,  (-0.46,  0.14,  0.12)),
            (10.0, (-0.48,  0.14,  0.16)),
            (16.0, (-0.45,  0.14,  0.06)),
            (22.0, (-0.44,  0.10, -0.12)),
            (29.0, (-0.49,  0.04, -0.24)),
            (38.0, (-0.54,  0.00, -0.32)),
        ],
        "lpole_chest": [(0, (-0.42, -0.86, 0.28)), (10, (-0.44, -0.84, 0.32)), (38, (-0.42, -0.86, 0.28))],
        "rpole_chest": [(0, (-0.42, -0.84, 0.34)), (10, (-0.34, -0.82, 0.46)), (22, (-0.38, -0.84, 0.38)), (38, (-0.42, -0.86, 0.28))],
        "l_pron_deg": [(0, 6), (4, -22), (10, -24), (20, -20), (38, 16)],
        "r_pron_deg": [(0, 14), (4, 24), (10, 28), (18, 22), (24, 14), (38, 16)],
        "l_fist": [(0, 0.16), (4, 0.00), (20, 0.04), (28, 0.25), (38, 0.35)],
        "r_fist": [(0, 0.18), (4, 0.00), (20, 0.06), (28, 0.55), (38, 0.92)],
    }


def main():
    only = None
    if "--" in sys.argv:
        extra = sys.argv[sys.argv.index("--") + 1:]
        if len(extra) >= 2 and extra[0] == "--only":
            only = extra[1]

    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    lock_idle_q, lock_idle_hp = load_clip_f0(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])
    arm, bmap, rest_w_bl, deps = setup_niko_armature()
    poser = NikoIkPoser(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, scale_factor, deps)
    print(
        f"Niko IK rig metrics: femur={poser.l_femur:.3f}m tibia={poser.l_tibia:.3f}m "
        f"soleOff={poser.sole_offset:.3f}m uArm={poser.l_upper_arm:.3f}m fArm={poser.l_forearm:.3f}m"
    )

    if only in (None, "dodgeStepFwd"):
        audit_and_export(
            "dodgeStepFwd", OUT_FWD_JSON, build_fwd_tracks(), ROOT_CURVE_FWD,
            dist_fwd_m=3.70, dist_left_m=0.0,
            poser=poser, order=order, parents=parents, rest_world=rest_world,
            scale_factor=scale_factor, lock_idle_q=lock_idle_q, lock_idle_hp=lock_idle_hp,
            arm=arm, bmap=bmap, rest_w_bl=rest_w_bl, deps=deps,
            hand_modes={"l_hand_mode": "trail", "r_hand_mode": "lead"},
        )
    if only in (None, "dodgeStepFreeFwd"):
        audit_and_export(
            "dodgeStepFreeFwd", OUT_FREE_FWD_JSON, build_free_roam_sekiro_fwd_tracks(), ROOT_CURVE_FWD,
            dist_fwd_m=3.70, dist_left_m=0.0,
            poser=poser, order=order, parents=parents, rest_world=rest_world,
            scale_factor=scale_factor, lock_idle_q=lock_idle_q, lock_idle_hp=lock_idle_hp,
            arm=arm, bmap=bmap, rest_w_bl=rest_w_bl, deps=deps,
            hand_modes={"l_hand_mode": "fist", "r_hand_mode": "fist"},
            min_peak_split_m=0.85,
            require_dual_brake=False,
        )
    if only in (None, "dodgeStepFwdDiag"):
        audit_and_export(
            "dodgeStepFwdDiag", OUT_FWD_DIAG_JSON, build_fwd_diag_tracks(), ROOT_CURVE_FWD,
            dist_fwd_m=2.62, dist_left_m=-2.62,
            poser=poser, order=order, parents=parents, rest_world=rest_world,
            scale_factor=scale_factor, lock_idle_q=lock_idle_q, lock_idle_hp=lock_idle_hp,
            arm=arm, bmap=bmap, rest_w_bl=rest_w_bl, deps=deps,
            hand_modes={"l_hand_mode": "lead", "r_hand_mode": "trail"},
        )
    if only in (None, "dodgeStepBack"):
        export_backstep_drift_60fps(
            order=order, parents=parents, rest_local=rest_local, rest_world=rest_world,
            scale_factor=scale_factor, lock_idle_q=lock_idle_q, lock_idle_hp=lock_idle_hp,
            arm=arm, bmap=bmap, rest_w_bl=rest_w_bl, deps=deps,
        )
    if only in (None, "dodgeStepLeft"):
        audit_and_export(
            "dodgeStepLeft", OUT_LEFT_JSON, build_left_tracks(), ROOT_CURVE_SIDE,
            dist_fwd_m=0.0, dist_left_m=3.70,
            poser=poser, order=order, parents=parents, rest_world=rest_world,
            scale_factor=scale_factor, lock_idle_q=lock_idle_q, lock_idle_hp=lock_idle_hp,
            arm=arm, bmap=bmap, rest_w_bl=rest_w_bl, deps=deps,
            hand_modes={"l_hand_mode": "lead", "r_hand_mode": "trail"},
        )
    if only in (None, "dodgeStepRight"):
        audit_and_export(
            "dodgeStepRight", OUT_RIGHT_JSON, build_right_tracks(), ROOT_CURVE_SIDE,
            dist_fwd_m=0.0, dist_left_m=-3.70,
            poser=poser, order=order, parents=parents, rest_world=rest_world,
            scale_factor=scale_factor, lock_idle_q=lock_idle_q, lock_idle_hp=lock_idle_hp,
            arm=arm, bmap=bmap, rest_w_bl=rest_w_bl, deps=deps,
            hand_modes={"l_hand_mode": "trail", "r_hand_mode": "lead"},
        )
    print("ALL requested 60fps Niko directional step-dodge clips exported cleanly!")


if __name__ == "__main__":
    main()
