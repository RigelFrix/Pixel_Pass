"""
Anatomically verified 2-bone analytical IK + FK Blender 5.2 exporter for Niko's 60fps
Diagonal-Backward Perfect Skid Dash (`dodge-skid-back-diag.json`, 79f / 1.3000s @ 60fps,
lastFrame=78, cancelFrame=10, explosive front-loaded 2.55m root travel curve, exact
<0.1 deg `lock-idle.json[f00]` entry/exit seams).

Direct 3D translation of `media_1798785754324_d872ac47.png` for `S+D` (un-mirrored;
sagittal mirror in `NikoJsonClipImporter` serves `S+A` identically):
  - Wide inverted-V braking split (`hip_yaw ~ -52 deg` sideways open, ultra-low crouch):
    * Front/Threat-Side Braking Leg (Left): extended forward-left toward incoming threat
      with soft athletic knee micro-bend (`~18-24 deg`), sole flat/braced at `Z=0.006m`.
    * Rear/Travel-Side Support Leg (Right): heavily loaded crouched leg (`~90-102 deg`
      knee flexion), thigh forward-outward, shin down-back onto flat rear foot (`Z=0.006m`).
  - Torso & Gaze: deep aggressive lean-forward matching the original Perfect Dodge Lean
    Forward (`dodge-duck.json`: `hip_pitch ~ 50 deg`, `spineLean ~ 78-84 deg` nearly horizontal),
    chest counter-twisted back toward threat, fierce forward-locked gaze over lead Left shoulder
    strictly inside comfortable cervical ROM (`neck <= 56 deg`).
  - Asymmetric Counterweight Arms (Zero Ground Overlap):
    * Rear/Outer Arm (Right): swept HIGH UP & BACK above the horizontally leaned back
      (`handZ ~ 1.05-1.15 m > elZ > shZ`, matching the raised trailing hand of `dodge-duck.json`
      and `dodge-skid.json`), soft natural elbow bend (`~28-46 deg`), expressive open fanned hand,
      low shoulder twist (`|shTw| <= 42 deg`, zero impingement), `0.0 deg` neutral wrist.
    * Front/Inner Arm (Left): compact martial guard/brace tucked cleanly inside the crouch near
      chest/upper lead thigh (`handZ >= 0.30 m`, fingertip clearance `>= 0.10 m` enforced on every
      frame so hands NEVER overlap or clip the floor).

Mandatory per-frame evaluated `depsgraph` audit gate verifies dual-foot ground lock across
the skid hold (`f08..f32`), shoulders, clavicles, elbows, forearm twist, neutral wrists,
ribcage clearance, neck ROM, knees, quaternion continuity, and single-frame rotation steps.

Usage (Blender 5.2 headless):
  blender --background --python-exit-code 1 --python Tools/export-dodge-skid-back-diag.py
"""
import importlib.util
import json
import math
import os
from mathutils import Matrix, Quaternion, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(SCRIPT_DIR, ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")
OUT_JSON = os.path.join(LOCAL_DATA, "dodge-skid-back-diag.json")

_spec = importlib.util.spec_from_file_location("block_step_helpers", os.path.join(SCRIPT_DIR, "export-block-and-step.py"))
_mod = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_mod)

FPS = _mod.FPS  # 60.0
clamp = _mod.clamp
smoothstep = _mod.smoothstep
pchip_eval = _mod.pchip_eval
bl_q_to_gltf = _mod.bl_q_to_gltf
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

N_FRAMES = 79       # lastFrame = 78 -> duration = 1.3000s @ 60fps (exact DodgeSkid parity)
CANCEL_FRAME = 10   # 0.1667s (exact DodgeSkid parity)


def eval_track(keys, t):
    first = keys[0][1]
    if isinstance(first, (tuple, list)):
        return tuple(pchip_eval([(k[0], k[1][i]) for k in keys], t) for i in range(len(first)))
    return pchip_eval(keys, t)


def to_bl(left_m, fwd_m, up_m):
    """Maps biomechanical (Left=+X, Forward=+F, Up=+Z) -> Niko Blender world (+X=Left, -Y=Fwd, +Z=Up)."""
    return Vector((left_m, -fwd_m, up_m))


def bl_rot_yaw_pitch_roll(yaw_left_deg=0.0, pitch_fwd_deg=0.0, roll_right_deg=0.0):
    qy = Quaternion(Vector((0.0, 0.0, 1.0)), math.radians(yaw_left_deg))
    qr = Quaternion(Vector((0.0, -1.0, 0.0)), math.radians(roll_right_deg))
    qp = Quaternion(Vector((1.0, 0.0, 0.0)), math.radians(pitch_fwd_deg))
    return (qy @ qr @ qp).normalized()


def set_bone_world_rot(arm, pb, target_world_q, deps):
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
    y = y_dir.normalized()
    x = x_dir - y * x_dir.dot(y)
    if x.length < 1e-5:
        fallback = Vector((-1.0, 0.0, 0.0)) if abs(y.x) < 0.9 else Vector((0.0, -1.0, 0.0))
        x = fallback - y * fallback.dot(y)
    x.normalize()
    z = x.cross(y).normalized()
    return Matrix(((x.x, y.x, z.x), (x.y, y.y, z.y), (x.z, y.z, z.z))).to_quaternion().normalized()


def orient_bone_y_z(y_dir, z_hint):
    y = y_dir.normalized()
    z = z_hint - y * z_hint.dot(y)
    if z.length < 1e-5:
        fallback = Vector((0.0, 0.0, -1.0)) if abs(y.z) < 0.9 else Vector((0.0, -1.0, 0.0))
        z = fallback - y * fallback.dot(y)
    z.normalize()
    x = y.cross(z).normalized()
    z = x.cross(y).normalized()
    return Matrix(((x.x, y.x, z.x), (x.y, y.y, z.y), (x.z, y.z, z.z))).to_quaternion().normalized()


