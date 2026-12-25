r"""
Generates bespoke, full-body, stylized anime combat animations for `CombatDummy_XBot`
(Mixamo 65-bone Humanoid rig) with real whole-body weight, pelvis-driven center-of-gravity
shifts, grounded analytical 2-bone Foot IK (Z = 0.000 m plants), staggered hip -> torso ->
shoulder -> arm kinetic overlap, clavicle-assisted 2-bone Arm IK, and pose-to-pose anime
timing curves (fast snap into held wind-up -> razor-fast whip -> locked hero follow-through).

Outputs (Unity Humanoid animation FBXs on CombatDummy_XBot's exact 65-bone skeleton):
  Assets/Characters/CombatDummy/Animations/Clips/
    - Npc_Stance_1H_Guard.fbx        (60f 1.00s looping 1H combat guard)
    - Npc_Stance_2H_Guard.fbx        (60f 1.00s looping 2H greatsword guard)
    - Npc_Stance_DW_Guard.fbx        (60f 1.00s looping Dual-Wield crouch guard)
    - Npc_1H_AnimeInwardSlash.fbx    (78f 1.30s flagship anime inward-to-outward horizontal cleave)
    - Npc_DeflectedRecoil.fbx        (54f 0.90s Sekiro deflected attacker recoil)

Optional visual verification renders (3 rows: Gameplay 45.71 deg ORTHO + Front + Level Side):
  --render-dir <folder>

Run from repo root:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/generate-combat-dummy-attacks.py -- --only Npc_1H_AnimeInwardSlash --render-dir <scratch_dir>
"""

import math
import os
import sys
import bpy
import mathutils
from mathutils import Vector, Matrix, Quaternion, Euler

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
XBOT_FBX = os.path.join(REPO_ROOT, "Assets", "Characters", "CombatDummy", "Models", "CombatDummy_XBot.fbx")
CLEAVER_FBX = os.path.join(REPO_ROOT, "Assets", "Weapons", "Models", "RunedCleaverSword.fbx")
XIPHOS_FBX = os.path.join(REPO_ROOT, "Assets", "Weapons", "Models", "XiphosSword.fbx")
OUT_CLIPS_DIR = os.path.join(REPO_ROOT, "Assets", "Characters", "CombatDummy", "Animations", "Clips")

FPS = 60
ANKLE_HEIGHT = 0.088
THIGH_LEN = 0.444
SHIN_LEN = 0.445
UPPER_ARM_LEN = 0.278
FOREARM_LEN = 0.283
SECONDARY_GRIP_OFFSET = 0.130  # Left hand sits 13 cm below right hand along sword hilt


# ---------------------------------------------------------------------------
# Intuitive Character-Space Helpers (Character Right=+R, Forward=+F, Up=+U)
# In Blender CombatDummy_XBot rest space: Right = -X, Forward = -Y, Up = +Z
# ---------------------------------------------------------------------------
def cvec(right, fwd, up):
    return Vector((-right, -fwd, up))


def crot(yaw_right_deg=0.0, pitch_fwd_deg=0.0, roll_right_deg=0.0):
    """Character-space rotation matrix: +yaw turns toward right, +pitch leans forward, +roll tilts right."""
    rz = Matrix.Rotation(math.radians(-yaw_right_deg), 3, "Z")
    rx = Matrix.Rotation(math.radians(pitch_fwd_deg), 3, "X")
    ry = Matrix.Rotation(math.radians(-roll_right_deg), 3, "Y")
    return rz @ rx @ ry


def rot_about_z_right(yaw_right_deg):
    return Matrix.Rotation(math.radians(-yaw_right_deg), 3, "Z")


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def lerp(a, b, t):
    return a + (b - a) * t


def lerp_vec(a, b, t):
    return a.lerp(b, t)


def cubic_bezier(x1, y1, x2, y2, x):
    """Exact CSS/anime cubic-bezier(x1, y1, x2, y2) evaluator (joker_ace pose-to-pose timing)."""
    x = clamp(x, 0.0, 1.0)
    if x <= 0.0:
        return 0.0
    if x >= 1.0:
        return 1.0
    # Newton-Raphson with bisection fallback for parameter u where Bx(u) == x
    u = x
    lo, hi = 0.0, 1.0
    for _ in range(10):
        iu = 1.0 - u
        bx = 3.0 * iu * iu * u * x1 + 3.0 * iu * u * u * x2 + u * u * u
        err = bx - x
        if abs(err) < 1e-6:
            break
        if err < 0.0:
            lo = u
        else:
            hi = u
        dbx = 3.0 * iu * iu * x1 + 6.0 * iu * u * (x2 - x1) + 3.0 * u * u * (1.0 - x2)
        if abs(dbx) > 1e-5:
            cand = u - err / dbx
            u = cand if lo < cand < hi else 0.5 * (lo + hi)
        else:
            u = 0.5 * (lo + hi)
    iu = 1.0 - u
    return 3.0 * iu * iu * u * y1 + 3.0 * iu * u * u * y2 + u * u * u


def ease_curve(t, mode="smooth"):
    t = clamp(t, 0.0, 1.0)
    if mode == "linear":
        return t
    if mode == "smooth":
        return t * t * (3.0 - 2.0 * t)
    if mode == "smoother":
        return t * t * t * (t * (t * 6.0 - 15.0) + 10.0)
    if mode == "snap_out":
        # Fast anime snap INTO held wind-up / clean arrival lock (joker_ace snapOut)
        return cubic_bezier(0.10, 0.88, 0.24, 1.00, t)
    if mode == "snap_in":
        # Heavy compressed coil tension, violent late launch (joker_ace snapIn)
        return cubic_bezier(0.68, 0.00, 0.90, 0.16, t)
    if mode == "anime_whip":
        # Explosive razor-fast anime strike snap across the arc (joker_ace whip)
        return cubic_bezier(0.14, 0.00, 0.18, 1.00, t)
    if mode == "sharp_lock":
        # Ultra-snappy arrival into slammed-lock finish silhouette (joker_ace sharp)
        return cubic_bezier(0.08, 0.92, 0.20, 1.00, t)
    if mode == "heavy_in":
        return t * t * t
    if mode == "heavy_out":
        u = 1.0 - t
        return 1.0 - u * u * u
    if mode == "whip":
        if t < 0.22:
            s = t / 0.22
            return 0.08 * s * s
        u = (t - 0.22) / 0.78
        return 0.08 + 0.92 * (1.0 - (1.0 - u) ** 3.2)
    if mode == "overshoot":
        u = 1.0 - t
        return 1.0 - (u * u * u) * math.cos(t * math.pi * 1.15)
    if mode == "hold_breath":
        return 0.5 - 0.5 * math.cos(t * math.pi)
    return t * t * (3.0 - 2.0 * t)


def ortho_basis_from_y_z(y_dir, z_hint):
    """Builds a right-handed 3x3 rotation matrix whose col 1 = y_dir and col 2 aligns with z_hint."""
    y = y_dir.normalized()
    z = z_hint - y * z_hint.dot(y)
    if z.length < 1e-5:
        fallback = Vector((1.0, 0.0, 0.0)) if abs(y.x) < 0.9 else Vector((0.0, 1.0, 0.0))
        z = fallback - y * fallback.dot(y)
    z.normalize()
    x = y.cross(z).normalized()
    z = x.cross(y).normalized()
    return Matrix((
        (x.x, y.x, z.x),
        (x.y, y.y, z.y),
        (x.z, y.z, z.z),
    ))


def rot_between(v_from, v_to):
    a = v_from.normalized()
    b = v_to.normalized()
    dot = clamp(a.dot(b), -1.0, 1.0)
    if dot > 0.99999:
        return Matrix.Identity(3)
    if dot < -0.99999:
        axis = Vector((1.0, 0.0, 0.0)) if abs(a.x) < 0.9 else Vector((0.0, 1.0, 0.0))
        axis = a.cross(axis).normalized()
        return Matrix.Rotation(math.pi, 3, axis)
    axis = a.cross(b).normalized()
    angle = math.acos(dot)
    return Matrix.Rotation(angle, 3, axis)


# ---------------------------------------------------------------------------
# Analytical 2-Bone IK Solver (Legs & Arms)
# ---------------------------------------------------------------------------
def solve_two_bone_ik(root_pos, target_pos, l1, l2, pole_dir):
    """
    Returns (mid_pos, end_pos) for a 2-bone chain starting at root_pos reaching toward target_pos,
    bending smoothly toward pole_dir without ever hyperextending or flipping backward.
    """
    to_t = target_pos - root_pos
    dist = to_t.length
    min_d = max(0.08, abs(l1 - l2) + 0.03)
    max_d = (l1 + l2) * 0.994
    clamped_d = clamp(dist, min_d, max_d)

    dir_n = to_t.normalized() if dist > 1e-5 else Vector((0.0, -1.0, 0.0))
    end_pos = root_pos + dir_n * clamped_d

    cos_a = clamp((l1 * l1 + clamped_d * clamped_d - l2 * l2) / (2.0 * l1 * clamped_d), -1.0, 1.0)
    sin_a = math.sqrt(max(0.0, 1.0 - cos_a * cos_a))

    bend_axis = pole_dir - dir_n * pole_dir.dot(dir_n)
    if bend_axis.length < 1e-5:
        bend_axis = Vector((0.0, -1.0, 0.0)) - dir_n * dir_n.dot(Vector((0.0, -1.0, 0.0)))
        if bend_axis.length < 1e-5:
            bend_axis = Vector((1.0, 0.0, 0.0))
    bend_axis.normalize()

    mid_pos = root_pos + dir_n * (l1 * cos_a) + bend_axis * (l1 * sin_a)
    return mid_pos, end_pos