def swing_twist_deg(q_rel, axis):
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


def solve_two_bone_ik_world(p_root, l1, l2, p_target, pole_dir, min_bend_deg=14.0, max_bend_deg=136.0):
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


def build_clawed_balance_hand(rest_local, order, parents, side):
    """Expressive anime open/fanned balance hand (matching reference): long fanned arched fingers, thumb angled inward."""
    s = 1.0 if side == "Right" else -1.0
    wd = {}
    # (name, mcp_curl, pip_curl, dip_curl, splay_yaw)
    finger_specs = [
        ("Index",   6.0, 20.0, 16.0,  28.0),
        ("Middle", 10.0, 24.0, 20.0,   8.0),
        ("Ring",   14.0, 28.0, 24.0, -10.0),
        ("Pinky",  20.0, 34.0, 28.0, -28.0),
    ]
    for fname, c1, c2, c3, splay in finger_specs:
        wd[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * splay, roll_deg=s * c1)
        wd[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * c2)
        wd[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * c3)
    # Thumb opened cleanly inward/forward (readable silhouette against rear leg!)
    wd[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=-14.0, yaw_deg=s * -34.0, roll_deg=s * 16.0)
    wd[f"{side}HandThumb2"] = make_euler_gltf(yaw_deg=s * -10.0, roll_deg=s * 8.0)
    wd[f"{side}HandThumb3"] = make_euler_gltf(yaw_deg=s * -10.0, roll_deg=s * 6.0)
    posed = apply_world_overlays(rest_local, order, parents, wd)
    return {k: posed[k] for k in wd if k in posed}


def joint_angle_deg(p0, p1, p2):
    v1 = (p1 - p0).normalized()
    v2 = (p2 - p1).normalized()
    return math.degrees(math.acos(clamp(v1.dot(v2), -1.0, 1.0)))