# ---------------------------------------------------------------------------
# X Bot Rig Wrapper (Exact Rest Measurements + Pose Application + Weapon Preview)
# ---------------------------------------------------------------------------
class XBotRigSolver:
    def __init__(self, arm):
        self.arm = arm
        self.bones = arm.data.bones
        self.pbones = arm.pose.bones

        self.rest_mat = {b.name: b.matrix_local.to_3x3().copy() for b in self.bones}
        self.rest_head = {b.name: b.head_local.copy() for b in self.bones}
        self.rest_tail = {b.name: b.tail_local.copy() for b in self.bones}
        self.rest_dir = {b.name: (b.tail_local - b.head_local).normalized() for b in self.bones}
        self.rest_len = {b.name: (b.tail_local - b.head_local).length for b in self.bones}

        self.hand_grip_basis = {}
        self.hand_grip_local_pos = {}
        self.hand_finger_axes = {}
        for side in ("Right", "Left"):
            self._compute_hand_grip_rest(side)

        self.prev_quats = {}

    def _compute_hand_grip_rest(self, side):
        h_name = f"mixamorig:{side}Hand"
        h = self.bones[h_name]
        i1 = self.bones[f"mixamorig:{side}HandIndex1"]
        m1 = self.bones[f"mixamorig:{side}HandMiddle1"]
        p1 = self.bones[f"mixamorig:{side}HandPinky1"]
        t1 = self.bones[f"mixamorig:{side}HandThumb1"]

        kn = (i1.head_local - p1.head_local).normalized()
        fg = m1.head_local - h.head_local
        fg = (fg - kn * fg.dot(kn)).normalized()
        pm = kn.cross(fg).normalized()
        if (t1.head_local - h.head_local).dot(pm) < 0.0:
            pm = -pm

        dip = math.radians(35.0)
        blade = (kn * math.cos(dip) + fg * math.sin(dip)).normalized()
        palm = (pm - blade * pm.dot(blade)).normalized()
        edge = palm.cross(blade).normalized()
        palm = blade.cross(edge).normalized()

        self.hand_grip_basis[side] = Matrix((
            (edge.x, blade.x, palm.x),
            (edge.y, blade.y, palm.y),
            (edge.z, blade.z, palm.z),
        ))
        mid_off = m1.head_local - h.head_local
        self.hand_grip_local_pos[side] = mid_off * 0.72 + pm * 0.028

        curl_axis = fg.cross(pm).normalized()
        thumb_across = (-kn).normalized()
        thumb_target = (pm * 0.65 + thumb_across * 0.75).normalized()
        thumb_axis = fg.cross(thumb_target).normalized()
        self.hand_finger_axes[side] = (curl_axis, thumb_axis)

    def reset_continuity(self):
        self.prev_quats.clear()

    def set_bone_world_rot(self, bone_name, target_world_rot3, parent_world_mats):
        pb = self.pbones[bone_name]
        b = self.bones[bone_name]
        parent = b.parent

        if parent is not None:
            p_world = parent_world_mats[parent.name]
            p_rest = self.rest_mat[parent.name]
            base_rot = p_world @ p_rest.transposed() @ self.rest_mat[bone_name]
        else:
            base_rot = self.rest_mat[bone_name]

        pose_rot = base_rot.transposed() @ target_world_rot3
        q = pose_rot.to_quaternion().normalized()

        prev = self.prev_quats.get(bone_name)
        if prev is not None and q.dot(prev) < 0.0:
            q = -q
        self.prev_quats[bone_name] = q.copy()

        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = q
        parent_world_mats[bone_name] = target_world_rot3.copy()

    def set_bone_world_dir(self, bone_name, desired_dir, twist_ref_world_axis, twist_ref_rest_axis, parent_world_mats):
        r_dir = self.rest_dir[bone_name]
        d_new = desired_dir.normalized()

        m_rest = ortho_basis_from_y_z(r_dir, twist_ref_rest_axis)
        m_targ = ortho_basis_from_y_z(d_new, twist_ref_world_axis)
        delta_world = m_targ @ m_rest.transposed()
        target_world = delta_world @ self.rest_mat[bone_name]
        self.set_bone_world_rot(bone_name, target_world, parent_world_mats)
        return target_world

    def apply_finger_grip(self, side, curl_weight, parent_world_mats):
        curl_axis_rest, thumb_axis_rest = self.hand_finger_axes[side]
        hand_name = f"mixamorig:{side}Hand"
        hand_delta = parent_world_mats[hand_name] @ self.rest_mat[hand_name].transposed()

        t_axis = (hand_delta @ thumb_axis_rest).normalized()
        t_angles = (28.0, 34.0, 26.0)
        for idx, deg in enumerate(t_angles, start=1):
            bname = f"mixamorig:{side}HandThumb{idx}"
            if bname not in self.pbones:
                continue
            p_name = self.bones[bname].parent.name
            p_delta = parent_world_mats[p_name] @ self.rest_mat[p_name].transposed()
            cur_world = p_delta @ self.rest_mat[bname]
            rot_w = Matrix.Rotation(math.radians(deg * curl_weight), 3, t_axis) @ cur_world
            self.set_bone_world_rot(bname, rot_w, parent_world_mats)

        c_axis = (hand_delta @ curl_axis_rest).normalized()
        finger_names = ("Index", "Middle", "Ring", "Pinky")
        base_angles = (64.0, 76.0, 48.0)
        for fi, fname in enumerate(finger_names):
            boost = 1.0 + fi * 0.05
            for idx, deg in enumerate(base_angles, start=1):
                bname = f"mixamorig:{side}Hand{fname}{idx}"
                if bname not in self.pbones:
                    continue
                p_name = self.bones[bname].parent.name
                p_delta = parent_world_mats[p_name] @ self.rest_mat[p_name].transposed()
                cur_world = p_delta @ self.rest_mat[bname]
                rot_w = Matrix.Rotation(math.radians(deg * boost * curl_weight), 3, c_axis) @ cur_world
                self.set_bone_world_rot(bname, rot_w, parent_world_mats)

    def apply_pose_state(self, state):
        w_mats = {}
        w_pos = {}

        # 1. HIPS
        hips_name = "mixamorig:Hips"
        hips_target_world = cvec(*state["hips_pos"])
        hips_delta_rot = crot(*state["hips_rot"])
        hips_world_rot = hips_delta_rot @ self.rest_mat[hips_name]

        pb_hips = self.pbones[hips_name]
        world_loc_delta = hips_target_world - self.rest_head[hips_name]
        pb_hips.location = self.rest_mat[hips_name].transposed() @ world_loc_delta
        self.set_bone_world_rot(hips_name, hips_world_rot, w_mats)
        w_pos[hips_name] = hips_target_world

        def child_head(bname):
            p = self.bones[bname].parent.name
            p_delta = w_mats[p] @ self.rest_mat[p].transposed()
            rel = self.rest_head[bname] - self.rest_head[p]
            return w_pos[p] + p_delta @ rel

        # 2. SPINE -> SPINE1 -> SPINE2 -> NECK -> HEAD
        sy, sp, sr = state["spine_rot"]
        spine_chain = [
            ("mixamorig:Spine", 0.30),
            ("mixamorig:Spine1", 0.35),
            ("mixamorig:Spine2", 0.35),
        ]
        accum_rot = hips_delta_rot
        for bname, frac in spine_chain:
            w_pos[bname] = child_head(bname)
            seg_rot = crot(sy * frac, sp * frac, sr * frac)
            accum_rot = accum_rot @ seg_rot
            self.set_bone_world_rot(bname, accum_rot @ self.rest_mat[bname], w_mats)

        torso_yaw_deg = state["hips_rot"][0] + sy
        torso_pitch_deg = state["hips_rot"][1] + sp
        torso_roll_deg = state["hips_rot"][2] + sr

        desired_head_yaw = state.get("head_look_yaw", 0.0)
        desired_head_pitch = state.get("head_pitch", 4.0)
        dyaw = ((desired_head_yaw - torso_yaw_deg + 180.0) % 360.0) - 180.0
        dyaw = clamp(dyaw, -68.0, 68.0)
        dpitch = clamp(desired_head_pitch - torso_pitch_deg * 0.65, -35.0, 35.0)
        droll = clamp(-torso_roll_deg * 0.55, -24.0, 24.0)

        head_accum = accum_rot
        for bname, frac in (("mixamorig:Neck", 0.38), ("mixamorig:Head", 0.62)):
            w_pos[bname] = child_head(bname)
            head_accum = head_accum @ crot(dyaw * frac, dpitch * frac, droll * frac)
            self.set_bone_world_rot(bname, head_accum @ self.rest_mat[bname], w_mats)

        # 3. GROUNDED ANALYTICAL 2-BONE LEG IK
        for side, prefix in (("Right", "rf"), ("Left", "lf")):
            up_name = f"mixamorig:{side}UpLeg"
            lo_name = f"mixamorig:{side}Leg"
            ft_name = f"mixamorig:{side}Foot"
            tb_name = f"mixamorig:{side}ToeBase"

            hip_pt = child_head(up_name)
            w_pos[up_name] = hip_pt

            f_r, f_f, f_lift = state[f"{prefix}_pos"]
            f_yaw = state.get(f"{prefix}_yaw", 0.0)
            f_heel = state.get(f"{prefix}_heel_lift", 0.0)

            ankle_z = ANKLE_HEIGHT + max(0.0, f_lift) + math.sin(math.radians(max(0.0, f_heel))) * 0.095
            ankle_target = cvec(f_r, f_f, ankle_z)

            out_flare = 10.0 if side == "Right" else -10.0
            knee_pole = rot_about_z_right(f_yaw + out_flare) @ cvec(0.0, 1.0, 0.0)

            knee_pt, ankle_pt = solve_two_bone_ik(
                hip_pt, ankle_target, self.rest_len[up_name], self.rest_len[lo_name], knee_pole
            )

            thigh_dir = (knee_pt - hip_pt).normalized()
            shin_dir = (ankle_pt - knee_pt).normalized()

            rest_fwd = Vector((0.0, -1.0, 0.0))
            self.set_bone_world_dir(up_name, thigh_dir, knee_pole, rest_fwd, w_mats)
            w_pos[lo_name] = knee_pt
            self.set_bone_world_dir(lo_name, shin_dir, knee_pole, rest_fwd, w_mats)

            w_pos[ft_name] = ankle_pt
            foot_rot_delta = rot_about_z_right(f_yaw) @ Matrix.Rotation(math.radians(-f_heel), 3, "X")
            self.set_bone_world_rot(ft_name, foot_rot_delta @ self.rest_mat[ft_name], w_mats)

            w_pos[tb_name] = child_head(tb_name)
            toe_rot_delta = rot_about_z_right(f_yaw) @ Matrix.Rotation(math.radians(min(0.0, -f_heel * 0.15)), 3, "X")
            self.set_bone_world_rot(tb_name, toe_rot_delta @ self.rest_mat[tb_name], w_mats)

        # 4. CLAVICLE-ASSISTED ANALYTICAL 2-BONE ARM IK + ANATOMICAL WEAPON HAND SOLVER
        r_blade_dir_w = cvec(*state["r_blade_dir"]).normalized()
        r_palm_dir_w = cvec(*state["r_blade_palm"]).normalized()
        r_hand_target_w = cvec(*state["r_hand_pos"])
        r_pole_w = cvec(*state["r_elbow_pole"]).normalized()

        r_grip_world = self._solve_arm_and_hand(
            side="Right",
            hand_grip_target_w=r_hand_target_w,
            blade_dir_w=r_blade_dir_w,
            palm_dir_w=r_palm_dir_w,
            elbow_pole_w=r_pole_w,
            grip_curl=state.get("r_grip_curl", 0.92),
            w_mats=w_mats,
            w_pos=w_pos,
            child_head_fn=child_head,
        )

        if state.get("two_handed", False):
            sec_grip_w = r_grip_world - r_blade_dir_w * SECONDARY_GRIP_OFFSET
            l_pole_w = cvec(*state.get("l_elbow_pole", (-0.65, -0.35, -0.55))).normalized()
            self._solve_arm_and_hand(
                side="Left",
                hand_grip_target_w=sec_grip_w,
                blade_dir_w=r_blade_dir_w,
                palm_dir_w=r_palm_dir_w,
                elbow_pole_w=l_pole_w,
                grip_curl=0.94,
                w_mats=w_mats,
                w_pos=w_pos,
                child_head_fn=child_head,
            )
        else:
            l_hand_target_w = cvec(*state["l_hand_pos"])
            l_blade_dir_w = cvec(*state["l_blade_dir"]).normalized()
            l_palm_dir_w = cvec(*state["l_blade_palm"]).normalized()
            l_pole_w = cvec(*state["l_elbow_pole"]).normalized()
            self._solve_arm_and_hand(
                side="Left",
                hand_grip_target_w=l_hand_target_w,
                blade_dir_w=l_blade_dir_w,
                palm_dir_w=l_palm_dir_w,
                elbow_pole_w=l_pole_w,
                grip_curl=state.get("l_grip_curl", 0.88),
                w_mats=w_mats,
                w_pos=w_pos,
                child_head_fn=child_head,
            )

    def _solve_arm_and_hand(
        self, side, hand_grip_target_w, blade_dir_w, palm_dir_w, elbow_pole_w, grip_curl, w_mats, w_pos, child_head_fn
    ):
        sh_name = f"mixamorig:{side}Shoulder"
        up_name = f"mixamorig:{side}Arm"
        lo_name = f"mixamorig:{side}ForeArm"
        ha_name = f"mixamorig:{side}Hand"

        w_pos[sh_name] = child_head_fn(sh_name)
        p_name = self.bones[sh_name].parent.name
        p_delta = w_mats[p_name] @ self.rest_mat[p_name].transposed()
        sh_default_dir = (p_delta @ self.rest_dir[sh_name]).normalized()
        to_hand = (hand_grip_target_w - w_pos[sh_name])
        if to_hand.length > 1e-4:
            to_hand_n = to_hand.normalized()
            clav_rot = rot_between(sh_default_dir, to_hand_n)
            clav_axis, clav_ang = clav_rot.to_quaternion().to_axis_angle()
            clav_ang = clamp(clav_ang * 0.28, -math.radians(24.0), math.radians(24.0))
            sh_world = Matrix.Rotation(clav_ang, 3, clav_axis) @ p_delta @ self.rest_mat[sh_name]
        else:
            sh_world = p_delta @ self.rest_mat[sh_name]
        self.set_bone_world_rot(sh_name, sh_world, w_mats)

        b_dir = blade_dir_w.normalized()
        p_dir = palm_dir_w - b_dir * palm_dir_w.dot(b_dir)
        if p_dir.length < 1e-5:
            fallback = Vector((0.0, 0.0, -1.0)) if abs(b_dir.z) < 0.9 else Vector((0.0, -1.0, 0.0))
            p_dir = fallback - b_dir * fallback.dot(b_dir)
        p_dir.normalize()
        e_dir = p_dir.cross(b_dir).normalized()
        p_dir = b_dir.cross(e_dir).normalized()

        m_target_grip = Matrix((
            (e_dir.x, b_dir.x, p_dir.x),
            (e_dir.y, b_dir.y, p_dir.y),
            (e_dir.z, b_dir.z, p_dir.z),
        ))
        m_rest_grip = self.hand_grip_basis[side]
        hand_delta = m_target_grip @ m_rest_grip.transposed()
        hand_world_rot = hand_delta @ self.rest_mat[ha_name]

        grip_offset_world = hand_delta @ self.hand_grip_local_pos[side]
        wrist_target_w = hand_grip_target_w - grip_offset_world

        shoulder_pt = child_head_fn(up_name)
        w_pos[up_name] = shoulder_pt
        elbow_pt, wrist_pt = solve_two_bone_ik(
            shoulder_pt, wrist_target_w, self.rest_len[up_name], self.rest_len[lo_name], elbow_pole_w
        )

        upper_dir = (elbow_pt - shoulder_pt).normalized()
        fore_dir = (wrist_pt - elbow_pt).normalized()

        rest_elbow_back = Vector((0.0, 1.0, 0.0))
        self.set_bone_world_dir(up_name, upper_dir, elbow_pole_w, rest_elbow_back, w_mats)
        w_pos[lo_name] = elbow_pt
        self.set_bone_world_dir(lo_name, fore_dir, elbow_pole_w, rest_elbow_back, w_mats)

        w_pos[ha_name] = wrist_pt
        self.set_bone_world_rot(ha_name, hand_world_rot, w_mats)
        self.apply_finger_grip(side, grip_curl, w_mats)

        return wrist_pt + grip_offset_world


# ---------------------------------------------------------------------------
# Keyframe Track Interpolation (With Staggered Kinetic Overlap!)
# ---------------------------------------------------------------------------
def sample_track(keyframes, frame):
    if frame <= keyframes[0][0]:
        return keyframes[0][1]
    if frame >= keyframes[-1][0]:
        return keyframes[-1][1]

    for i in range(len(keyframes) - 1):
        f0, v0, _ = keyframes[i]
        f1, v1, mode = keyframes[i + 1]
        if f0 <= frame <= f1:
            span = max(1e-5, float(f1 - f0))
            u = ease_curve((frame - f0) / span, mode)
            if isinstance(v0, (tuple, list)):
                return tuple(lerp(a, b, u) for a, b in zip(v0, v1))
            return lerp(v0, v1, u)
    return keyframes[-1][1]


def sample_pose_tracks(tracks, frame):
    state = {}
    for k, val in tracks.items():
        if isinstance(val, list):
            state[k] = sample_track(val, frame)
        else:
            state[k] = val
    return state


# ---------------------------------------------------------------------------
# Reusable Base Guard Poses (Seamless Handoff Anchors for Every Weapon Style!)
# ---------------------------------------------------------------------------
def guard_1h():
    return {
        "hips_pos": (0.02, 0.00, 0.96),
        "hips_rot": (22.0, 9.0, 0.0),
        "spine_rot": (16.0, 7.0, 2.0),
        "head_look_yaw": 0.0,
        "head_pitch": 4.0,
        "rf_pos": (0.20, -0.22, 0.0),
        "rf_yaw": 34.0,
        "rf_heel_lift": 0.0,
        "lf_pos": (-0.17, 0.24, 0.0),
        "lf_yaw": -10.0,
        "lf_heel_lift": 0.0,
        "r_hand_pos": (0.30, 0.24, 1.08),
        "r_blade_dir": (-0.28, 0.72, 0.64),
        "r_blade_palm": (-0.65, -0.45, 0.60),
        "r_elbow_pole": (0.70, -0.55, -0.45),
        "r_grip_curl": 0.94,
        "two_handed": False,
        "l_hand_pos": (-0.18, 0.30, 1.18),
        "l_blade_dir": (0.35, 0.65, 0.65),
        "l_blade_palm": (0.75, -0.35, -0.50),
        "l_elbow_pole": (-0.75, -0.40, -0.55),
        "l_grip_curl": 0.88,
    }


def guard_2h():
    return {
        "hips_pos": (0.03, 0.00, 0.93),
        "hips_rot": (26.0, 11.0, 0.0),
        "spine_rot": (18.0, 8.0, 2.0),
        "head_look_yaw": 0.0,
        "head_pitch": 5.0,
        "rf_pos": (0.23, -0.25, 0.0),
        "rf_yaw": 38.0,
        "rf_heel_lift": 0.0,
        "lf_pos": (-0.19, 0.26, 0.0),
        "lf_yaw": -8.0,
        "lf_heel_lift": 0.0,
        "r_hand_pos": (0.14, 0.30, 1.10),
        "r_blade_dir": (-0.42, 0.56, 0.71),
        "r_blade_palm": (-0.62, -0.55, 0.52),
        "r_elbow_pole": (0.72, -0.48, -0.50),
        "r_grip_curl": 0.95,
        "two_handed": True,
        "l_elbow_pole": (-0.76, -0.36, -0.54),
    }


def guard_dw():
    return {
        "hips_pos": (0.00, 0.02, 0.90),
        "hips_rot": (16.0, 14.0, 0.0),
        "spine_rot": (14.0, 10.0, 0.0),
        "head_look_yaw": 0.0,
        "head_pitch": 4.0,
        "rf_pos": (0.24, -0.24, 0.0),
        "rf_yaw": 32.0,
        "rf_heel_lift": 0.0,
        "lf_pos": (-0.23, 0.25, 0.0),
        "lf_yaw": -16.0,
        "lf_heel_lift": 0.0,
        "r_hand_pos": (0.36, -0.02, 1.16),
        "r_blade_dir": (0.35, -0.55, 0.76),
        "r_blade_palm": (-0.75, 0.45, 0.40),
        "r_elbow_pole": (0.65, -0.60, -0.45),
        "r_grip_curl": 0.94,
        "two_handed": False,
        "l_hand_pos": (-0.26, 0.36, 0.98),
        "l_blade_dir": (-0.22, 0.90, 0.36),
        "l_blade_palm": (0.80, 0.15, -0.55),
        "l_elbow_pole": (-0.75, -0.45, -0.48),
        "l_grip_curl": 0.94,
    }


def build_breathing_stance(base_pose, breath_amp=0.024, sway_r=0.014):
    def mod(scale):
        p = dict(base_pose)
        hr, hf, hz = base_pose["hips_pos"]
        p["hips_pos"] = (hr + sway_r * scale, hf + 0.012 * scale, hz - breath_amp * scale)
        sy, sp, sr = base_pose["spine_rot"]
        p["spine_rot"] = (sy + 2.5 * scale, sp + 2.8 * scale, sr)
        rh = base_pose["r_hand_pos"]
        p["r_hand_pos"] = (rh[0] + sway_r * 0.8 * scale, rh[1] + 0.012 * scale, rh[2] - breath_amp * 0.85 * scale)
        if not base_pose.get("two_handed", False):
            lh = base_pose["l_hand_pos"]
            p["l_hand_pos"] = (lh[0] - sway_r * 0.6 * scale, lh[1] + 0.010 * scale, lh[2] - breath_amp * 0.7 * scale)
        return p

    p0 = mod(0.0)
    p1 = mod(1.0)
    tracks = {}
    for k in p0:
        if isinstance(p0[k], (tuple, float)):
            tracks[k] = [(0, p0[k], "smooth"), (30, p1[k], "smooth"), (60, p0[k], "smooth")]
        else:
            tracks[k] = p0[k]
    return 60, tracks