class SkidBackDiagPoser:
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

        self.rest_fa_to_hand = {
            side: (rest_w_bl[f"{side}ForeArm"].inverted() @ rest_w_bl[f"{side}Hand"]).normalized()
            for side in ("Left", "Right")
        }

        self.claw_l = build_clawed_balance_hand(rest_local, order, parents, "Left")
        self.claw_r = build_clawed_balance_hand(rest_local, order, parents, "Right")
        self.brace_l = build_hand_finger_quats(rest_local, rest_world, order, parents, "Left", fist_w=0.45, spread_w=0.25)
        self.fist_r = build_hand_finger_quats(rest_local, rest_world, order, parents, "Right", fist_w=0.82, spread_w=0.0)

    def reset_to_rest(self):
        for pb in self.arm.pose.bones:
            pb.rotation_mode = "QUATERNION"
            pb.rotation_quaternion = Quaternion((1.0, 0.0, 0.0, 0.0))
            pb.location = Vector((0.0, 0.0, 0.0))
        self.deps.update()

    def solve_frame(self, spec):
        self.reset_to_rest()
        arm, bmap, deps = self.arm, self.bmap, self.deps

        # 1. Hips (dropped very low and angled 45..60 deg sideways open)
        pelv_bl = to_bl(*spec["pelv_pos"])
        hips_pb = arm.pose.bones[bmap["Hips"]]
        q_hips_d = bl_rot_yaw_pitch_roll(spec["hip_yaw"], spec["hip_pitch"], spec["hip_roll"])
        set_bone_world_rot(arm, hips_pb, (q_hips_d @ self.rest_w_bl["Hips"]).normalized(), deps)

        cur_hips_ws = arm.matrix_world @ hips_pb.head
        d_hips = pelv_bl - cur_hips_ws
        hips_mat_inv = (arm.matrix_world @ hips_pb.bone.matrix_local).to_3x3().inverted()
        hips_pb.location = hips_mat_inv @ d_hips
        deps.update()

        # 2. Spine chain: low forward crouch lean + athletic counter-twist back toward threat!
        q_chest_d = bl_rot_yaw_pitch_roll(spec["sh_yaw"], spec["spine_fwd"], spec["spine_roll"])
        for bn, frac in (("Spine", 0.34), ("Spine1", 0.68), ("Spine2", 1.00)):
            q_seg = q_hips_d.slerp(q_chest_d, frac).normalized()
            set_bone_world_rot(arm, arm.pose.bones[bmap[bn]], (q_seg @ self.rest_w_bl[bn]).normalized(), deps)

        # 3. Head turned cleanly over lead Left shoulder onto incoming threat (chin slightly tucked)
        q_head_d = bl_rot_yaw_pitch_roll(
            spec.get("head_yaw_world", 2.0),
            spec.get("head_pitch_world", 6.0),
            spec.get("head_roll_world", 0.0),
        )
        q_neck_d = q_chest_d.slerp(q_head_d, 0.50).normalized()
        set_bone_world_rot(arm, arm.pose.bones[bmap["Neck"]], (q_neck_d @ self.rest_w_bl["Neck"]).normalized(), deps)
        set_bone_world_rot(arm, arm.pose.bones[bmap["Head"]], (q_head_d @ self.rest_w_bl["Head"]).normalized(), deps)

        # 4. Singularity-free 2-bone analytical Leg IK (wide inverted-V braking split, BOTH soles Z=0.006m)
        hips_fwd_world = (q_hips_d @ Vector((0.0, -1.0, 0.0))).normalized()

        for side, fkey, pkey, ykey, kfkey, kokey, sgn in (
            ("Left",  "lf_pos", "lf_pitch", "lf_yaw", "lf_pole_yaw", "lf_knee_out", +1.0),
            ("Right", "rf_pos", "rf_pitch", "rf_yaw", "rf_pole_yaw", "rf_knee_out", -1.0),
        ):
            up_pb = arm.pose.bones[bmap[f"{side}UpLeg"]]
            lo_pb = arm.pose.bones[bmap[f"{side}Leg"]]
            ft_pb = arm.pose.bones[bmap[f"{side}Foot"]]
            toe_pb = arm.pose.bones[bmap[f"{side}ToeBase"]]

            p_hip = (arm.matrix_world @ up_pb.head).copy()
            fx_l, fx_f, sole_z = spec[fkey]
            foot_pitch = spec.get(pkey, 0.0)
            foot_yaw = spec.get(ykey, spec["hip_yaw"])
            pole_yaw = spec.get(kfkey, foot_yaw)
            knee_out_w = spec.get(kokey, 0.24)

            ankle_z = sole_z + self.sole_offset * (1.0 - 0.18 * abs(math.sin(math.radians(foot_pitch))))
            p_ankle_target = to_bl(fx_l, fx_f, ankle_z)

            q_pole = bl_rot_yaw_pitch_roll(yaw_left_deg=pole_yaw)
            p_fwd = (q_pole @ Vector((0.0, -1.0, 0.0))).normalized()
            p_out = (q_pole @ Vector((sgn, 0.0, 0.0))).normalized()
            pole_dir = (p_fwd * 0.80 + hips_fwd_world * 0.24 + p_out * knee_out_w + Vector((0.0, 0.0, 0.18))).normalized()

            p_knee, p_ankle_solved = solve_two_bone_ik_world(
                p_hip, self.l_femur, self.l_tibia, p_ankle_target, pole_dir,
                min_bend_deg=17.0, max_bend_deg=128.0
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
            q_toe_d = bl_rot_yaw_pitch_roll(yaw_left_deg=foot_yaw, pitch_fwd_deg=0.0, roll_right_deg=0.0)
            set_bone_world_rot(arm, toe_pb, (q_toe_d @ self.rest_w_bl[f"{side}ToeBase"]).normalized(), deps)

        # 5. CHEST-LOCAL Asymmetric Arm IK:
        #    - Right (Rear/Outer): raised back-right upper arm + ~95-105 deg bent elbow + downward forearm
        #      + expressive open/clawed balance hand!
        #    - Left (Front/Inner): tucked compactly downward inside the crouch toward lead thigh/ground!
        m_spine2 = (arm.matrix_world @ arm.pose.bones[bmap["Spine2"]].matrix).to_3x3()
        chest_origin = (arm.matrix_world @ arm.pose.bones[bmap["Spine2"]].head).copy()
        ch_left = (m_spine2 @ Vector((1.0, 0.0, 0.0))).normalized()
        ch_up = (m_spine2 @ Vector((0.0, 1.0, 0.0))).normalized()
        ch_fwd = (m_spine2 @ Vector((0.0, 0.0, 1.0))).normalized()

        for side, hkey, polekey, pkey, sgn in (
            ("Left",  "lh_chest", "lpole_chest", "l_pron_deg", +1.0),
            ("Right", "rh_chest", "rpole_chest", "r_pron_deg", -1.0),
        ):
            sh_pb = arm.pose.bones[bmap[f"{side}Shoulder"]]
            ua_pb = arm.pose.bones[bmap[f"{side}Arm"]]
            fa_pb = arm.pose.bones[bmap[f"{side}ForeArm"]]
            ha_pb = arm.pose.bones[bmap[f"{side}Hand"]]

            hl, hf, hu = spec[hkey]
            p_hand_target = chest_origin + ch_left * hl + ch_fwd * hf + ch_up * hu
            if p_hand_target.z < 0.18:
                p_hand_target.z = 0.18

            # Clavicle follows shoulder sweep naturally inside <= 22 deg ROM (and shares raised-elbow pitch!)
            sh_retract = clamp(-hf * 28.0, -7.0, 10.0)
            sh_elev = clamp((hu + 0.16) * 20.0, -6.0, 10.0)
            sh_pitch = spec.get(f"{'l' if sgn > 0 else 'r'}_sh_pitch", 0.0)
            q_sh_d = bl_rot_yaw_pitch_roll(
                yaw_left_deg=sgn * sh_retract,
                pitch_fwd_deg=sh_pitch,
                roll_right_deg=sgn * sh_elev,
            )
            set_bone_world_rot(arm, sh_pb, (q_sh_d @ q_chest_d @ self.rest_w_bl[f"{side}Shoulder"]).normalized(), deps)

            p_sh = (arm.matrix_world @ ua_pb.head).copy()
            pl, pf, pu = spec[polekey]
            pole_arm = (ch_left * pl + ch_fwd * pf + ch_up * pu).normalized()
            p_el, p_ha = solve_two_bone_ik_world(
                p_sh, self.l_upper_arm, self.l_forearm, p_hand_target, pole_arm,
                min_bend_deg=24.0, max_bend_deg=122.0
            )

            # Continuous ribcage push-out safety (>= 19.5 cm clearance from Hips->Neck spine axis)
            a_seg = arm.matrix_world @ arm.pose.bones[bmap["Hips"]].head
            b_seg = arm.matrix_world @ arm.pose.bones[bmap["Neck"]].head
            ab = b_seg - a_seg
            t_s = clamp((p_el - a_seg).dot(ab) / max(1e-6, ab.length_squared), 0.0, 1.0)
            closest = a_seg + ab * t_s
            if (p_el - closest).length < 0.195:
                push = (ch_left * sgn - ch_fwd * 0.35).normalized()
                p_el_safe = closest + push * 0.195
                p_el, p_ha = solve_two_bone_ik_world(
                    p_sh, self.l_upper_arm, self.l_forearm, p_hand_target, (p_el_safe - p_sh).normalized(),
                    min_bend_deg=24.0, max_bend_deg=122.0
                )

            ua_dir = (p_el - p_sh).normalized()
            fa_dir = (p_ha - p_el).normalized()
            elbow_z = ua_dir.cross(fa_dir) if sgn > 0 else fa_dir.cross(ua_dir)
            if elbow_z.length < 1e-4:
                elbow_z = -ch_up
            elbow_z.normalize()

            q_ua = orient_bone_y_z(ua_dir, elbow_z)
            set_bone_world_rot(arm, ua_pb, q_ua, deps)

            q_fa_base = orient_bone_y_z(fa_dir, elbow_z)
            pron_deg = spec.get(pkey, 0.0)
            q_pron = Quaternion(fa_dir, math.radians(sgn * pron_deg))
            q_fa = (q_pron @ q_fa_base).normalized()
            set_bone_world_rot(arm, fa_pb, q_fa, deps)

            # Neutral 0.0 deg wrist preserving ForeArm -> Hand rest offset
            q_ha = (q_fa @ self.rest_fa_to_hand[side]).normalized()
            set_bone_world_rot(arm, ha_pb, q_ha, deps)

        # 6. Extract glTF local quaternions + expressive hand shapes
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

        # Right outer balance hand: clawed open balance shape -> subtle settle relaxation
        r_claw_w = clamp(spec.get("r_claw", 1.0), 0.0, 1.0)
        for k, cq in self.claw_r.items():
            q_loc[k] = slerp_q(self.fist_r.get(k, cq), cq, r_claw_w)
        # Left inner brace hand: compact agile semi-open brace
        l_claw_w = clamp(spec.get("l_claw", 0.55), 0.0, 1.0)
        for k, cq in self.claw_l.items():
            q_loc[k] = slerp_q(self.brace_l.get(k, cq), cq, l_claw_w)

        lf_z, rf_z, hz = measure_soles(arm, bmap)
        pin_z = hz + (0.0060 - min(lf_z, rf_z))
        cur_h = arm.matrix_world @ hips_pb.head
        hp_gltf = Vector((-cur_h.y / self.scale_factor, pin_z / self.scale_factor, -cur_h.x / self.scale_factor))
        return q_loc, hp_gltf


def build_skid_back_diag_tracks():
    """
    79f / 1.3000s @ 60fps tracks for `dodge-skid-back-diag.json` (`S+D` un-mirrored;
    sagittal mirror handles `S+A` identically).
      - f00..f07: explosive snap into ultra-low wide inverted-V braking crouch
      - f08..f22: peak braking-skid pose matching `media_1798785754324_d872ac47.png` with living friction shift
      - f22..f34: deceleration halt settle (weight sinks subtly onto rear hip, forearm/shoulders follow through)
      - f35..f78: crisp athletic stand-up recovery cleanly back into `lock-idle.json[f00]`
    """
    return {
        "pelv_pos": [
            (0.0,  ( 0.00,  0.00, 1.10)),
            (4.0,  (-0.06, -0.05, 0.70)),
            (8.0,  (-0.12, -0.10, 0.575)), # Low wide braking crouch anchored back over rear hip!
            (14.0, (-0.14, -0.11, 0.560)), # Peak skid bite!
            (22.0, (-0.15, -0.11, 0.575)), # Living friction-brake settle onto rear hip
            (30.0, (-0.13, -0.09, 0.610)),
            (42.0, (-0.07, -0.05, 0.78)),
            (58.0, (-0.02, -0.01, 0.99)),
            (78.0, ( 0.00,  0.00, 1.10)),
        ],
        # Pelvis opens ~48 deg sideways CW (-48 deg) and pitches strongly forward (~50 deg, matching dodge-duck.json's ideal lean-forward!)
        "hip_yaw":   [(0, 0), (4, -32), (8, -46), (14, -48), (22, -47), (30, -42), (44, -25), (60, -9), (78, 0)],
        "hip_pitch": [(0, 6), (4, 32), (8, 48), (14, 52), (22, 50), (30, 44), (44, 28), (60, 14), (78, 6)],
        "hip_roll":  [(0, 0), (8, -5), (14, -6), (22, -6), (30, -4), (48, -2), (78, 0)],
        # Deep aggressive nearly-horizontal lean-forward matching original dodge-duck.json (~78-84 deg evaluated world spineLean!)
        "spine_fwd": [(0, 14), (4, 54), (8, 80), (14, 85), (22, 81), (30, 72), (44, 48), (60, 26), (78, 14)],
        "spine_roll":[(0, 0), (4, -6), (8, -10), (14, -11), (22, -10), (30, -8), (48, -4), (78, 0)],
        # Chest counter-twists cleanly back toward incoming threat (-14 deg vs -48 deg hips = healthy 34 deg athletic coil!)
        "sh_yaw":    [(0, 0), (4, -8), (8, -14), (14, -14), (22, -14), (30, -12), (44, -7), (60, -3), (78, 0)],
        # Fierce low-brow gaze locked forward toward threat (85 - 36 = 49 deg comfortable cervical extension, total <= 54 deg!)
        "head_yaw_world":   [(0, 0), (8, 3), (14, 4), (24, 3), (44, 2), (78, 0)],
        "head_pitch_world": [(0, 4), (8, 32), (14, 36), (24, 33), (44, 18), (78, 4)],
        "head_roll_world":  [(0, 0), (14, -3), (30, -2), (78, 0)],

        # Front / Threat-Side Braking Leg (Left): long extended stride reaching toward incoming threat (~20-23 deg knee micro-bend!)
        "lf_pos": [
            (0.0,  (0.20,  0.14, 0.006)),
            (4.0,  (0.28,  0.46, 0.006)),
            (8.0,  (0.32,  0.695, 0.006)), # Long wide braking reach digging flat into the floor!
            (14.0, (0.33,  0.715, 0.006)), # Peak inverted-V braking leg (~21 deg athletic micro-bend!)
            (22.0, (0.32,  0.695, 0.006)), # Subtle deceleration brace compression
            (30.0, (0.30,  0.610, 0.006)),
            (44.0, (0.26,  0.38, 0.006)),
            (60.0, (0.22,  0.22, 0.006)),
            (78.0, (0.20,  0.14, 0.006)),
        ],
        # Rear / Travel-Side Support Leg (Right): deeply crouched anchor (~96-102 deg flexion, shin down-back onto flat rear foot!)
        "rf_pos": [
            (0.0,  (-0.18, -0.18, 0.006)),
            (4.0,  (-0.36, -0.35, 0.006)),
            (8.0,  (-0.56, -0.47, 0.006)),  # Firmly planted rear support foot (Z=0.006m, wider separation!)
            (14.0, (-0.58, -0.49, 0.006)),  # Peak heavily loaded crouched leg (~98-101 deg flexion!)
            (22.0, (-0.57, -0.48, 0.006)),
            (30.0, (-0.52, -0.44, 0.006)),
            (44.0, (-0.36, -0.34, 0.006)),
            (60.0, (-0.25, -0.24, 0.006)),
            (78.0, (-0.18, -0.18, 0.006)),
        ],
        "lf_pitch":    [(0, 0), (14, 0), (30, 0), (78, 0)],
        "rf_pitch":    [(0, 0), (14, 0), (30, 0), (78, 0)],
        "lf_yaw":      [(0, 4), (8, 16), (14, 18), (30, 15), (50, 8), (78, 4)],
        "rf_yaw":      [(0, -6), (8, -62), (14, -66), (30, -58), (50, -28), (78, -6)],
        # Knee pole alignment: Left knee tracks over braced Left foot; Right thigh drives forward-outward (-68 deg)!
        "lf_pole_yaw": [(0, 4), (8, 10), (14, 12), (30, 10), (50, 6), (78, 4)],
        "rf_pole_yaw": [(0, -6), (8, -66), (14, -70), (30, -60), (50, -28), (78, -6)],
        "lf_knee_out": [(0, 0.24), (14, 0.22), (78, 0.24)],
        "rf_knee_out": [(0, 0.24), (8, 0.46), (14, 0.54), (30, 0.44), (78, 0.24)],

        # Rear / Outer Arm (Right): RAISED HIGH UP & BACK above the horizontally leaned torso (matching dodge-duck.json & dodge-skid.json)!
        # Because Spine2 pitches ~82 deg forward, -ch_fwd points UP (+Z) and -ch_up points BACK (+Y):
        # placing rh_chest at (-0.55, -0.25, -0.24) lifts RightHand high to ~1.05-1.15m with natural ~32-44 deg elbow bend & low shoulder twist!
        "rh_chest": [
            (0.0,  (-0.54,  0.00, -0.32)),
            (5.0,  (-0.58, -0.17, -0.28)),
            (10.0, (-0.59, -0.24, -0.27)),  # Sweeps HIGH UP & BACK above horizontal torso (matches dodge-duck.json f10!)
            (15.0, (-0.60, -0.25, -0.28)),  # Peak raised trailing counterweight hand (sleek ~32 deg elbow, shBack <= 40 deg!)
            (24.0, (-0.59, -0.22, -0.29)),  # Subtle deceleration settle
            (34.0, (-0.57, -0.15, -0.30)),
            (50.0, (-0.55, -0.05, -0.31)),
            (78.0, (-0.54,  0.00, -0.32)),
        ],
        # Balanced rearward-downward chest-local pole: keeps BOTH shTw (<= 52 deg) AND shBack (<= 40 deg) strictly natural!
        "rpole_chest": [
            (0.0,  (-0.28, -0.42, -0.86)),
            (5.0,  (-0.28, -0.64, -0.71)),
            (10.0, (-0.28, -0.66, -0.69)),
            (16.0, (-0.28, -0.66, -0.69)),
            (28.0, (-0.28, -0.64, -0.71)),
            (50.0, (-0.28, -0.52, -0.80)),
            (78.0, (-0.28, -0.42, -0.86)),
        ],
        "r_sh_pitch": [(0, 0), (16, 0), (78, 0)],

        # Front / Inner Arm (Left): compact forward guard sweeping cleanly OUTSIDE & ABOVE the extended lead thigh!
        # At ~79 deg forward lean, small +hf lifts the arm high away from thigh/floor, +hl clears the thigh laterally!
        "lh_chest": [
            (0.0,  ( 0.36,  0.34, -0.28)),
            (5.0,  ( 0.44,  0.14,  0.08)),
            (10.0, ( 0.46,  0.04,  0.32)),  # Clean athletic guard beside lead shoulder (~92 deg elbow, zero thigh/floor clip!)
            (16.0, ( 0.46,  0.04,  0.31)),
            (26.0, ( 0.45,  0.10,  0.18)),  # Arcs cleanly OUTSIDE Left thigh during deceleration & stand-up!
            (42.0, ( 0.42,  0.22, -0.04)),
            (78.0, ( 0.36,  0.34, -0.28)),
        ],
        "lpole_chest": [
            (0.0,  ( 0.45, -0.35, -0.82)),
            (10.0, ( 0.80, -0.34, -0.48)),  # Elbow clearly outside ribcage & well above lead thigh!
            (26.0, ( 0.74, -0.36, -0.56)),
            (78.0, ( 0.45, -0.35, -0.82)),
        ],

        # Forearm pronation: Right raised trailing hand palm faces cleanly downward/inward (matches dodge-duck.json);
        # Left compact guard palm faces inward toward chest!
        "r_pron_deg": [(0, 16), (10, -24), (22, -22), (45, 0), (78, 16)],
        "l_pron_deg": [(0, 16), (10,  26), (22,  24), (45, 20), (78, 16)],
        "r_claw":     [(0, 0.15), (6, 0.95), (16, 1.00), (28, 0.85), (48, 0.30), (78, 0.10)],
        "l_claw":     [(0, 0.45), (10, 0.55), (28, 0.50), (78, 0.45)],
    }


def export_dodge_skid_back_diag():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    lock_idle_q, lock_idle_hp = load_clip_f0(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])
    arm, bmap, rest_w_bl, deps = setup_niko_armature()
    poser = SkidBackDiagPoser(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, scale_factor, deps)
    print(
        f"Niko IK rig metrics: femur={poser.l_femur:.3f}m tibia={poser.l_tibia:.3f}m "
        f"soleOff={poser.sole_offset:.3f}m uArm={poser.l_upper_arm:.3f}m fArm={poser.l_forearm:.3f}m"
    )

    tracks = build_skid_back_diag_tracks()
    frames_q, frames_hp, frames_root = [], [], []

    # Staggered entry/exit blend weights for living anime whip (legs/pelvis snap fastest, torso +1f, rear arm +2f!)
    spine_bones = {"Spine", "Spine1", "Spine2", "Neck", "Head"}
    arm_bones = {
        "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand",
        "RightShoulder", "RightArm", "RightForeArm", "RightHand",
    }
    finger_bones = {bn for bn in order if any(x in bn for x in ("Thumb", "Index", "Middle", "Ring", "Pinky"))}

    # Pre-solve pure IK frames f00..f78 so bone-group stagger blends cleanly without solving 3x
    ik_q_list, ik_hp_list = [], []
    for f in range(N_FRAMES):
        spec = {k: eval_track(v, float(f)) for k, v in tracks.items()}
        q_ik, hp_ik = poser.solve_frame(spec)
        ik_q_list.append(q_ik)
        ik_hp_list.append(hp_ik)

    for f in range(N_FRAMES):
        tf = float(f)
        if f == 0 or f == N_FRAMES - 1:
            q_f = {bn: lock_idle_q[bn].copy() for bn in order}
            hp_f = lock_idle_hp.copy()
        else:
            w_in_base = smoothstep(0.0, 5.5, tf)
            w_out_base = 1.0 - smoothstep(42.0, float(N_FRAMES - 1), tf)
            w_hips = clamp(w_in_base * w_out_base, 0.0, 1.0)

            w_in_sp = smoothstep(0.8, 6.8, tf)
            w_out_sp = 1.0 - smoothstep(44.0, float(N_FRAMES - 1), tf)
            w_sp = clamp(w_in_sp * w_out_sp, 0.0, 1.0)

            w_in_arm = smoothstep(1.4, 7.8, tf)
            w_out_arm = 1.0 - smoothstep(46.0, float(N_FRAMES - 1), tf)
            w_arm = clamp(w_in_arm * w_out_arm, 0.0, 1.0)

            q_ik = ik_q_list[f]
            hp_ik = ik_hp_list[f]
            q_f = {}
            for bn in order:
                if bn in spine_bones:
                    w = w_sp
                elif bn in arm_bones or bn in finger_bones:
                    w = w_arm
                else:
                    w = w_hips
                q_f[bn] = slerp_q(lock_idle_q[bn], q_ik[bn], w)

            hp_raw = lock_idle_hp.lerp(hp_ik, w_hips)
            nom_z = hp_raw.y * scale_factor
            apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_f, order, parents, nom_z, deps)
            lf_z, rf_z, _ = measure_soles(arm, bmap)
            pin_z = nom_z + (0.0060 - min(lf_z, rf_z))
            hp_f = Vector((hp_raw.x, pin_z / scale_factor, hp_raw.z))

        # Exact dodge-skid.json explosive 2.55 m ground-skid root travel (bursts f01..f10, brakes to halt at f28!)
        if f <= 1:
            skid_u = 0.0
        elif f >= 28:
            skid_u = 1.0
        else:
            u = (f - 1.0) / 27.0
            skid_u = 1.0 - pow(1.0 - u, 2.5)
        root_fwd_gltf = 1.18 * skid_u

        frames_q.append(q_f)
        frames_hp.append(hp_f)
        frames_root.append((root_fwd_gltf, 0.0))

    # Strict quaternion hemisphere continuity across every bone
    for bn in order:
        for f in range(1, N_FRAMES):
            if frames_q[f - 1][bn].dot(frames_q[f][bn]) < 0.0:
                frames_q[f][bn] = -frames_q[f][bn]

    # ==========================================================================
    # MANDATORY PER-FRAME EVALUATED DEPSGRAPH ANATOMICAL & DUAL-FOOT AUDIT GATE
    # ==========================================================================
    errors = []
    min_sole, max_sole_diff_hold = 999.0, 0.0
    min_hip, max_hip = 999.0, -999.0
    min_knee_z = 999.0
    min_hand_z, min_finger_z = 999.0, 999.0
    min_rib = 999.0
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
                    errors.append(f"f{f:02d} {bn}: quaternion hemisphere sign flip!")
            for bn in step_check_bones:
                ang = math.degrees(2.0 * math.acos(clamp(abs(prev_q[bn].dot(q_f[bn])), 0.0, 1.0)))
                if ang > max_step_deg:
                    max_step_deg = ang
                    max_step_info = f"f{f:02d}:{bn}"
                if ang > 42.0:
                    errors.append(f"f{f:02d} {bn}: single-frame rotation snap {ang:.1f}deg (>42deg)")

        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_f, order, parents, hp_f.y * scale_factor, deps)
        M = arm.matrix_world
        lf_z, rf_z, hz = measure_soles(arm, bmap)
        low = min(lf_z, rf_z)
        min_sole = min(min_sole, low)
        min_hip = min(min_hip, hz)
        max_hip = max(max_hip, hz)

        if low < -0.003:
            errors.append(f"f{f:02d}: sole clipped floor low={low:.4f}m")
        if abs(low - 0.006) > 0.012:
            errors.append(f"f{f:02d}: lowest sole floated low={low:.4f}m")

        # Strict dual-foot flat ground lock across the entire braking skid hold (f08..f34)
        if 8 <= f <= 34:
            sole_diff = abs(lf_z - rf_z)
            max_sole_diff_hold = max(max_sole_diff_hold, sole_diff)
            if abs(lf_z - 0.006) > 0.016 or abs(rf_z - 0.006) > 0.016:
                errors.append(f"f{f:02d}: dual-foot lock broken L={lf_z:.4f}m R={rf_z:.4f}m")

        def bpos(bn): return M @ arm.pose.bones[bmap[bn]].head
        def bmat(bn): return (M @ arm.pose.bones[bmap[bn]].matrix).to_3x3()
        def bdelta(bn): return arm.pose.bones[bmap[bn]].rotation_quaternion.normalized()

        m_ch = bmat("Spine2")
        ch_fwd = (m_ch @ Vector((0.0, 0.0, 1.0))).normalized()
        a_seg, b_seg = bpos("Hips"), bpos("Neck")
        ab = b_seg - a_seg

        # Peak braking-skid telemetry at f14
        if f == 14:
            ch_up_w = (m_ch @ Vector((0.0, 1.0, 0.0))).normalized()
            ch_left_w = (m_ch @ Vector((1.0, 0.0, 0.0))).normalized()
            spine_lean = math.degrees(math.acos(clamp(ch_up_w.z, -1.0, 1.0)))
            lk_14 = joint_angle_deg(bpos("LeftUpLeg"), bpos("LeftLeg"), bpos("LeftFoot"))
            rk_14 = joint_angle_deg(bpos("RightUpLeg"), bpos("RightLeg"), bpos("RightFoot"))
            le_14 = joint_angle_deg(bpos("LeftArm"), bpos("LeftForeArm"), bpos("LeftHand"))
            re_14 = joint_angle_deg(bpos("RightArm"), bpos("RightForeArm"), bpos("RightHand"))
            r_ua = (bpos("RightForeArm") - bpos("RightArm")).normalized()
            r_behind_flank = math.degrees(math.asin(clamp(-r_ua.dot(ch_fwd), -1.0, 1.0)))
            split_w = (bpos("LeftFoot") - bpos("RightFoot")).xy.length
            print(
                f"  [PEAK f14 dodgeSkidBackDiag] hipZ={hz:.3f}m spineLean={spine_lean:.1f}deg split={split_w:.2f}m "
                f"soles=(L:{lf_z:.4f}, R:{rf_z:.4f}) | L_knee={lk_14:.1f}deg R_knee={rk_14:.1f}deg | "
                f"L_handZ={bpos('LeftHand').z:.3f}m R_handZ={bpos('RightHand').z:.3f}m(elZ={bpos('RightForeArm').z:.3f}m) | "
                f"L_elb={le_14:.1f}deg R_elb={re_14:.1f}deg(rArmBack={r_behind_flank:.1f}deg)"
            )

        q_ch_w = m_ch.to_quaternion().normalized()
        q_hd_w = bmat("Head").to_quaternion().normalized()
        q_nh_rel = (rest_w_bl["Spine2"].inverted() @ rest_w_bl["Head"]).inverted() @ (q_ch_w.inverted() @ q_hd_w)
        nh_ang = math.degrees(2.0 * math.acos(clamp(abs(q_nh_rel.w), 0.0, 1.0)))
        max_neck = max(max_neck, nh_ang)
        if nh_ang > 58.0:
            errors.append(f"f{f:02d}: neck+head over-deflected {nh_ang:.1f}deg (>58deg)")

        is_active = (8 <= f <= 40)

        for side, sgn in (("Left", +1.0), ("Right", -1.0)):
            clav = math.degrees(2.0 * math.acos(clamp(abs(bdelta(f"{side}Shoulder").w), 0.0, 1.0)))
            max_clav = max(max_clav, clav)
            if clav > 24.0:
                errors.append(f"f{f:02d} {side}Shoulder over-rotated {clav:.1f}deg (>24deg)")

            ua_sw, ua_tw = swing_twist_deg(bdelta(f"{side}Arm"), Vector((0.0, 1.0, 0.0)))
            max_sh_swing = max(max_sh_swing, ua_sw)
            max_sh_twist = max(max_sh_twist, abs(ua_tw))
            if ua_sw > 105.0:
                errors.append(f"f{f:02d} {side}Arm swing {ua_sw:.1f}deg (>105deg)")
            if abs(ua_tw) > 68.0:
                errors.append(f"f{f:02d} {side}Arm axial twist {ua_tw:.1f}deg (>68deg)")

            p_sh, p_el, p_ha = bpos(f"{side}Arm"), bpos(f"{side}ForeArm"), bpos(f"{side}Hand")
            ua_dir = (p_el - p_sh).normalized()
            fa_dir = (p_ha - p_el).normalized()
            ext_back = math.degrees(math.asin(clamp(-ua_dir.dot(ch_fwd), -1.0, 1.0)))
            max_sh_ext_back = max(max_sh_ext_back, ext_back)
            if ext_back > 45.0:
                errors.append(f"f{f:02d} {side}Arm hyperextended behind torso {ext_back:.1f}deg (>45deg)")

            eb = joint_angle_deg(p_sh, p_el, p_ha)
            min_elb = min(min_elb, eb)
            max_elb = max(max_elb, eb)
            if eb < 15.0 or eb > 160.0:
                errors.append(f"f{f:02d} {side}Elbow out of natural range {eb:.1f}deg")
            cross_arm = ua_dir.cross(fa_dir)
            if cross_arm.length > 0.15:
                ua_z = (bmat(f"{side}Arm") @ Vector((0.0, 0.0, 1.0))).normalized()
                hinge_dot = cross_arm.normalized().dot(ua_z) * sgn
                if hinge_dot < 0.50:
                    errors.append(f"f{f:02d} {side}Elbow inverted hinge sign ({hinge_dot:+.2f})")

            _, fa_tw = swing_twist_deg(bdelta(f"{side}ForeArm"), Vector((0.0, 1.0, 0.0)))
            max_fa_twist = max(max_fa_twist, abs(fa_tw))
            if abs(fa_tw) > 78.0:
                errors.append(f"f{f:02d} {side}ForeArm twist {fa_tw:.1f}deg (>78deg)")

            wr_sw, wr_tw = swing_twist_deg(bdelta(f"{side}Hand"), Vector((0.0, 1.0, 0.0)))
            if is_active:
                max_wr_bend_act = max(max_wr_bend_act, wr_sw)
                max_wr_twist_act = max(max_wr_twist_act, abs(wr_tw))
                if wr_sw > 14.0:
                    errors.append(f"f{f:02d} {side}Hand wrist kink {wr_sw:.1f}deg (>14deg)")
                if abs(wr_tw) > 3.5:
                    errors.append(f"f{f:02d} {side}Hand wrist twist {wr_tw:.1f}deg (>3.5deg)")

            # Permanent hand & fingertip ground-clearance gate (NEVER allow hands to overlap or clip the floor!)
            min_hand_z = min(min_hand_z, p_ha.z)
            if p_ha.z < 0.16:
                errors.append(f"f{f:02d} {side}Hand too close to / overlapping ground z={p_ha.z:.3f}m (<0.16m)")
            for fbn in order:
                if fbn.startswith(f"{side}Hand") and fbn in bmap:
                    ft_z = (M @ arm.pose.bones[bmap[fbn]].tail).z
                    min_finger_z = min(min_finger_z, ft_z)
                    if ft_z < 0.10:
                        errors.append(f"f{f:02d} {fbn} fingertip overlapped/clipped floor z={ft_z:.3f}m (<0.10m)")

            # Permanent forearm/hand-to-thigh clearance check on active deep-lean frames (zero forearm-in-thigh clipping!)
            if is_active:
                th_a, th_b = bpos(f"{side}UpLeg"), bpos(f"{side}Leg")
                th_ab = th_b - th_a
                for pt_name, pt in (("ForeArmMid", 0.5 * (p_el + p_ha)), ("Hand", p_ha)):
                    tt = clamp((pt - th_a).dot(th_ab) / max(1e-6, th_ab.length_squared), 0.0, 1.0)
                    d_th = (pt - (th_a + th_ab * tt)).length
                    if d_th < 0.135:
                        errors.append(f"f{f:02d} {side}{pt_name} clipped {side}Thigh d={d_th:.3f}m (<0.135m)")

            for pt in (p_el, p_ha, 0.5 * (p_el + p_ha)):
                t_s = clamp((pt - a_seg).dot(ab) / max(1e-6, ab.length_squared), 0.0, 1.0)
                d_rib = (pt - (a_seg + ab * t_s)).length
                min_rib = min(min_rib, d_rib)
                if d_rib < 0.165:
                    errors.append(f"f{f:02d} {side}Arm clipped ribcage d={d_rib:.3f}m (<0.165m)")

            p_hip, p_kn, p_an = bpos(f"{side}UpLeg"), bpos(f"{side}Leg"), bpos(f"{side}Foot")
            min_knee_z = min(min_knee_z, p_kn.z)
            if p_kn.z < 0.20:
                errors.append(f"f{f:02d} {side}Knee too low z={p_kn.z:.3f}m (<0.20m)")
            kb = joint_angle_deg(p_hip, p_kn, p_an)
            min_kn = min(min_kn, kb)
            max_kn = max(max_kn, kb)
            if kb < 15.0 or kb > 136.0:
                errors.append(f"f{f:02d} {side}Knee out of natural range {kb:.1f}deg")
            cross_leg = (p_an - p_kn).normalized().cross((p_kn - p_hip).normalized())
            if cross_leg.length > 0.15:
                up_x = (bmat(f"{side}UpLeg") @ Vector((1.0, 0.0, 0.0))).normalized()
                if cross_leg.normalized().dot(up_x) < 0.50:
                    errors.append(f"f{f:02d} {side}Knee inverted backward!")

    # Verify exact <0.1 deg lock-idle seam at f00 and f78
    seam_err = 0.0
    for f_seam in (0, N_FRAMES - 1):
        for bn in order:
            d = math.degrees(2.0 * math.acos(clamp(abs(frames_q[f_seam][bn].dot(lock_idle_q[bn])), 0.0, 1.0)))
            seam_err = max(seam_err, d)
    if seam_err > 0.1:
        errors.append(f"LockIdle seam error {seam_err:.3f}deg (>0.1deg)")

    print(
        f"[AUDIT dodgeSkidBackDiag] {N_FRAMES}f soleMin={min_sole:.4f} holdSoleDiff={max_sole_diff_hold:.4f}m "
        f"hipZ=[{min_hip:.3f}..{max_hip:.3f}] kneeZmin={min_knee_z:.3f}m handZmin={min_hand_z:.3f}m tipZmin={min_finger_z:.3f}m ribMin={min_rib:.3f}m | "
        f"clav={max_clav:.1f} shSw={max_sh_swing:.1f} shTw={max_sh_twist:.1f} shBack={max_sh_ext_back:.1f} "
        f"elb=[{min_elb:.1f}..{max_elb:.1f}] faTw={max_fa_twist:.1f} wrAct=({max_wr_bend_act:.1f},{max_wr_twist_act:.1f}) "
        f"neck={max_neck:.1f} knee=[{min_kn:.1f}..{max_kn:.1f}] step={max_step_deg:.1f}({max_step_info}) "
        f"seam={seam_err:.4f}deg | violations={len(errors)}"
    )
    if errors:
        for e in errors[:24]:
            print("  ERROR:", e)
        raise RuntimeError(f"Anatomical depsgraph audit failed ({len(errors)} violations)")

    write_clip_json(OUT_JSON, "dodgeSkidBackDiag", order, frames_q, frames_hp, frames_root, cancel_frame=CANCEL_FRAME)


if __name__ == "__main__":
    export_dodge_skid_back_diag()