# ---------------------------------------------------------------------------
# Flagship Stylized Anime Attack & Sekiro Deflection Recoil
# ---------------------------------------------------------------------------
def build_1h_anime_inward_slash():
    """
    78f (1.30s @ 60fps): Flagship Stylized Anime Inward-to-Outward Horizontal Cleave
    Inspired by Stable Sword Inward Slash f30-45 upper-body biomechanics + joker_ace
    pose-to-pose anime timing curves (fast snap into held wind-up -> explosive 8-frame
    whip -> locked open hero finish silhouette -> weighted recovery).

      Beat 1 - Snap Into Coiled Reverse Chamber (f0..f15, snap_out):
        - Fast snap into deep grounded crouch (hips Z=0.81 m), hips coiled -42 deg LEFT,
          proud slightly arched chest twisted -60 deg further LEFT (-102 deg total, zero
          nose-down hunch!).
        - Right arm wraps across chest at shoulder/chest height (-0.40, -0.10, 1.24) laying
          the blade HORIZONTALLY back-left over/past the left shoulder in crisp silhouette.
        - Left arm drops cleanly down-back behind left hip clearing the torso completely.

      Beat 2 - Coiled Tension Hold & Living Compression (f15..f32, 0.28s):
        - Iconic readable anime telegraph hold: hips compress -4 cm (0.77 m), torso winds
          another -6 deg (-108 deg total), subtle charged micro-tremble right before release.
        - Paired at runtime with solid-bodied Wind-Up Squash in HumanoidNpcAnimationDriver.

      Beat 3 - Explosive 8-Frame Hard Swing Snap (f32..f40, 0.133s, anime_whip):
        - Pelvis whips FIRST (+90 deg RIGHT, f32->f37), proud chest uncoils +2f later
          (-108 deg -> +88 deg = ~196 deg total horizontal uncoil!) shifting from proud
          back-arch (-6 deg) to committed forward drive (+14 deg).
        - Right foot lunges aggressively forward-right planting flat (Z=0.000 m) at f40.
        - Right sword hand sweeps on a rock-steady chest-height horizontal plane (Z=1.18..1.24 m),
          snapping through peak full-length horizontal contact at f37 (+0.26, +0.72, 1.20)
          with zero vertical foreshortening under the 45.71 deg orthographic gameplay camera.
        - Left arm counter-whips smoothly forward-low (-0.28, +0.52, 0.96) as counterweight.

      Beat 4 - Catch Overshoot & Locked Hero Finish Hold (f40..f56, sharp_lock):
        - Blade whips all the way open back-right (+0.48, -0.26, 1.16) with crisp elastic
          catch-settle bounce (f44->f48), holding the proud wide-open anime finish silhouette
          until f56 so the player reads the power & punishable opening clearly.

      Beat 5 - Weighted Recovery (f56..f78):
        - Steps feet cleanly back to exact guard_1h() on frame 78 (< 0.1 deg handoff).
    """
    g = guard_1h()
    tracks = {
        "two_handed": False,
        "head_look_yaw": [
            (0,  0.0, "smooth"),
            (15, -6.0, "snap_out"),
            (32, -8.0, "hold_breath"),
            (40, 14.0, "anime_whip"),
            (56, 12.0, "sharp_lock"),
            (78, 0.0, "smooth"),
        ],
        "head_pitch": [
            (0,  4.0, "smooth"),
            (15, 0.0, "snap_out"),
            (32, 2.0, "hold_breath"),
            (40, 12.0, "anime_whip"),
            (56, 10.0, "sharp_lock"),
            (78, 4.0, "smooth"),
        ],
        "r_grip_curl": 0.96,
        "l_grip_curl": 0.92,

        # Pelvis leads the aggressive low anime crouch, coiled compression, and explosive low lunge!
        "hips_pos": [
            (0,  g["hips_pos"], "smooth"),
            (15, (-0.11, -0.10, 0.74), "snap_out"),     # Fast anime snap into DEEP coiled crouch!
            (25, (-0.12, -0.12, 0.71), "hold_breath"),  # Living spring compression during telegraph hold
            (32, (-0.13, -0.13, 0.69), "snap_in"),      # Maximum coiled crouch right before explosive snap!
            (37, (0.08,  0.28,  0.75), "anime_whip"),   # Low ferocious forward lunge through peak contact!
            (44, (0.14,  0.38,  0.74), "sharp_lock"),   # Heavy catch sink on dramatic anime finish!
            (48, (0.13,  0.35,  0.77), "smooth"),       # Crisp elastic settle into hero hold
            (56, (0.12,  0.34,  0.77), "hold_breath"),  # Held wide-open anime finish silhouette
            (68, (0.06,  0.14,  0.90), "snap_out"),
            (78, g["hips_pos"], "smooth"),
        ],
        # Pelvis fires 2-3 frames AHEAD of chest for authentic kinetic whip + bold diagonal line-of-action!
        "hips_rot": [
            (0,  g["hips_rot"], "smooth"),
            (15, (-44.0, 14.0, -11.0), "snap_out"),     # Dynamic anime left coil & lean!
            (31, (-48.0, 16.0, -13.0), "hold_breath"),  # Tightens coil through telegraph hold
            (37, (40.0,  18.0,  8.0),  "anime_whip"),   # +88 deg violent hip whip!
            (43, (50.0,  16.0,  10.0), "sharp_lock"),   # Deep committed finish hips
            (56, (47.0,  16.0,  9.0),  "hold_breath"),
            (69, (28.0,  11.0,  3.0),  "snap_out"),
            (78, g["hips_rot"], "smooth"),
        ],
        # Proud lifted chest during coiled wind-up (-14 deg relative -> upright-proud chest on tilted hips!),
        # lagging +2f behind pelvis to whip violently into wide-open +94 deg hero finish!
        "spine_rot": [
            (0,  g["spine_rot"], "smooth"),
            (16, (-62.0, -14.0, -9.0),  "snap_out"),    # Total -106 deg coil, proud diagonal anime chest!
            (23, (-65.0, -15.0, -10.0), "hold_breath"),
            (27, (-67.0, -16.0, -10.5), "linear"),      # Living high-tension wind-up pull
            (32, (-66.0, -15.0, -10.0), "linear"),      # Charged spring tremble compression
            (34, (-54.0, -6.0,  -4.0),  "snap_in"),     # Hips already snapping -> chest drags 2f!
            (39, (36.0,   7.0,   7.0),  "anime_whip"),  # Explosive horizontal uncoil across target!
            (44, (46.0,   5.0,   8.0),  "sharp_lock"),  # Overshoot proud open anime chest (+96 deg total!)
            (48, (42.0,   6.0,   7.0),  "smooth"),      # Crisp elastic catch recoil settle
            (56, (41.0,   6.0,   7.0),  "hold_breath"), # Held hero finish pose!
            (69, (22.0,   7.0,   3.0),  "snap_out"),
            (78, g["spine_rot"], "smooth"),
        ],

        # Grounded Wide Martial Footwork (Z = 0.000 m plants, low skimming drive — zero dainty foot lift!):
        "rf_pos": [
            (0,  g["rf_pos"], "smooth"),
            (14, (0.32, -0.34, 0.00), "snap_out"),      # Wide grounded rear power anchor
            (32, (0.32, -0.34, 0.00), "linear"),        # Rock-solid coiled plant
            (36, (0.34,  0.10, 0.035), "anime_whip"),   # Low ferocious skimming lunge step!
            (40, (0.36,  0.48, 0.00), "sharp_lock"),    # Slams flat & wide on floor at full cleave!
            (56, (0.36,  0.48, 0.00), "linear"),        # Anchored through hero finish hold
            (67, (0.28,  0.10, 0.05), "snap_out"),      # Clean recovery step back
            (78, g["rf_pos"], "smooth"),
        ],
        "rf_yaw": [
            (0,  34.0, "smooth"),
            (15, -14.0, "snap_out"),
            (32, -16.0, "linear"),
            (40,  48.0, "anime_whip"),
            (56,  48.0, "linear"),
            (78,  34.0, "smooth"),
        ],
        "rf_heel_lift": [
            (0,  0.0, "smooth"),
            (32, 0.0, "linear"),
            (35, 16.0, "anime_whip"),
            (40, 0.0, "sharp_lock"),
            (78, 0.0, "smooth"),
        ],

        "lf_pos": [
            (0,  g["lf_pos"], "smooth"),
            (13, (-0.28, 0.34, 0.00), "snap_out"),      # Wide bold forward left brace during coil!
            (32, (-0.28, 0.34, 0.00), "linear"),
            (38, (-0.24, 0.04, 0.03), "anime_whip"),    # Low driving pivot-drag trailing right lunge
            (42, (-0.24, -0.06, 0.00), "sharp_lock"),   # Anchored rear pivot foot
            (56, (-0.24, -0.06, 0.00), "linear"),
            (67, (-0.20, 0.12, 0.05), "snap_out"),
            (78, g["lf_pos"], "smooth"),
        ],
        "lf_yaw": [
            (0,  -10.0, "smooth"),
            (15, -44.0, "snap_out"),
            (32, -46.0, "linear"),
            (42,  22.0, "anime_whip"),
            (56,  22.0, "linear"),
            (78, -10.0, "smooth"),
        ],
        "lf_heel_lift": [
            (0,  0.0, "smooth"),
            (34, 0.0, "linear"),
            (40, 14.0, "anime_whip"),
            (48, 0.0, "smooth"),
            (78, 0.0, "smooth"),
        ],

        # RIGHT SWORD ARM:
        # Clean chest-height reverse chamber CLEAR of neck/shoulder (bold diagonal anime draw!) ->
        # charged tension hold -> razor-fast 3D U-arc inward-to-outward cleave (high-left -> slicing
        # across chest/ribs -> exploding wide up-right!) -> iconic wide-open back-right finish hold!
        "r_hand_pos": [
            (0,  g["r_hand_pos"], "smooth"),
            (8,  (-0.08, 0.32, 1.16), "snap_out"),      # Arcs cleanly across front of chest
            (16, (-0.36, 0.14, 1.12), "snap_out"),      # Forward-left chamber CLEAR of torso & neck!
            (24, (-0.39, 0.11, 1.09), "hold_breath"),   # Compresses tighter into spring hold
            (28, (-0.38, 0.12, 1.10), "linear"),        # Living charged tension pulse
            (32, (-0.40, 0.10, 1.08), "linear"),        # Final coiled tension right before launch!
            (34, (-0.26, 0.36, 1.06), "snap_in"),       # Whip launch — blade lagging back-left!
            (36, (-0.04, 0.64, 1.02), "anime_whip"),    # Dipping slightly through explosive front-left cut
            (37, (0.28,  0.74, 1.04), "linear"),        # PEAK CONTACT! Full-extension anime cleave!
            (40, (0.62,  0.28, 1.12), "anime_whip"),    # Rising & ripping wide right across screen!
            (44, (0.52, -0.26, 1.10), "sharp_lock"),    # Slammed wide-open back-right overshoot!
            (48, (0.48, -0.20, 1.12), "smooth"),        # Crisp elastic catch recoil settle
            (56, (0.48, -0.19, 1.12), "hold_breath"),   # Held hero anime finish silhouette!
            (67, (0.44,  0.20, 1.10), "snap_out"),      # Smoothly returns around outside right to guard
            (78, g["r_hand_pos"], "smooth"),
        ],
        "r_blade_dir": [
            (0,  g["r_blade_dir"], "smooth"),
            (8,  (-0.78, 0.28, 0.56), "snap_out"),      # Crisp chamber draw
            (16, (-0.78, -0.46, 0.42), "snap_out"),     # Bold diagonal-back-left blade CLEAR of shoulder/neck!
            (26, (-0.80, -0.48, 0.36), "hold_breath"),  # Tighter coiled silhouette
            (32, (-0.82, -0.46, 0.34), "linear"),
            (34, (-0.88, -0.42, 0.22), "snap_in"),      # Dramatic blade drag/lag at launch!
            (36, (-0.54,  0.82, -0.18), "anime_whip"),  # Slicing diagonal-horizontal arc across front-left!
            (37, (0.24,   0.96, -0.14), "linear"),      # PEAK CONTACT: full-length dramatic slicing blade!
            (40, (0.94,   0.26,  0.22), "anime_whip"),  # Explosive rising wide-right exit!
            (44, (0.76,  -0.58,  0.30), "sharp_lock"),  # Iconic wide-open back-right diagonal finish!
            (48, (0.80,  -0.52,  0.30), "smooth"),      # Crisp catch-recoil settle
            (56, (0.80,  -0.52,  0.30), "hold_breath"), # Held hero silhouette!
            (67, (0.54,   0.62,  0.56), "snap_out"),
            (78, g["r_blade_dir"], "smooth"),
        ],
        "r_blade_palm": [
            (0,  g["r_blade_palm"], "smooth"),
            (16, (-0.28,  0.22, -0.93), "snap_out"),
            (32, (-0.28,  0.22, -0.93), "linear"),
            (37, (-0.16,  0.14, -0.98), "anime_whip"),
            (44, (0.20,  -0.18, -0.96), "sharp_lock"),
            (56, (0.20,  -0.18, -0.96), "linear"),
            (78, g["r_blade_palm"], "smooth"),
        ],
        "r_elbow_pole": [
            (0,  g["r_elbow_pole"], "smooth"),
            (16, (-0.54,  0.68, -0.50), "snap_out"),
            (32, (-0.52,  0.70, -0.50), "linear"),
            (37, (0.68,  -0.25, -0.68), "anime_whip"),
            (44, (0.48,  -0.70, -0.52), "sharp_lock"),
            (56, (0.48,  -0.70, -0.52), "linear"),
            (78, g["r_elbow_pole"], "smooth"),
        ],

        # LEFT COUNTERWEIGHT ARM:
        # Drops cleanly behind coiled torso during wind-up, then counter-whips boldly forward-low
        # forming a razor-sharp asymmetric anime counterweight on finish!
        "l_hand_pos": [
            (0,  g["l_hand_pos"], "smooth"),
            (16, (0.10,  -0.36, 0.80), "snap_out"),
            (32, (0.11,  -0.38, 0.77), "hold_breath"),
            (37, (-0.26,  0.36, 0.88), "anime_whip"),
            (44, (-0.34,  0.54, 0.88), "sharp_lock"),
            (56, (-0.32,  0.50, 0.90), "hold_breath"),
            (78, g["l_hand_pos"], "smooth"),
        ],
        "l_blade_dir": [
            (0,  g["l_blade_dir"], "smooth"),
            (16, (0.28,  -0.62, -0.73), "snap_out"),
            (32, (0.28,  -0.62, -0.73), "linear"),
            (44, (-0.34,  0.88, -0.32), "anime_whip"),
            (56, (-0.34,  0.88, -0.32), "linear"),
            (78, g["l_blade_dir"], "smooth"),
        ],
        "l_blade_palm": [
            (0,  g["l_blade_palm"], "smooth"),
            (16, (-0.75, -0.50,  0.42), "snap_out"),
            (44, (0.72,   0.25, -0.64), "anime_whip"),
            (78, g["l_blade_palm"], "smooth"),
        ],
        "l_elbow_pole": [
            (0,  g["l_elbow_pole"], "smooth"),
            (16, (0.55,  -0.68, -0.48), "snap_out"),
            (32, (0.55,  -0.68, -0.48), "linear"),
            (44, (-0.68, -0.48, -0.55), "anime_whip"),
            (78, g["l_elbow_pole"], "smooth"),
        ],
    }
    return 78, tracks


def build_deflected_recoil():
    """
    54f (0.90s): Sekiro-Style Attacker Deflected Recoil & Posture Break Reaction
      - Violent Blade Bounce (f0..f10): Incoming swing snaps sharply UP and BACK-RIGHT off the
        defender's parry, whipping torso back (-22 deg pitch, +50 deg yaw) and jarring head back.
      - Off-Balance Stumble Catch (f10..f26): Rear right foot stumbles back to catch weight, arms
        pushed wide open leaving chest visibly vulnerable to a counterattack!
      - Vulnerable Recovery (f26..f54): Brief off-balance pause before resetting into combat guard.
    """
    g = guard_1h()
    tracks = {
        "two_handed": False,
        "head_look_yaw": [(0, 0.0, "smooth"), (10, 22.0, "whip"), (26, 14.0, "overshoot"), (54, 0.0, "smooth")],
        "head_pitch": [(0, 4.0, "smooth"), (9, -22.0, "whip"), (26, -8.0, "overshoot"), (54, 4.0, "smooth")],
        "r_grip_curl": 0.94,
        "l_grip_curl": 0.75,

        "hips_pos": [
            (0,  (0.00, 0.14, 0.90), "smooth"),
            (10, (0.06, -0.14, 0.92), "whip"),
            (22, (0.08, -0.24, 0.87), "overshoot"),
            (36, (0.06, -0.18, 0.90), "smooth"),
            (54, g["hips_pos"], "smooth"),
        ],
        "hips_rot": [
            (0,  (-10.0, 14.0, 0.0), "smooth"),
            (10, (36.0, -10.0, 10.0), "whip"),
            (24, (42.0, -6.0, 8.0), "overshoot"),
            (38, (32.0, 4.0, 4.0), "smooth"),
            (54, g["hips_rot"], "smooth"),
        ],
        "spine_rot": [
            (0,  (-8.0, 12.0, 0.0), "smooth"),
            (11, (44.0, -20.0, 12.0), "whip"),
            (25, (38.0, -12.0, 10.0), "overshoot"),
            (38, (24.0, 2.0, 4.0), "smooth"),
            (54, g["spine_rot"], "smooth"),
        ],

        "rf_pos": [
            (0,  (0.22, -0.10, 0.0), "smooth"),
            (8,  (0.28, -0.26, 0.08), "whip"),
            (16, (0.32, -0.44, 0.0), "heavy_out"),
            (38, (0.32, -0.44, 0.0), "linear"),
            (47, (0.26, -0.32, 0.06), "smooth"),
            (54, g["rf_pos"], "smooth"),
        ],
        "rf_yaw": [(0, 26.0, "smooth"), (16, 48.0, "whip"), (54, 34.0, "smooth")],
        "rf_heel_lift": [(0, 0.0, "smooth"), (54, 0.0, "smooth")],

        "lf_pos": [
            (0,  (-0.18, 0.28, 0.0), "smooth"),
            (18, (-0.18, 0.22, 0.0), "smooth"),
            (54, g["lf_pos"], "smooth"),
        ],
        "lf_yaw": [(0, -10.0, "smooth"), (18, 4.0, "whip"), (54, -10.0, "smooth")],
        "lf_heel_lift": [(0, 0.0, "smooth"), (10, 18.0, "whip"), (24, 0.0, "smooth"), (54, 0.0, "smooth")],

        "r_hand_pos": [
            (0,  (0.08, 0.42, 1.06), "smooth"),
            (9,  (0.56, 0.04, 1.54), "whip"),
            (22, (0.60, -0.06, 1.44), "overshoot"),
            (36, (0.48, 0.08, 1.28), "smooth"),
            (54, g["r_hand_pos"], "smooth"),
        ],
        "r_blade_dir": [
            (0,  (-0.15, 0.96, 0.22), "smooth"),
            (9,  (0.76, -0.18, 0.62), "whip"),
            (22, (0.82, -0.32, 0.48), "overshoot"),
            (36, (0.42, 0.36, 0.82), "smooth"),
            (54, g["r_blade_dir"], "smooth"),
        ],
        "r_blade_palm": [
            (0,  (-0.45, -0.25, -0.85), "smooth"),
            (12, (-0.30, 0.65, -0.70), "whip"),
            (54, g["r_blade_palm"], "smooth"),
        ],
        "r_elbow_pole": [
            (0,  (0.65, -0.50, -0.55), "smooth"),
            (12, (0.75, -0.35, -0.56), "whip"),
            (54, g["r_elbow_pole"], "smooth"),
        ],

        "l_hand_pos": [
            (0,  (-0.22, 0.26, 1.10), "smooth"),
            (11, (-0.52, 0.14, 1.18), "whip"),
            (26, (-0.44, 0.18, 1.10), "overshoot"),
            (54, g["l_hand_pos"], "smooth"),
        ],
        "l_blade_dir": [(0, g["l_blade_dir"], "smooth"), (12, (-0.75, 0.45, 0.45), "whip"), (54, g["l_blade_dir"], "smooth")],
        "l_blade_palm": [(0, g["l_blade_palm"], "smooth"), (54, g["l_blade_palm"], "smooth")],
        "l_elbow_pole": [(0, g["l_elbow_pole"], "smooth"), (12, (-0.82, -0.45, -0.34), "whip"), (54, g["l_elbow_pole"], "smooth")],
    }
    return 54, tracks


# ---------------------------------------------------------------------------
# Baking, FBX Export & Multi-View Gameplay Camera Visual Verification
# ---------------------------------------------------------------------------
def bake_clip_to_action(arm, solver, clip_name, end_frame, tracks):
    if arm.animation_data is None:
        arm.animation_data_create()
    action = bpy.data.actions.new(name=clip_name)
    arm.animation_data.action = action
    if hasattr(action, "slots") and len(action.slots) == 0:
        slot = action.slots.new(id_type="OBJECT", name=arm.name)
        arm.animation_data.action_slot = slot

    bpy.context.scene.render.fps = FPS
    bpy.context.scene.frame_start = 0
    bpy.context.scene.frame_end = end_frame

    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    solver.reset_continuity()

    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)

    keyed_bones = [pb for pb in arm.pose.bones if pb.name.startswith("mixamorig:")]

    for f in range(0, end_frame + 1):
        bpy.context.scene.frame_set(f)
        state = sample_pose_tracks(tracks, f)
        solver.apply_pose_state(state)

        for pb in keyed_bones:
            if pb.name == "mixamorig:Hips":
                pb.keyframe_insert(data_path="location", frame=f)
            pb.keyframe_insert(data_path="rotation_quaternion", frame=f)

    bpy.ops.object.mode_set(mode="OBJECT")
    return action


def export_clip_fbx(arm, out_path, end_frame):
    os.makedirs(os.path.dirname(out_path), exist_ok=True)

    anchor = bpy.data.objects.new("RigHierarchyAnchor", None)
    bpy.context.scene.collection.objects.link(anchor)
    try:
        bpy.ops.object.select_all(action="DESELECT")
        arm.select_set(True)
        anchor.select_set(True)
        bpy.context.view_layer.objects.active = arm
        bpy.context.scene.frame_start = 0
        bpy.context.scene.frame_end = end_frame

        bpy.ops.export_scene.fbx(
            filepath=out_path,
            use_selection=True,
            global_scale=1.0,
            apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_ALL",
            use_space_transform=True,
            bake_space_transform=False,
            object_types={"ARMATURE", "EMPTY"},
            add_leaf_bones=False,
            use_armature_deform_only=True,
            primary_bone_axis="Y",
            secondary_bone_axis="X",
            armature_nodetype="NULL",
            bake_anim=True,
            bake_anim_use_all_bones=True,
            bake_anim_use_nla_strips=False,
            bake_anim_use_all_actions=False,
            bake_anim_force_startend_keying=True,
            bake_anim_step=1.0,
            bake_anim_simplify_factor=0.0,
            axis_forward="-Z",
            axis_up="Y",
        )
        print(f"  Exported animation FBX: {out_path} ({end_frame}f @ {FPS}fps)")
    finally:
        bpy.data.objects.remove(anchor, do_unlink=True)


def mount_preview_sword(arm, solver, fbx_path, side, name):
    if not os.path.isfile(fbx_path):
        return None
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    added = [o for o in bpy.data.objects if o not in before and o.type == "MESH"]
    if not added:
        return None

    bpy.ops.object.select_all(action="DESELECT")
    for o in added:
        o.select_set(True)
    bpy.context.view_layer.objects.active = added[0]
    if len(added) > 1:
        bpy.ops.object.join()
    sw = bpy.context.view_layer.objects.active
    sw.name = name

    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    mat = bpy.data.materials.new(name=f"{name}_PreviewMat")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.86, 0.24, 0.16, 1.0) if side == "Right" else (0.16, 0.72, 0.88, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.35
    sw.data.materials.clear()
    sw.data.materials.append(mat)

    m_grip = solver.hand_grip_basis[side]
    edge_v = m_grip.col[0]
    blade_v = m_grip.col[1]
    palm_v = m_grip.col[2]
    x_w = (-edge_v).normalized()
    y_w = palm_v.normalized()
    z_w = blade_v.normalized()
    if x_w.cross(y_w).dot(z_w) < 0.0:
        y_w = -y_w
    rot_w = Matrix((
        (x_w.x, y_w.x, z_w.x),
        (x_w.y, y_w.y, z_w.y),
        (x_w.z, y_w.z, z_w.z),
    ))

    hand_bone_name = f"mixamorig:{side}Hand"
    hand_head = solver.rest_head[hand_bone_name]
    grip_world = hand_head + solver.hand_grip_local_pos[side]

    sw.matrix_world = Matrix.Translation(grip_world) @ rot_w.to_4x4()
    sw.parent = arm
    sw.parent_type = "BONE"
    sw.parent_bone = hand_bone_name
    b = arm.data.bones[hand_bone_name]
    bone_tail_mat = Matrix.Translation(b.tail_local) @ b.matrix_local.to_3x3().to_4x4()
    sw.matrix_parent_inverse = bone_tail_mat.inverted()
    return sw


def setup_preview_studio():
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 384
    scene.render.resolution_y = 384
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"

    world = bpy.data.worlds.new("PreviewWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.14, 0.16, 0.21, 1.0)
        bg.inputs["Strength"].default_value = 1.0

    bpy.ops.mesh.primitive_plane_add(size=6.0, location=(0.0, 0.0, 0.0))
    floor = bpy.context.active_object
    floor.name = "PreviewFloor"
    fmat = bpy.data.materials.new("FloorMat")
    fmat.use_nodes = True
    bsdf = fmat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.28, 0.30, 0.35, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.85
    floor.data.materials.append(fmat)

    bpy.ops.object.light_add(type="SUN", location=(3.0, -4.0, 6.0))
    sun = bpy.context.active_object
    sun.data.energy = 3.2
    sun.rotation_euler = Euler((math.radians(48.0), math.radians(15.0), math.radians(32.0)), "XYZ")

    bpy.ops.object.light_add(type="AREA", location=(-3.5, 3.0, 3.5))
    rim = bpy.context.active_object
    rim.data.energy = 120.0
    rim.data.size = 3.0

    # Cameras: Gameplay 45.71 deg ORTHO (Front-Right 45) + Level Front + Level Side
    cams = {}
    anchor = Vector((0.0, -0.15, 0.95))
    cam_specs = [
        ("game45", anchor + Vector((-7.90, -7.90, 11.45)), 3.35),
        ("front",  anchor + Vector((0.00,  -8.00,  0.05)), 2.95),
        ("side",   anchor + Vector((-8.00,  0.00,  0.05)), 2.95),
    ]
    for cname, loc, ortho_scale in cam_specs:
        cdata = bpy.data.cameras.new(cname)
        cdata.type = "ORTHO"
        cdata.ortho_scale = ortho_scale
        cobj = bpy.data.objects.new(cname, cdata)
        scene.collection.objects.link(cobj)
        cobj.location = loc
        direction = (anchor - loc).normalized()
        cobj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        cams[cname] = cobj
    return cams


def render_contact_sheet(cams, clip_name, sample_frames, out_png):
    """Renders 3 rows (Top: Gameplay 45.71 deg ORTHO, Middle: Front, Bottom: Side) x N frames."""
    scene = bpy.context.scene
    w, h = scene.render.resolution_x, scene.render.resolution_y
    n = len(sample_frames)
    rows = ("side", "front", "game45")  # bottom-to-top in Blender image pixel layout
    sheet_w = w * n
    sheet_h = h * len(rows)

    sheet = bpy.data.images.new(f"Sheet_{clip_name}", width=sheet_w, height=sheet_h, alpha=False)
    buf = [0.0] * (sheet_w * sheet_h * 4)
    tmp_path = os.path.join(os.path.dirname(out_png), f"_tmp_{clip_name}.png")

    for row_idx, cam_key in enumerate(rows):
        scene.camera = cams[cam_key]
        for col_idx, f in enumerate(sample_frames):
            scene.frame_set(f)
            bpy.context.view_layer.update()
            scene.render.filepath = tmp_path
            bpy.ops.render.render(write_still=True)

            img = bpy.data.images.load(tmp_path)
            px = list(img.pixels[:])
            bpy.data.images.remove(img)

            for y in range(h):
                src_off = y * w * 4
                dst_y = row_idx * h + y
                dst_off = (dst_y * sheet_w + col_idx * w) * 4
                buf[dst_off : dst_off + w * 4] = px[src_off : src_off + w * 4]

    if os.path.isfile(tmp_path):
        os.remove(tmp_path)

    sheet.pixels[:] = buf
    sheet.filepath_raw = out_png
    sheet.file_format = "PNG"
    sheet.save()
    bpy.data.images.remove(sheet)
    print(f"  Rendered 3-view contact sheet: {out_png}")


def main():
    render_dir = None
    argv = sys.argv
    if "--render-dir" in argv:
        idx = argv.index("--render-dir")
        if idx + 1 < len(argv):
            render_dir = argv[idx + 1]
            os.makedirs(render_dir, exist_ok=True)

    assert os.path.isfile(XBOT_FBX), f"Missing X Bot FBX: {XBOT_FBX}"
    os.makedirs(OUT_CLIPS_DIR, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=XBOT_FBX)

    arm = next((o for o in bpy.data.objects if o.type == "ARMATURE"), None)
    assert arm is not None, "No Armature found in CombatDummy_XBot.fbx"

    for o in bpy.data.objects:
        if o.type == "MESH":
            mat = bpy.data.materials.new(name=f"{o.name}_Mat")
            mat.use_nodes = True
            bsdf = mat.node_tree.nodes.get("Principled BSDF")
            if bsdf:
                is_joint = "joint" in o.name.lower()
                bsdf.inputs["Base Color"].default_value = (0.18, 0.21, 0.27, 1.0) if is_joint else (0.82, 0.85, 0.90, 1.0)
                bsdf.inputs["Roughness"].default_value = 0.55
            o.data.materials.clear()
            o.data.materials.append(mat)

    solver = XBotRigSolver(arm)

    r_sword = None
    l_sword = None
    cams = None
    if render_dir:
        r_sword = mount_preview_sword(arm, solver, CLEAVER_FBX, "Right", "Preview_RightCleaver")
        l_sword = mount_preview_sword(arm, solver, XIPHOS_FBX, "Left", "Preview_LeftXiphos")
        cams = setup_preview_studio()

    specs = [
        ("Npc_Stance_1H_Guard",     *build_breathing_stance(guard_1h()), False, [0, 30]),
        ("Npc_Stance_2H_Guard",     *build_breathing_stance(guard_2h()), False, [0, 30]),
        ("Npc_Stance_DW_Guard",     *build_breathing_stance(guard_dw()), True,  [0, 30]),
        ("Npc_1H_AnimeInwardSlash", *build_1h_anime_inward_slash(),      False, [0, 16, 30, 35, 37, 40, 44, 56]),
        ("Npc_DeflectedRecoil",     *build_deflected_recoil(),           False, [0, 9, 18, 28, 40, 54]),
    ]

    only_filter = None
    if "--only" in argv:
        oi = argv.index("--only")
        if oi + 1 < len(argv):
            only_filter = argv[oi + 1]

    for clip_name, end_f, tracks, show_left_sword, preview_frames in specs:
        if only_filter and clip_name != only_filter:
            continue
        print(f"=== Baking {clip_name} ({end_f}f @ {FPS}fps) ===")
        action = bake_clip_to_action(arm, solver, clip_name, end_f, tracks)

        out_fbx = os.path.join(OUT_CLIPS_DIR, f"{clip_name}.fbx")
        export_clip_fbx(arm, out_fbx, end_f)

        if render_dir and cams is not None:
            if l_sword is not None:
                l_sword.hide_render = not show_left_sword
                l_sword.hide_viewport = not show_left_sword
            render_contact_sheet(cams, clip_name, preview_frames, os.path.join(render_dir, f"sheet_{clip_name}.png"))

        bpy.data.actions.remove(action)

    print("=== NPC COMBAT ANIMATIONS GENERATED SUCCESSFULLY ===")


if __name__ == "__main__":
    main()
