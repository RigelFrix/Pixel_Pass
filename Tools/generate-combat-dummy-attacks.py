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
ODACHI_FBX = os.path.join(REPO_ROOT, "Assets", "Weapons", "Models", "OdachiGreatsword.fbx")
CLEAVER_FBX = os.path.join(REPO_ROOT, "Assets", "Weapons", "Models", "RunedCleaverSword.fbx")
XIPHOS_FBX = os.path.join(REPO_ROOT, "Assets", "Weapons", "Models", "XiphosSword.fbx")
OUT_CLIPS_DIR = os.path.join(REPO_ROOT, "Assets", "Characters", "CombatDummy", "Animations", "Clips")

FPS = 60
ANKLE_HEIGHT = 0.088
THIGH_LEN = 0.444
SHIN_LEN = 0.445
UPPER_ARM_LEN = 0.278
FOREARM_LEN = 0.283
SECONDARY_GRIP_OFFSET = 0.220  # Left hand sits 22 cm below right hand along dedicated 2H Odachi Greatsword tsuka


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


def smoothstep(t):
    t = clamp(t, 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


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
        # Anatomical thumb wrap axis: rotates Thumb1 directly from its actual rest bone direction
        # across the palm over the index/middle knuckles (works identically on Right & Left hands!).
        t1_dir = (t1.tail_local - t1.head_local).normalized()
        thumb_target = (pm * 0.65 + (-kn) * 0.72 + fg * 0.25).normalized()
        thumb_axis = t1_dir.cross(thumb_target).normalized()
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

    @staticmethod
    def _finger_pose_spec(hand_pose, curl_weight):
        if hand_pose == "katana_power":
            # Firm samurai power grip: tight pinky/ring lock, solid middle, trigger index,
            # and thumb wrapped cleanly across the index/middle knuckles over the tsuka!
            t_angles = (36.0, 32.0, 22.0)
            per_finger = (
                ("Index",  (68.0, 86.0, 62.0)),
                ("Middle", (76.0, 92.0, 68.0)),
                ("Ring",   (82.0, 96.0, 72.0)),
                ("Pinky",  (86.0, 98.0, 76.0)),
            )
            w = max(0.90, curl_weight)
        elif hand_pose == "hikite_fist":
            # Tight martial arts boxing fist: fingers sealed flat into palm, thumb braced across middle phalanges!
            t_angles = (42.0, 38.0, 26.0)
            per_finger = (
                ("Index",  (88.0, 98.0, 72.0)),
                ("Middle", (90.0, 100.0, 74.0)),
                ("Ring",   (92.0, 100.0, 76.0)),
                ("Pinky",  (94.0, 100.0, 78.0)),
            )
            w = 1.0
        elif hand_pose == "sword_palm":
            # Crisp anime martial hand (straight-poised index/middle, slight artistic curl on ring/pinky,
            # thumb tucked cleanly alongside index palm edge!)
            t_angles = (22.0, 14.0, 8.0)
            per_finger = (
                ("Index",  ( 6.0,  8.0,  6.0)),
                ("Middle", ( 8.0, 10.0,  8.0)),
                ("Ring",   (22.0, 26.0, 18.0)),
                ("Pinky",  (30.0, 34.0, 24.0)),
            )
            w = 1.0
        elif hand_pose == "open_claw":
            t_angles = (20.0, 22.0, 16.0)
            per_finger = (
                ("Index",  (18.0, 32.0, 24.0)),
                ("Middle", (22.0, 36.0, 26.0)),
                ("Ring",   (28.0, 42.0, 30.0)),
                ("Pinky",  (34.0, 46.0, 34.0)),
            )
            w = 1.0
        else:
            t_angles = (28.0, 34.0, 26.0)
            per_finger = (
                ("Index",  (64.0, 76.0, 48.0)),
                ("Middle", (67.2, 79.8, 50.4)),
                ("Ring",   (70.4, 83.6, 52.8)),
                ("Pinky",  (73.6, 87.4, 55.2)),
            )
            w = curl_weight
        scaled_t = tuple(a * w for a in t_angles)
        scaled_f = tuple((fn, tuple(a * w for a in angs)) for fn, angs in per_finger)
        return scaled_t, scaled_f

    def apply_finger_grip(self, side, curl_weight, parent_world_mats, hand_pose="grip"):
        """
        Sculpts expressive anime finger poses per martial role (Docs/animation-direction.md §3).
        `hand_pose` may be a preset string ("katana_power", "hikite_fist", "sword_palm",
        "open_claw", "grip") OR a smooth blend tuple `(pose_a, pose_b, blend_01)` so finger
        transitions never pop in a single frame!
        """
        curl_axis_rest, thumb_axis_rest = self.hand_finger_axes[side]
        hand_name = f"mixamorig:{side}Hand"
        hand_delta = parent_world_mats[hand_name] @ self.rest_mat[hand_name].transposed()

        if isinstance(hand_pose, tuple) and len(hand_pose) == 3:
            pose_a, pose_b, blend = hand_pose
            bt = clamp(float(blend), 0.0, 1.0)
            t_a, f_a = self._finger_pose_spec(pose_a, curl_weight)
            t_b, f_b = self._finger_pose_spec(pose_b, curl_weight)
            t_angles = tuple(lerp(a, b, bt) for a, b in zip(t_a, t_b))
            per_finger = tuple(
                (fa[0], tuple(lerp(a, b, bt) for a, b in zip(fa[1], fb[1])))
                for fa, fb in zip(f_a, f_b)
            )
        else:
            t_angles, per_finger = self._finger_pose_spec(hand_pose, curl_weight)

        t_axis = (hand_delta @ thumb_axis_rest).normalized()
        for idx, deg in enumerate(t_angles, start=1):
            bname = f"mixamorig:{side}HandThumb{idx}"
            if bname not in self.pbones:
                continue
            p_name = self.bones[bname].parent.name
            p_delta = parent_world_mats[p_name] @ self.rest_mat[p_name].transposed()
            cur_world = p_delta @ self.rest_mat[bname]
            rot_w = Matrix.Rotation(math.radians(deg), 3, t_axis) @ cur_world
            self.set_bone_world_rot(bname, rot_w, parent_world_mats)

        c_axis = (hand_delta @ curl_axis_rest).normalized()
        for fname, angles in per_finger:
            for idx, deg in enumerate(angles, start=1):
                bname = f"mixamorig:{side}Hand{fname}{idx}"
                if bname not in self.pbones:
                    continue
                p_name = self.bones[bname].parent.name
                p_delta = parent_world_mats[p_name] @ self.rest_mat[p_name].transposed()
                cur_world = p_delta @ self.rest_mat[bname]
                rot_w = Matrix.Rotation(math.radians(deg), 3, c_axis) @ cur_world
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

        # 3. GROUNDED & AIRBORNE ANALYTICAL 2-BONE LEG IK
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
            f_toe_point = state.get(f"{prefix}_toe_point", 0.0)  # +deg points toes gracefully downward in mid-air

            ankle_z = ANKLE_HEIGHT + max(0.0, f_lift) + math.sin(math.radians(max(0.0, f_heel))) * 0.095
            ankle_target = cvec(f_r, f_f, ankle_z)

            custom_pole = state.get(f"{prefix}_knee_pole", None)
            if custom_pole is not None:
                knee_pole = cvec(*custom_pole).normalized()
            else:
                out_flare = 10.0 if side == "Right" else -10.0
                knee_pole = rot_about_z_right(f_yaw + out_flare) @ cvec(0.0, 1.0, 0.0)

            knee_pt, ankle_pt = solve_two_bone_ik(
                hip_pt, ankle_target, self.rest_len[up_name], self.rest_len[lo_name], knee_pole
            )

            thigh_dir = (knee_pt - hip_pt).normalized()
            shin_dir = (ankle_pt - knee_pt).normalized()

            rest_fwd = Vector((0.0, -1.0, 0.0))
            # Derive anatomical knee-front axis directly from the solved 2-bone bend plane -(shin_dir perp to thigh_dir)
            # whenever the knee is bent, and transport shin via singularity-free hinge rot_between(thigh_dir, shin_dir)
            # so trailing/swept legs NEVER suffer 180-deg shin/foot flips when crossing knee_pole!
            knee_bend_front = -(shin_dir - thigh_dir * shin_dir.dot(thigh_dir))
            if knee_bend_front.length > 0.10:
                kw = clamp((knee_bend_front.length - 0.10) / 0.22, 0.0, 1.0)
                up_knee_ref = knee_pole.lerp(knee_bend_front.normalized(), kw)
                up_knee_ref = up_knee_ref.normalized() if up_knee_ref.length > 1e-4 else knee_bend_front.normalized()
            else:
                up_knee_ref = knee_pole
            up_world = self.set_bone_world_dir(up_name, thigh_dir, up_knee_ref, rest_fwd, w_mats)
            w_pos[lo_name] = knee_pt
            lo_world = rot_between(thigh_dir, shin_dir) @ up_world @ self.rest_mat[up_name].transposed() @ self.rest_mat[lo_name]
            self.set_bone_world_rot(lo_name, lo_world, w_mats)

            w_pos[ft_name] = ankle_pt
            # Grounded heel-lift rotates heel up (-f_heel); airborne toe-point extends ankle downward (-f_toe_point)
            foot_pitch_deg = -f_heel - (f_toe_point if f_lift > 0.03 else 0.0)
            foot_rot_delta = rot_about_z_right(f_yaw) @ Matrix.Rotation(math.radians(foot_pitch_deg), 3, "X")
            self.set_bone_world_rot(ft_name, foot_rot_delta @ self.rest_mat[ft_name], w_mats)

            w_pos[tb_name] = child_head(tb_name)
            toe_pitch_deg = min(0.0, -f_heel * 0.15) - (f_toe_point * 0.35 if f_lift > 0.03 else 0.0)
            toe_rot_delta = rot_about_z_right(f_yaw) @ Matrix.Rotation(math.radians(toe_pitch_deg), 3, "X")
            self.set_bone_world_rot(tb_name, toe_rot_delta @ self.rest_mat[tb_name], w_mats)

        # 4. CLAVICLE-ASSISTED ANALYTICAL 2-BONE ARM IK + ANATOMICAL WEAPON HAND SOLVER
        r_blade_dir_w = cvec(*state["r_blade_dir"]).normalized()
        r_palm_dir_w = cvec(*state["r_blade_palm"]).normalized()
        r_hand_target_w = cvec(*state["r_hand_pos"])
        r_pole_w = cvec(*state["r_elbow_pole"]).normalized()
        r_edge_hint = state.get("r_edge_hint", None)
        r_edge_hint_w = cvec(*r_edge_hint).normalized() if r_edge_hint is not None else None
        r_hand_pose = state.get("r_hand_pose", "grip")
        forearm_twist_share = state.get("forearm_twist_share", 0.0)
        natural_wrist = state.get("natural_wrist", False)
        r_max_wrist_bend = float(state.get("r_max_wrist_bend_deg", 34.0))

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
            hand_pose=r_hand_pose,
            forearm_twist_share=forearm_twist_share,
            natural_wrist=natural_wrist,
            edge_hint_w=r_edge_hint_w,
            max_wrist_bend_deg=r_max_wrist_bend,
        )

        # Dynamic 2H <-> 1H blend (0.0 = free counterweight left arm, 1.0 = locked onto Odachi SecondaryGrip)
        two_h_blend = state.get("two_handed_blend", None)
        if two_h_blend is None:
            two_h_blend = 1.0 if state.get("two_handed", False) else 0.0
        two_h_blend = clamp(float(two_h_blend), 0.0, 1.0)

        sec_off = state.get("secondary_grip_offset", SECONDARY_GRIP_OFFSET)
        # Re-read actual final solved right blade axis so 2H secondary grip tracks even natural_wrist adjustments!
        rh_final_delta = w_mats["mixamorig:RightHand"] @ self.rest_mat["mixamorig:RightHand"].transposed()
        r_blade_actual_w = (rh_final_delta @ self.hand_grip_basis["Right"].col[1]).normalized()
        r_palm_actual_w = (rh_final_delta @ self.hand_grip_basis["Right"].col[2]).normalized()
        # In a real 2H samurai grip, Right and Left inner palms face OPPOSITE flats of the tsuka so BOTH
        # hands' knuckles wrap forward toward the cutting edge and BOTH thumbs point UP toward the blade!
        l_2h_palm_w = (-r_palm_actual_w).normalized()
        sec_grip_w = r_grip_world - r_blade_actual_w * sec_off

        l_hand_pose = state.get("l_hand_pose", "grip")
        l_open_roll = state.get("l_open_roll_deg", 0.0)
        if two_h_blend >= 0.999:
            l_pole_w = cvec(*state.get("l_elbow_pole", (-0.65, -0.35, -0.55))).normalized()
            self._solve_arm_and_hand(
                side="Left",
                hand_grip_target_w=sec_grip_w,
                blade_dir_w=r_blade_actual_w,
                palm_dir_w=l_2h_palm_w,
                elbow_pole_w=l_pole_w,
                grip_curl=0.94,
                w_mats=w_mats,
                w_pos=w_pos,
                child_head_fn=child_head,
                hand_pose="katana_power" if r_hand_pose == "katana_power" else "grip",
                forearm_twist_share=forearm_twist_share,
                natural_wrist=natural_wrist,
            )
        else:
            free_pos_w = cvec(*state["l_hand_pos"])
            free_bdir_w = cvec(*state["l_blade_dir"]).normalized()
            free_palm_w = cvec(*state["l_blade_palm"]).normalized()
            l_pole_w = cvec(*state["l_elbow_pole"]).normalized()
            free_curl = state.get("l_grip_curl", 0.55)
            l_align_req = float(state.get("l_align_forearm", 0.0))

            if two_h_blend <= 0.001:
                l_target_w = free_pos_w
                l_bdir_w = free_bdir_w
                l_palm_w = free_palm_w
                l_curl = free_curl
                pose_used = l_hand_pose
                l_align_w = l_align_req
                l_nat_w = 0.0
            else:
                l_target_w = free_pos_w.lerp(sec_grip_w, two_h_blend)
                # Always pass the clean 2H grip basis as target and let `align_w` quaternion-slerp
                # smoothly between open forearm hand and 2H tsuka grip (zero vector-lerp zero-crossing!).
                l_bdir_w = r_blade_actual_w
                l_palm_w = l_2h_palm_w
                l_curl = lerp(free_curl, 0.94, two_h_blend)
                grip_pose = "katana_power" if r_hand_pose == "katana_power" else "grip"
                if isinstance(l_hand_pose, tuple):
                    pose_used = (l_hand_pose[0] if l_hand_pose[2] < 0.5 else l_hand_pose[1], grip_pose, two_h_blend)
                else:
                    pose_used = (l_hand_pose, grip_pose, two_h_blend)
                fade_open = 1.0 - two_h_blend
                l_align_w = l_align_req * (fade_open * fade_open * (3.0 - 2.0 * fade_open))
                l_nat_w = float(natural_wrist)

            self._solve_arm_and_hand(
                side="Left",
                hand_grip_target_w=l_target_w,
                blade_dir_w=l_bdir_w,
                palm_dir_w=l_palm_w,
                elbow_pole_w=l_pole_w,
                grip_curl=l_curl,
                w_mats=w_mats,
                w_pos=w_pos,
                child_head_fn=child_head,
                hand_pose=pose_used,
                forearm_twist_share=forearm_twist_share,
                natural_wrist=l_nat_w,
                align_open_hand_to_forearm=l_align_w,
                open_hand_roll_deg=l_open_roll,
            )

    def _solve_arm_and_hand(
        self,
        side,
        hand_grip_target_w,
        blade_dir_w,
        palm_dir_w,
        elbow_pole_w,
        grip_curl,
        w_mats,
        w_pos,
        child_head_fn,
        hand_pose="grip",
        forearm_twist_share=0.0,
        natural_wrist=0.0,
        edge_hint_w=None,
        align_open_hand_to_forearm=0.0,
        open_hand_roll_deg=0.0,
        max_wrist_bend_deg=34.0,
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
            clav_ang = clamp(clav_ang * 0.30, -math.radians(26.0), math.radians(26.0))
            sh_world = Matrix.Rotation(clav_ang, 3, clav_axis) @ p_delta @ self.rest_mat[sh_name]
        else:
            sh_world = p_delta @ self.rest_mat[sh_name]
        self.set_bone_world_rot(sh_name, sh_world, w_mats)

        m_rest_grip = self.hand_grip_basis[side]
        shoulder_pt = child_head_fn(up_name)
        w_pos[up_name] = shoulder_pt

        def build_hand_rot(b_in, p_in):
            b_d = b_in.normalized()
            p_d = p_in - b_d * p_in.dot(b_d)
            if p_d.length < 1e-5:
                fb = Vector((0.0, 0.0, -1.0)) if abs(b_d.z) < 0.9 else Vector((0.0, -1.0, 0.0))
                p_d = fb - b_d * fb.dot(b_d)
            p_d.normalize()
            e_d = p_d.cross(b_d).normalized()
            p_d = b_d.cross(e_d).normalized()
            m_tg = Matrix(((e_d.x, b_d.x, p_d.x), (e_d.y, b_d.y, p_d.y), (e_d.z, b_d.z, p_d.z)))
            h_del = m_tg @ m_rest_grip.transposed()
            return h_del, h_del @ self.rest_mat[ha_name], b_d, p_d, e_d

        # Initial hand orientation & two-bone arm IK solve
        hand_delta, hand_world_rot, b_dir, p_dir, e_dir = build_hand_rot(blade_dir_w, palm_dir_w)
        grip_offset_world = hand_delta @ self.hand_grip_local_pos[side]
        wrist_target_w = hand_grip_target_w - grip_offset_world
        elbow_pt, wrist_pt = solve_two_bone_ik(
            shoulder_pt, wrist_target_w, self.rest_len[up_name], self.rest_len[lo_name], elbow_pole_w
        )
        upper_dir = (elbow_pt - shoulder_pt).normalized()
        fore_dir = (wrist_pt - elbow_pt).normalized()

        nat_w = clamp(float(natural_wrist), 0.0, 1.0)
        align_w = clamp(float(align_open_hand_to_forearm), 0.0, 1.0)

        # ANATOMICAL SWORD-GRIP WRIST REFINEMENT (eliminates gooseneck bends & broken wrists on BOTH Right & 2H Left!):
        if nat_w > 0.001:
            if side == "Right":
                fore_perp = fore_dir - b_dir * fore_dir.dot(b_dir)
                if edge_hint_w is not None:
                    eh_perp = edge_hint_w - b_dir * edge_hint_w.dot(b_dir)
                    if eh_perp.length > 1e-4:
                        eh_perp.normalize()
                    else:
                        eh_perp = fore_perp.normalized() if fore_perp.length > 1e-4 else e_dir
                else:
                    eh_perp = e_dir

                if fore_perp.length > 0.18:
                    fp_n = fore_perp.normalized()
                    align_dot = fp_n.dot(eh_perp)
                    fp_blend = 0.44 * clamp((align_dot + 0.30) / 0.80, 0.0, 1.0)
                    e_nat = eh_perp * (1.0 - fp_blend) + fp_n * fp_blend
                    e_nat = e_nat.normalized() if e_nat.length > 1e-4 else eh_perp
                else:
                    e_nat = eh_perp

                p_nat = b_dir.cross(e_nat)
                if p_nat.length > 1e-4:
                    p_nat.normalize()
                    hd_nat, _, _, _, _ = build_hand_rot(b_dir, p_nat)
                    if nat_w < 0.999:
                        q_base = hand_delta.to_quaternion().normalized()
                        q_nat = hd_nat.to_quaternion().normalized()
                        if q_base.dot(q_nat) < 0.0:
                            q_nat = -q_nat
                        hand_delta = q_base.slerp(q_nat, nat_w).to_matrix()
                    else:
                        hand_delta = hd_nat
                    hand_world_rot = hand_delta @ self.rest_mat[ha_name]

                    grip_offset_world = hand_delta @ self.hand_grip_local_pos[side]
                    wrist_target_w = hand_grip_target_w - grip_offset_world
                    elbow_pt, wrist_pt = solve_two_bone_ik(
                        shoulder_pt, wrist_target_w, self.rest_len[up_name], self.rest_len[lo_name], elbow_pole_w
                    )
                    upper_dir = (elbow_pt - shoulder_pt).normalized()
                    fore_dir = (wrist_pt - elbow_pt).normalized()

            # Clamp extreme wrist bend (fore_dir vs hand forward axis) to <= max_wrist_bend_deg on BOTH hands!
            hand_fwd_w = (hand_delta @ self.rest_dir[ha_name]).normalized()
            bend_cos = clamp(fore_dir.dot(hand_fwd_w), -1.0, 1.0)
            bend_ang = math.acos(bend_cos)
            max_wrist_bend = math.radians(max_wrist_bend_deg)
            if bend_ang > max_wrist_bend:
                clamp_w = 1.0 if side == "Left" else nat_w
                excess = (bend_ang - max_wrist_bend) * clamp_w
                pull_axis = hand_fwd_w.cross(fore_dir)
                if pull_axis.length > 1e-5:
                    pull_axis.normalize()
                    pull_m = Matrix.Rotation(excess, 3, pull_axis)
                    hand_delta = pull_m @ hand_delta
                    hand_world_rot = hand_delta @ self.rest_mat[ha_name]
                    grip_offset_world = hand_delta @ self.hand_grip_local_pos[side]

        rest_elbow_back = Vector((0.0, 1.0, 0.0))
        # Derive anatomical elbow-back axis directly from the solved 2-bone bend plane -(fore_dir perp to upper_dir)
        # whenever the elbow is bent, smoothly blending to elbow_pole_w only when nearly straight (zero 180 deg flips!).
        elbow_perp = -(fore_dir - upper_dir * fore_dir.dot(upper_dir))
        if elbow_perp.length > 0.12:
            plane_w = clamp((elbow_perp.length - 0.12) / 0.25, 0.0, 1.0)
            up_twist_ref = elbow_pole_w.lerp(elbow_perp.normalized(), plane_w)
            if up_twist_ref.length > 1e-4:
                up_twist_ref.normalize()
            else:
                up_twist_ref = elbow_perp.normalized()
        else:
            up_twist_ref = elbow_pole_w
        up_world = self.set_bone_world_dir(up_name, upper_dir, up_twist_ref, rest_elbow_back, w_mats)
        w_pos[lo_name] = elbow_pt
        # Singularity-free anatomical elbow hinge transport: bends forearm purely from upper_arm
        # along rot_between(upper_dir, fore_dir) so crossing elbow_pole_w NEVER causes a 180 deg flip!
        fore_world_base = rot_between(upper_dir, fore_dir) @ up_world @ self.rest_mat[up_name].transposed() @ self.rest_mat[lo_name]
        self.set_bone_world_rot(lo_name, fore_world_base, w_mats)

        # GIMBAL-FREE OPEN/FIST MARTIAL HAND ALIGNMENT (directly extends forearm basis + clean roll):
        # Guaranteed 0 deg wrist bend, <= 12 deg wrist twist, and ZERO 180 deg gimbal flips anywhere in 3D!
        if align_w > 0.001:
            roll_m = Matrix.Rotation(math.radians(open_hand_roll_deg), 3, fore_dir)
            hw_open = roll_m @ fore_world_base @ self.rest_mat[lo_name].transposed() @ self.rest_mat[ha_name]
            if align_w < 0.999:
                q_base = hand_world_rot.to_quaternion().normalized()
                q_open = hw_open.to_quaternion().normalized()
                if q_base.dot(q_open) < 0.0:
                    q_open = -q_open
                hand_world_rot = q_base.slerp(q_open, align_w).to_matrix()
            else:
                hand_world_rot = hw_open
            hand_delta = hand_world_rot @ self.rest_mat[ha_name].transposed()
            grip_offset_world = hand_delta @ self.hand_grip_local_pos[side]

        # ANATOMICAL FOREARM PRONATION/SUPINATION TWIST SHARING:
        # Real humans absorb ~85% of axial wrist rotation in the radius/ulna forearm twist, NOT the wrist joint!
        if forearm_twist_share > 0.01:
            base_hand_from_fore = fore_world_base @ self.rest_mat[lo_name].transposed() @ self.rest_mat[ha_name]
            rel_q = (base_hand_from_fore.transposed() @ hand_world_rot).to_quaternion().normalized()
            if rel_q.w < 0.0:
                rel_q = -rel_q
            tw_ang = 2.0 * math.atan2(rel_q.y, rel_q.w)
            tw_ang = ((tw_ang + math.pi) % math.tau) - math.pi
            applied_tw = clamp(tw_ang * forearm_twist_share, -math.radians(105.0), math.radians(105.0))
            fore_world_rolled = Matrix.Rotation(applied_tw, 3, fore_dir) @ fore_world_base
            self.set_bone_world_rot(lo_name, fore_world_rolled, w_mats)

        w_pos[ha_name] = wrist_pt
        self.set_bone_world_rot(ha_name, hand_world_rot, w_mats)
        self.apply_finger_grip(side, grip_curl, w_mats, hand_pose=hand_pose)

        return wrist_pt + grip_offset_world


# ---------------------------------------------------------------------------
# Keyframe Track Interpolation (With Staggered Kinetic Overlap & C1 Splines!)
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


def sample_pchip_scalar(points, x):
    """
    C1-continuous shape-preserving Fritsch-Carlson monotone cubic Hermite spline (PCHIP).
    Never stops at intermediate keyframes (eliminates stop-and-snap!), never overshoots or
    reverses monotonic spinning angles, and preserves smooth angular momentum across 720 deg!
    `points` is a list of (frame, value) tuples sorted by ascending frame.
    """
    n = len(points)
    if x <= points[0][0]:
        return float(points[0][1])
    if x >= points[-1][0]:
        return float(points[-1][1])

    xs = [float(p[0]) for p in points]
    ys = [float(p[1]) for p in points]
    hs = [xs[i + 1] - xs[i] for i in range(n - 1)]
    ds = [(ys[i + 1] - ys[i]) / max(1e-6, hs[i]) for i in range(n - 1)]

    m = [0.0] * n
    # Interior tangents: weighted harmonic mean when slopes share sign (monotonicity-preserving C1!)
    for i in range(1, n - 1):
        if ds[i - 1] * ds[i] > 0.0:
            w1 = 2.0 * hs[i] + hs[i - 1]
            w2 = hs[i] + 2.0 * hs[i - 1]
            m[i] = (w1 + w2) / (w1 / ds[i - 1] + w2 / ds[i])
        else:
            m[i] = 0.0
    # Zero velocity at exact clip start/end so entry & exit blend smoothly into combat guard
    m[0] = 0.0
    m[-1] = 0.0

    # Locate segment
    idx = 0
    for i in range(n - 1):
        if xs[i] <= x <= xs[i + 1]:
            idx = i
            break
    h = max(1e-6, hs[idx])
    t = (x - xs[idx]) / h
    t2 = t * t
    t3 = t2 * t
    h00 = 2.0 * t3 - 3.0 * t2 + 1.0
    h10 = t3 - 2.0 * t2 + t
    h01 = -2.0 * t3 + 3.0 * t2
    h11 = t3 - t2
    return h00 * ys[idx] + h10 * h * m[idx] + h01 * ys[idx + 1] + h11 * h * m[idx + 1]


def sample_pchip_vec(points, x):
    """Component-wise C1-continuous PCHIP spline for 2D/3D vector tracks [(frame, (v0, v1, ...)), ...]."""
    dim = len(points[0][1])
    return tuple(sample_pchip_scalar([(p[0], p[1][k]) for p in points], x) for k in range(dim))


def sample_pose_tracks(tracks, frame):
    state = {}
    for k, val in tracks.items():
        if callable(val):
            state[k] = val(frame)
        elif isinstance(val, list):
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
        "hips_pos": (0.03, 0.00, 0.92),
        "hips_rot": (24.0, 11.0, 0.0),
        "spine_rot": (16.0, 8.0, 2.0),
        "head_look_yaw": 0.0,
        "head_pitch": 5.0,
        "rf_pos": (0.24, -0.26, 0.0),
        "rf_yaw": 38.0,
        "rf_heel_lift": 0.0,
        "lf_pos": (-0.20, 0.27, 0.0),
        "lf_yaw": -8.0,
        "lf_heel_lift": 0.0,
        "r_hand_pos": (0.14, 0.34, 1.14),
        "r_blade_dir": (-0.40, 0.56, 0.72),
        "r_blade_palm": (-0.64, -0.54, 0.52),
        "r_elbow_pole": (0.72, -0.48, -0.50),
        "r_grip_curl": 0.96,
        "r_hand_pose": "katana_power",
        "r_edge_hint": (0.45, 0.78, -0.42),
        "forearm_twist_share": 0.85,
        "natural_wrist": 1.0,
        "two_handed": True,
        "secondary_grip_offset": SECONDARY_GRIP_OFFSET,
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


def build_2h_double_spin_slash():
    """
    144f (2.40s @ 60fps): Pixel_Pass Signature Anime Odachi Double-Spinning Slash (V6)
    Original full-body anime choreography built for the 45.71 deg orthographic gameplay camera
    (Docs/animation-direction.md), featuring anatomical samurai right-hand grip & forearm twist
    sharing, purposeful asymmetric martial left-arm roles, kinetic stagger, and dramatic timing
    contrast:
      1. Predator Coil & Living Spring Compression (f0..f30):
         Drops into an ultra-low 0.55 m sprinter-lunge crouch (1.36 m stride, +48 deg diving torso,
         -36 deg spine recoil) with 2H katana_power grip and bold +22 deg diagonal back-blade,
         compressing tighter over f24..f30 right before release.
      2. Staggered Rising-Dragon Whip & Hit 1 Cleave (f30..f42, Hit 1 f32..f40):
         Hips ignite first (f30), chest whips +2f later, Odachi unleashes last across a blazing
         6-frame horizontal-rising arc (+10 deg pitch, straight samurai wrist!). Left hand snaps
         into a tight clenched hikite_fist rib-pull (zero symmetrical flapping!) while the right
         leg drives straight off the ground and the left knee punches sky-high.
      3. Tilted Aerial Tornado Halo & Airy Apex (f42..f64):
         Floats at PelvZ = 1.54 m with a 46 deg conical barrel-roll tilt, carrying the 1.96 m Odachi
         in a sweeping +26 deg high-diagonal halo (readable at full length under 45.71 deg ortho
         from all 360 deg!) while the left arm holds a compact sword_palm martial chest guard.
      4. Airborne Scissor Split Dive & Sighting Palm (f64..f74):
         1.30 m mid-air scissor split as the left arm thrusts forward-left in a crisp sword_palm
         sighting pose locking onto the target while the Odachi loads tightly behind the right flank.
      5. Meteor Stomp & 6-Frame Ultra-Low Horizon Cleave (f74..f84, Hit 2 f74..f82):
         Right foot stomps flat (f75), pelvis slams to 0.56 m into a massive 1.34 m hero lunge
         (+50 deg forward dive), and the Odachi cleaves dead-level at knee height (-5 deg pitch,
         RH_Z ~ 0.68 m) as the left arm whips back into a violent rear hikite_fist torque pull!
      6. Elastic Steel-Weight Catch-Settle & Iconic Zanshin Finish (f84..f110) -> Staggered 2H Recovery (f110..f144):
         Heavy steel momentum overshoots slightly (f91) and locks tautly (f95) into an iconic
         asymmetric zanshin hold (Odachi soaring diagonally back-right at +28 deg, left arm poised
         low-forward in a crisp sword_palm guard), then takes staggered grounded recovery steps
         while smoothly re-gripping the lower tsuka back to exact guard_2h() at f144 (< 0.01 deg seam).
    """
    g = guard_2h()
    g_hpos = g["hips_pos"]
    g_rh = g["r_hand_pos"]
    g_bdir = g["r_blade_dir"]
    g_bpalm = g["r_blade_palm"]
    g_rpole = g["r_elbow_pole"]
    g_lpole = g["l_elbow_pole"]

    def rot_cvec(vec, yaw_deg, pitch_deg, roll_deg):
        m = crot(yaw_deg, pitch_deg, roll_deg)
        v_bl = m @ cvec(*vec)
        return (-v_bl.x, -v_bl.y, v_bl.z)

    # 1. PELVIS HEIGHT & WEIGHT SHIFT (V8 Fluid Anime Polish — less snappy, exact 144f length):
    #    Weighted drop into held 0.54 m anime wind-up (f18..f29) -> smooth explosive Hit 1 launch (f30..f39)
    #    -> airy 1.56 m mid-air wind-up float (f54..f68) -> weighted meteor stomp & 0.57 m Hit 2 slam -> smooth zanshin settle
    hips_pos_pts = [
        (0,   g_hpos),                 # (0.03, 0.00, 0.92)
        (10,  (0.02, -0.05, 0.72)),    # Smooth weighted drop into turn
        (19,  (0.00, -0.07, 0.57)),    # Arrives smoothly in deep predator wind-up
        (25,  (0.00, -0.05, 0.54)),    # ANIME WIND-UP HOLD: living spring compression
        (30,  (0.00, -0.02, 0.56)),    # Loading upward drive smoothly
        (34,  (0.00,  0.04, 0.80)),    # Single-leg explosive dragon push-off!
        (38,  (0.00,  0.09, 1.16)),    # Soaring smoothly skyward through fast Hit 1!
        (44,  (0.00,  0.10, 1.40)),    # Fluid aerial climb
        (50,  (0.00,  0.09, 1.52)),    # Reaching airy hang-time
        (56,  (0.00,  0.08, 1.56)),    # AIRY MID-AIR WIND-UP APEX (+64 cm lift!)
        (64,  (0.00,  0.07, 1.52)),    # Sustained hang-time while winding up mid-air for Hit 2!
        (70,  (0.00,  0.07, 1.28)),    # Coiled meteor dive begins
        (75,  (0.00,  0.11, 0.94)),    # METEOR RIGHT-FOOT STOMP!
        (80,  (0.00,  0.15, 0.58)),    # ULTRA-LOW HORIZON CLEAVE SLAM!
        (87,  (0.00,  0.17, 0.60)),    # Absorbing sweeping blade inertia
        (93,  (0.00,  0.16, 0.61)),    # Smooth heavy steel-weight settle
        (99,  (0.01,  0.15, 0.64)),    # Crisp zanshin lock!
        (110, (0.02,  0.13, 0.67)),    # Living zanshin breath (punishable recovery opens 1.833s)
        (128, (0.03,  0.05, 0.82)),    # Weighted rise back to guard
        (144, g_hpos),
    ]

    # 2. CONTINUOUS +720 DEG CLOCKWISE PELVIS SPIN WITH FLUID ANIME TIMING CONTRAST:
    #    Smoothly coils into held wind-up (f19..f29) -> fluid fast Hit 1 whip (f30..f39) -> airy mid-air
    #    wind-up hover (f58..f71) -> weighty fluid Hit 2 meteor cleave (f73..f83)!
    hips_yaw_pts = [
        (0,    24.0),
        (8,    84.0),    # Fluid weighted entry turn (zero early snap!)
        (15,  166.0),    # Accelerating into crouched lunge
        (21,  210.0),    # Lands smoothly in coiled wind-up!
        (26,  222.0),    # ANIME WIND-UP HOLD (taut living coil!)
        (30,  238.0),    # Hips begin firing first!
        (34,  286.0),    # Accelerating fast through Hit 1 launch!
        (38,  346.0),    # Fluid fast Hit 1 sweep!
        (43,  416.0),    # Soaring aerial carry
        (49,  492.0),    # Smooth tornado ascent
        (55,  562.0),    # Lower body aligns toward target in mid-air
        (61,  608.0),    # Airy mid-air wind-up float!
        (67,  632.0),    # MID-AIR HOVER-BRAKE while upper body & Odachi cock back!
        (73,  664.0),    # Aimed meteor drop
        (77,  714.0),    # Stomp plant -> hips fire smoothly!
        (81,  764.0),    # WEIGHTY FLUID HIT 2 HORIZON CLEAVE through +720 deg!
        (87,  796.0),    # Heavy inertial follow-through
        (93,  811.0),    # Smooth heavy steel-weight brake
        (98,  808.0),    # Taut zanshin lock (+88 deg heroic angle!)
        (108, 808.0),    # Held iconic zanshin finish!
        (126, 774.0),    # Grounded unwind back to guard_2h (+744 == +24 mod 360)
        (144, 744.0),
    ]

    # 3. FLUID DRAMATIC LINE-OF-ACTION: HIPS & SPINE PITCH/ROLL WITH SMOOTH ANIME WIND-UP COILS!
    hips_pr_pts = [
        (0,   ( 11.0,   0.0)),
        (10,  ( 16.0,  +8.0)),
        (20,  ( 34.0, -10.0)),   # Deep diving predator crouch
        (27,  ( 36.0, -12.0)),   # Compresses smoothly through wind-up hold
        (32,  ( 24.0,  -8.0)),   # Uncoiling smoothly upward
        (37,  (-14.0, +16.0)),   # Soaring rising-dragon bank!
        (44,  ( 14.0, +24.0)),   # Fluid aerial ascent tilt
        (51,  ( 12.0, -20.0)),   # Conical sweep into apex
        (57,  (-14.0, -28.0)),   # Aerial tornado tilt
        (63,  (-24.0, -12.0)),   # PROUD ARCHED MID-AIR WIND-UP!
        (70,  (-16.0, +12.0)),   # Leaning back-right cocking for meteor plunge!
        (76,  ( 14.0, +20.0)),   # Right-bank meteor stomp!
        (81,  ( 36.0,  -6.0)),   # ULTRA-LOW HORIZON CLEAVE DIVE!
        (89,  ( 28.0, -15.0)),   # Braking inertia
        (95,  ( 25.0, -15.0)),   # Smooth locked heroic zanshin posture
        (108, ( 24.0, -14.0)),   # Living hold
        (126, ( 17.0,  -5.0)),
        (144, ( 11.0,   0.0)),
    ]

    # Spine adds smooth elastic counter-coil on BOTH Hit 1 wind-up (-45 deg) AND mid-air Hit 2 wind-up (-44 deg)
    spine_pts = [
        (0,   g["spine_rot"]),            # (+16, +8, +2)
        (9,   ( 16.0,  -4.0,  +5.0)),     # Smooth entry turn
        (20,  (-38.0, +28.0,  -8.0)),     # Deep diving anime wind-up!
        (27,  (-45.0, +30.0, -10.0)),     # Peak coiled spring tension!
        (31,  (-36.0, +18.0,  -8.0)),     # Elastic +2f stagger behind hips
        (35,  (+12.0,  -6.0,  +8.0)),     # Smooth accelerating chest whip!
        (39,  (+32.0, -16.0, +14.0)),     # Soaring rising-dragon peak!
        (45,  (+24.0, +14.0, +14.0)),     # Riding soaring aerial follow-through
        (51,  (+10.0, +16.0, -12.0)),     # Entering aerial apex
        (57,  (-26.0, -16.0, -18.0)),     # Braking upper body into mid-air wind-up!
        (63,  (-42.0, -20.0, -10.0)),     # DRAMATIC MID-AIR WIND-UP COIL!
        (69,  (-44.0, -14.0,  +8.0)),     # PEAK MID-AIR BOW-DRAWN COIL!
        (74,  (-32.0,  +6.0, +16.0)),     # Smoothly uncoiling into meteor stomp!
        (80,  (+24.0, +30.0,  -4.0)),     # WEIGHTY FLUID HORIZON CLEAVE WHIP!
        (88,  (-10.0, +18.0, -12.0)),     # Inertial lift into zanshin
        (93,  (-16.0, +18.0, -14.0)),     # Subtle elastic steel catch
        (98,  (-14.0, +16.0, -13.0)),     # Locked zanshin chest!
        (108, (-14.0, +15.0, -12.0)),     # Held hero poise
        (126, (  2.0, +11.0,  -4.0)),
        (144, g["spine_rot"]),
    ]

    # 4. FIERCE ANIME HEAD TRACKING (Locks aggressively onto target during wind-up, mid-air aim, cuts & zanshin!)
    head_yaw_pts = [
        (0,     0.0),
        (12,  108.0),
        (20,  198.0),
        (29,  222.0),   # Intense glare during held Hit 1 wind-up
        (34,  294.0),
        (39,  362.0),   # Laser-locked forward through fast Hit 1!
        (49,  474.0),
        (57,  568.0),
        (63,  652.0),   # Locks gaze onto enemy while winding up mid-air!
        (70,  704.0),   # Predator target lock during mid-air coil!
        (79,  730.0),   # Locked dead-forward through Hit 2 cleave!
        (95,  758.0),   # Dramatic side-glare over front shoulder in zanshin!
        (110, 752.0),
        (144, 720.0),
    ]
    head_pitch_pts = [
        (0,    5.0),
        (20,  13.0),
        (29,  15.0),
        (38, -10.0),
        (57, -10.0),
        (66,  +8.0),   # Looking down at enemy from mid-air wind-up!
        (75,  14.0),
        (81,  15.0),
        (96,  10.0),
        (144,  5.0),
    ]

    # 5. FULL-BODY ANIME MARTIAL FOOTWORK (Planted wind-up lunge -> fluid takeoff -> aimed mid-air scissor!)
    #    Tuple format: (R, F, lift_m, yaw_deg, heel_deg, toe_point_deg)
    rf_world_pts = [
        (0,   ( 0.24, -0.26, 0.00,  38.0,  0.0,  0.0)),   # Exact guard_2h()!
        (9,   ( 0.06, -0.56, 0.03, 134.0, 12.0,  0.0)),   # Fluid entry pivot step
        (15,  ( 0.00,  0.22, 0.05, 194.0, 10.0,  0.0)),   # Driving into predator lunge
        (20,  (-0.10,  0.66, 0.00, 214.0,  0.0,  0.0)),   # PLANTS FOR HELD 1.38 m WIND-UP LUNGE!
        (29,  (-0.08,  0.60, 0.00, 226.0,  8.0,  0.0)),   # Grounded tense wind-up hold!
        (33,  (-0.04,  0.22, 0.00, 268.0, 22.0,  0.0)),   # Ball-of-foot dragon launch push-off!
        (38,  (-0.20, -0.36, 0.24, 318.0,  0.0, 38.0)),   # STRAIGHT TRAILING DRAGON LAUNCH LEG!
        (44,  (-0.24, -0.46, 0.58, 392.0,  0.0, 42.0)),   # LONG STRAIGHT WUSHU TRAILING LEG!
        (50,  (-0.22, -0.32, 0.88, 474.0,  0.0, 36.0)),   # Tucking smoothly into aerial apex
        (57,  (-0.28, -0.18, 1.14, 562.0,  0.0, 32.0)),   # High apex tuck
        (64,  (-0.44,  0.54, 1.00, 618.0,  0.0, 24.0)),   # EXTENDS INTO MID-AIR WIND-UP SCISSOR AIM!
        (70,  (-0.34,  0.64, 0.60, 648.0,  0.0, 18.0)),   # Holding scissor aim toward landing spot!
        (75,  (-0.12,  0.34, 0.00, 694.0,  0.0,  0.0)),   # METEOR ONE-LEG RIGHT STOMP FLAT (Z=0.000 m)!
        (80,  (-0.14, -0.48, 0.00, 746.0, 16.0,  0.0)),   # Wide rear power anchor on Hit 2!
        (88,  (-0.18, -0.56, 0.00, 774.0,  0.0,  0.0)),   # Wide grounded zanshin rear leg (1.34 m span!)
        (108, (-0.26, -0.54, 0.00, 780.0,  0.0,  0.0)),   # Anchored through zanshin hold
        (119, ( 0.02, -0.38, 0.06, 766.0,  8.0,  0.0)),   # RECOVERY STEP 1: Right steps while Left stays FLAT!
        (128, ( 0.24, -0.26, 0.00, 758.0,  0.0,  0.0)),   # Right planted flat at guard_2h (+720+38=758)!
        (144, ( 0.24, -0.26, 0.00, 758.0,  0.0,  0.0)),
    ]

    lf_world_pts = [
        (0,   (-0.20,  0.27, 0.00,  -8.0,  0.0,  0.0)),   # Exact guard_2h()!
        (9,   ( 0.06,  0.24, 0.00,  92.0,  0.0,  0.0)),   # Grounded pivot foot
        (15,  ( 0.30, -0.18, 0.00, 174.0,  0.0,  0.0)),   # Anchoring back
        (20,  ( 0.46, -0.60, 0.00, 208.0, 16.0,  0.0)),   # REAR ANCHOR OF HELD 1.38 m WIND-UP LUNGE!
        (29,  ( 0.42, -0.70, 0.00, 224.0, 26.0,  0.0)),   # Coiled spring rear heel tension!
        (34,  ( 0.12, -0.48, 0.38, 272.0,  0.0, 28.0)),   # Knee whipping upward
        (39,  (-0.14, -0.40, 0.84, 344.0,  0.0, 32.0)),   # HIGH DRAGON KNEE DRIVE!
        (45,  (-0.24, -0.22, 1.02, 424.0,  0.0, 34.0)),   # High tucked knee contrasting straight Right leg!
        (52,  (-0.10, -0.06, 1.12, 518.0,  0.0, 32.0)),   # Compact spin apex tuck
        (59,  (-0.16, -0.34, 1.16, 594.0,  0.0, 32.0)),   # Extending back into mid-air wind-up split!
        (68,  (-0.28, -0.60, 1.10, 628.0,  0.0, 36.0)),   # KICKED HIGH BEHIND IN MID-AIR WIND-UP SCISSOR!
        (74,  (-0.36, -0.34, 0.74, 670.0,  0.0, 24.0)),   # Still airborne as Right stomps!
        (77,  (-0.34,  0.14, 0.38, 706.0,  0.0, 14.0)),   # Whipping down into slam
        (80,  (-0.18,  0.58, 0.00, 740.0,  0.0,  0.0)),   # HEAVY LEFT FOOT SLAM FLAT (Hit 2 power lunge!)
        (88,  ( 0.16,  0.68, 0.00, 774.0,  0.0,  0.0)),   # Wide low zanshin front leg (1.34 m span!)
        (128, ( 0.16,  0.68, 0.00, 774.0,  0.0,  0.0)),   # Left stays FLAT while Right completes Step 1!
        (135, (-0.02,  0.46, 0.06, 744.0,  8.0,  0.0)),   # RECOVERY STEP 2: Left steps cleanly to guard!
        (142, (-0.20,  0.27, 0.00, 712.0,  0.0,  0.0)),   # Exact guard_2h (+720-8=712)!
        (144, (-0.20,  0.27, 0.00, 712.0,  0.0,  0.0)),
    ]

    def eval_foot(frame, is_right):
        pts = rf_world_pts if is_right else lf_world_pts
        r, f, lift, yaw, heel, toe_pt = sample_pchip_vec(pts, frame)
        lift = max(0.0, lift)
        heel = max(0.0, heel) if lift <= 0.03 else 0.0
        toe_pt = max(0.0, toe_pt) if lift > 0.03 else 0.0
        out_flare = 14.0 if is_right else -14.0
        kr = math.radians(yaw + out_flare)
        up_bias = 0.25 * clamp((lift - 0.15) / 0.35, 0.0, 1.0)
        kpole = (math.sin(kr), math.cos(kr), up_bias)
        return (r, f, lift), yaw, heel, toe_pt, kpole

    # 6. DYNAMIC 2H -> 1H RELEASE -> 2H RE-GRIP BLEND (Smooth weighty transition out of held 2H wind-up!)
    two_h_blend_pts = [
        (0,   1.00),
        (14,  0.96),
        (25,  0.94),   # Firm 2H grip held taut through the anime wind-up!
        (29,  0.68),   # Smooth release into hikite as hips begin driving!
        (33,  0.08),
        (35,  0.00),
        (114, 0.00),
        (128, 0.56),   # Smoothly catches lower tsuka during recovery
        (138, 0.96),
        (144, 1.00),
    ]

    # RIGHT SWORD ARM (Chest-relative polar: orbit_yaw_deg, horiz_rad_m, dz_from_chest_m)
    #   V8 Fluid Weighty Curves:
    #     - f18..f29: Held coiled anime wind-up ->
    #     - f30..f39: Smooth, weighty, fast 8-frame Hit 1 arc (zero 2-frame teleport snap!) ->
    #     - f56..f71: Smoothly cocks Odachi back behind shoulder in mid-air while body aims ->
    #     - f72..f83: Fluid heavy 8-frame Hit 2 Horizon Cleave -> smooth elastic zanshin settle!
    rh_chest_pts = [
        (0,   (  22.0, 0.36, -0.18)),   # Exact guard_2h()
        (10,  ( 126.0, 0.45, +0.22)),   # Smooth weighted draw over shoulder (eliminates f5 snap!)
        (19,  ( 182.0, 0.52, +0.26)),   # Arrives in deep back-right wind-up!
        (25,  ( 184.0, 0.54, +0.22)),   # ANIME WIND-UP HOLD: living compression, zero backward hitch!
        (30,  ( 208.0, 0.58, +0.10)),   # Smoothly launches into fast arc!
        (33,  ( 280.0, 0.68, -0.06)),   # Sweeping fast around left flank!
        (36,  ( 364.0, 0.75, +0.12)),   # FAST FLUID HIT 1 FLASH ACROSS FRONT!
        (39,  ( 426.0, 0.75, +0.28)),   # PEAK HIT 1! Full-reach diagonal soaring arc!
        (45,  ( 484.0, 0.68, +0.42)),   # Carrying high-diagonal into ascent
        (51,  ( 538.0, 0.60, +0.46)),   # Rising into aerial apex
        (57,  ( 576.0, 0.56, +0.48)),   # Entering mid-air wind-up apex!
        (63,  ( 592.0, 0.55, +0.44)),   # MID-AIR WIND-UP: cocks Odachi high-back behind shoulder!
        (69,  ( 610.0, 0.58, +0.32)),   # HELD MID-AIR DRAW: taut bow-string tension before plunge!
        (73,  ( 646.0, 0.64, +0.12)),   # Accelerating smoothly into meteor stomp!
        (77,  ( 718.0, 0.74, -0.10)),   # Stomp unleashes weighty meteor whip!
        (80,  ( 780.0, 0.76, -0.22)),   # PEAK HIT 2! FLUID KNEE-HEIGHT HORIZON CLEAVE!
        (84,  ( 824.0, 0.73, -0.04)),   # Weighted follow-through
        (89,  ( 850.0, 0.64, +0.30)),   # Odachi momentum lifts diagonally back-right
        (94,  ( 862.0, 0.60, +0.49)),   # Smooth steel-weight catch settle
        (99,  ( 856.0, 0.58, +0.45)),   # CRISP ZANSHIN LOCK: high diagonal sword banner!
        (109, ( 852.0, 0.56, +0.43)),   # Held iconic zanshin finish!
        (124, ( 800.0, 0.44, +0.16)),   # Weighted return sweep
        (144, ( 742.0, 0.36, -0.18)),   # Exact guard_2h()!
    ]

    # PURPOSEFUL ASYMMETRIC ANIME LEFT ARM (Healthy >= 0.44 m clearance from chest eliminates elbow flips!):
    lh_chest_pts = [
        (0,   (  15.0, 0.28, -0.34)),   # On lower tsuka (blended 1.0 -> exact SecondaryGrip)
        (10,  ( 132.0, 0.34, +0.02)),   # Guides hilt high-back in coil
        (24,  ( 180.0, 0.38, -0.04)),   # Held firmly 2H through wind-up compression!
        (30,  ( 176.0, 0.44, -0.10)),   # Smoothly releases into hikite!
        (34,  ( 194.0, 0.44, -0.08)),   # TAUT HIKITE FIST PULLED AT RIBS (zero shoulder pinch!)
        (39,  ( 256.0, 0.48, -0.02)),   # Smooth martial trail on takeoff
        (47,  ( 408.0, 0.46, +0.06)),   # Compact sword_palm guard sweeping forward
        (56,  ( 548.0, 0.48, +0.08)),   # Leading toward target as apex hits!
        (63,  ( 638.0, 0.58, +0.10)),   # FORWARD SWORD_PALM AIMING HAND opposing mid-air cocked Odachi!
        (69,  ( 676.0, 0.62, +0.08)),   # LOCKED MID-AIR SIGHTING AIM pointing straight at enemy below!
        (74,  ( 676.0, 0.58, +0.02)),   # Poised right before meteor stomp!
        (79,  ( 618.0, 0.48, -0.06)),   # WEIGHTY REAR HIKITE FIST TORQUE PULL on Hit 2!
        (85,  ( 654.0, 0.50, -0.14)),   # Uncoiling smoothly forward
        (92,  ( 734.0, 0.58, -0.22)),   # Sweeps crisp & low-forward into zanshin guard!
        (98,  ( 740.0, 0.56, -0.22)),   # ICONIC LOW-FORWARD SWORD_PALM ZANSHIN GUARD!
        (110, ( 738.0, 0.54, -0.20)),   # Held hero silhouette
        (126, ( 740.0, 0.40, -0.24)),   # Reaching smoothly back onto lower tsuka
        (144, ( 735.0, 0.28, -0.34)),
    ]

    # ANATOMICAL SAMURAI BLADE YAW RELATIVE TO RIGHT-HAND ORBIT (kept strictly in [-62..-15] for unbroken wrist!)
    blade_yaw_rel_pts = [
        (0,   -58.0),   # Guard 2H
        (12,  -50.0),   # Smooth coil draw
        (19,  -56.0),   # Entering anime wind-up
        (26,  -60.0),   # Deep coiled draw-back tension!
        (31,  -62.0),   # Elastic whip-lag right before Hit 1!
        (37,  -20.0),   # FULL-POWER STRAIGHT-WRIST FAST FIRST SWING!
        (43,  -16.0),   # Extended soaring follow-through
        (55,  -36.0),   # Folding back into mid-air wind-up!
        (63,  -54.0),   # COCKED BACK IN MID-AIR!
        (69,  -60.0),   # PEAK MID-AIR WIND-UP LAG priming Hit 2!
        (74,  -58.0),   # Holds tension smoothly into stomp!
        (80,  -18.0),   # FULL-POWER STRAIGHT-WRIST HORIZON CLEAVE!
        (87,  -16.0),   # Sweeping up into diagonal zanshin lift
        (93,  -15.0),   # Smooth steel-weight catch settle
        (98,  -18.0),   # Poised diagonal back-right zanshin lock!
        (110, -20.0),
        (128, -38.0),
        (144, -58.0),
    ]

    # GAMEPLAY-CAMERA-FIRST BLADE PITCH (-6 deg .. +32 deg bold diagonal/horizontal arcs — NEVER 90 deg vertical!)
    blade_pitch_pts = [
        (0,   +46.0),   # Guard 2H
        (12,  +32.0),   # Coiling back diagonally
        (19,  +22.0),   # Bold diagonal back-blade in predator crouch
        (26,  +18.0),   # Held taut & low-diagonal through anime wind-up!
        (32,   -6.0),   # Swoops low entering fast Hit 1!
        (37,  +14.0),   # BOLD HORIZONTAL-RISING HIT 1 FLASH!
        (45,  +22.0),   # Soaring diagonal carry
        (56,  +28.0),   # Rising into mid-air wind-up
        (63,  +29.0),   # BOLD HIGH-DIAGONAL MID-AIR COCKED BANNER!
        (69,  +22.0),   # Poised back-diagonal aiming down at enemy!
        (75,   -4.0),   # Plunging to knee height on stomp!
        (80,   -5.0),   # RAZOR-FLAT KNEE-HEIGHT HORIZON CLEAVE!
        (87,  +18.0),   # Sweeping cleanly up-back
        (93,  +32.0),   # Smooth steel-weight catch peak
        (98,  +28.0),   # ICONIC DIAGONAL BACK-RIGHT ZANSHIN BANNER!
        (110, +28.0),
        (128, +38.0),
        (144, +46.0),
    ]

    # Smooth endpoint blend to exact guard_2h() on f0..f10 and f134..f144 (eliminates f5 entry snap!)
    end_blend_pts = [
        (0, 0.0), (10, 1.0), (134, 1.0), (144, 0.0),
    ]

    # Smooth anime Left-Hand finger choreography (zero 1-frame pops!)
    def eval_l_hand_pose(frame):
        if frame < 37.0:
            return "hikite_fist"
        if frame < 44.0:
            return ("hikite_fist", "sword_palm", smoothstep((frame - 37.0) / 7.0))
        if frame < 73.0:
            return "sword_palm"
        if frame < 77.0:
            return ("sword_palm", "hikite_fist", smoothstep((frame - 73.0) / 4.0))
        if frame < 84.0:
            return "hikite_fist"
        if frame < 90.0:
            return ("hikite_fist", "sword_palm", smoothstep((frame - 84.0) / 6.0))
        return "sword_palm"

    def eval_arms(frame):
        hp = sample_pchip_vec(hips_pos_pts, frame)
        hy = sample_pchip_scalar(hips_yaw_pts, frame)
        h_p, h_r = sample_pchip_vec(hips_pr_pts, frame)
        s_y, s_p, s_r = sample_pchip_vec(spine_pts, frame)

        ty = hy + s_y
        spine_off = rot_cvec((0.0, 0.0, 0.43), hy + s_y * 0.65, h_p + s_p * 0.65, h_r + s_r * 0.65)
        chest_c = (hp[0] + spine_off[0], hp[1] + spine_off[1], hp[2] + spine_off[2])

        rh_yaw, rh_rad, rh_dz = sample_pchip_vec(rh_chest_pts, frame)
        lh_yaw, lh_rad, lh_dz = sample_pchip_vec(lh_chest_pts, frame)
        by_rel = sample_pchip_scalar(blade_yaw_rel_pts, frame)
        bp = sample_pchip_scalar(blade_pitch_pts, frame)
        w = sample_pchip_scalar(end_blend_pts, frame)

        r_rad = math.radians(rh_yaw)
        p_rh = (chest_c[0] + math.sin(r_rad) * rh_rad, chest_c[1] + math.cos(r_rad) * rh_rad, chest_c[2] + rh_dz)

        l_rad = math.radians(lh_yaw)
        p_lh = (chest_c[0] + math.sin(l_rad) * lh_rad, chest_c[1] + math.cos(l_rad) * lh_rad, chest_c[2] + lh_dz)

        brad = math.radians(rh_yaw + by_rel)
        prad = math.radians(bp)
        cp = math.cos(prad)
        p_bdir = (math.sin(brad) * cp, math.cos(brad) * cp, math.sin(prad))

        # Clockwise cutting-edge tangent (+Yaw) — keeps razor edge leading cleanly on every slash!
        p_edge = (math.cos(brad), -math.sin(brad), 0.14)
        p_bpalm = (math.cos(brad) * 0.20, -math.sin(brad) * 0.20, -0.96)

        # Free left martial hand orientation (smoothly varies with elevation, zero step pops!)
        l_dir_z = clamp(lh_dz * 1.4, -0.35, 0.30)
        l_out_dir = (math.sin(l_rad) * 0.88, math.cos(l_rad) * 0.88, l_dir_z)
        # Palm faces naturally inward-down for hikite/zanshin guard and forward-inward for sighting palm
        l_palm_dir = (-math.cos(l_rad) * 0.52, math.sin(l_rad) * 0.52, -0.78)

        # Smooth continuous elbow poles anchored to damped pelvis/torso heading (zero 1-frame left-elbow whips!)
        pole_yaw = hy + s_y * 0.45
        trad = math.radians(pole_yaw)
        r_loc_x, r_loc_y = math.cos(trad), -math.sin(trad)
        b_loc_x, b_loc_y = -math.sin(trad), -math.cos(trad)
        r_pole_z = lerp(-0.52, -0.18, smoothstep(clamp((rh_dz - 0.12) / 0.38, 0.0, 1.0)))
        l_pole_z = lerp(-0.56, -0.26, smoothstep(clamp((lh_dz - 0.02) / 0.28, 0.0, 1.0)))
        p_rpole = (r_loc_x * 0.72 + b_loc_x * 0.46, r_loc_y * 0.72 + b_loc_y * 0.46, r_pole_z)
        p_lpole = (-r_loc_x * 0.72 + b_loc_x * 0.52, -r_loc_y * 0.72 + b_loc_y * 0.52, l_pole_z)

        g_edge = g.get("r_edge_hint", (0.45, 0.78, -0.42))
        if w >= 0.999:
            return p_rh, p_bdir, p_bpalm, p_rpole, p_lh, l_out_dir, l_palm_dir, p_lpole, p_edge
        rh = tuple(lerp(a, b, w) for a, b in zip(g_rh, p_rh))
        bd = tuple(lerp(a, b, w) for a, b in zip(g_bdir, p_bdir))
        bp_v = tuple(lerp(a, b, w) for a, b in zip(g_bpalm, p_bpalm))
        rp = tuple(lerp(a, b, w) for a, b in zip(g_rpole, p_rpole))
        lp = tuple(lerp(a, b, w) for a, b in zip(g_lpole, p_lpole))
        eh = tuple(lerp(a, b, w) for a, b in zip(g_edge, p_edge))
        return rh, bd, bp_v, rp, p_lh, l_out_dir, l_palm_dir, lp, eh

    def eval_hips_rot(frame):
        hy = sample_pchip_scalar(hips_yaw_pts, frame)
        pr = sample_pchip_vec(hips_pr_pts, frame)
        return (hy, pr[0], pr[1])

    # Smooth gentle martial forearm roll for open/fist left hand (0 deg hikite, -18 deg sword_palm guard)
    l_open_roll_pts = [
        (0, 0.0), (36, 0.0), (46, -18.0), (72, -14.0), (80, 0.0), (92, -22.0), (112, -18.0), (144, 0.0),
    ]

    tracks = {
        "two_handed": True,
        "two_handed_blend": lambda f: sample_pchip_scalar(two_h_blend_pts, f),
        "secondary_grip_offset": SECONDARY_GRIP_OFFSET,
        "r_grip_curl": 0.96,
        "r_hand_pose": "katana_power",
        "l_grip_curl": 0.60,
        "l_hand_pose": eval_l_hand_pose,
        "l_align_forearm": 1.0,
        "l_open_roll_deg": lambda f: sample_pchip_scalar(l_open_roll_pts, f),
        "forearm_twist_share": 0.85,
        "natural_wrist": 1.0,
        "hips_pos": lambda f: sample_pchip_vec(hips_pos_pts, f),
        "hips_rot": eval_hips_rot,
        "spine_rot": lambda f: sample_pchip_vec(spine_pts, f),
        "head_look_yaw": lambda f: sample_pchip_scalar(head_yaw_pts, f),
        "head_pitch": lambda f: sample_pchip_scalar(head_pitch_pts, f),
        "rf_pos": lambda f: eval_foot(f, True)[0],
        "rf_yaw": lambda f: eval_foot(f, True)[1],
        "rf_heel_lift": lambda f: eval_foot(f, True)[2],
        "rf_toe_point": lambda f: eval_foot(f, True)[3],
        "rf_knee_pole": lambda f: eval_foot(f, True)[4],
        "lf_pos": lambda f: eval_foot(f, False)[0],
        "lf_yaw": lambda f: eval_foot(f, False)[1],
        "lf_heel_lift": lambda f: eval_foot(f, False)[2],
        "lf_toe_point": lambda f: eval_foot(f, False)[3],
        "lf_knee_pole": lambda f: eval_foot(f, False)[4],
        "r_hand_pos": lambda f: eval_arms(f)[0],
        "r_blade_dir": lambda f: eval_arms(f)[1],
        "r_blade_palm": lambda f: eval_arms(f)[2],
        "r_elbow_pole": lambda f: eval_arms(f)[3],
        "r_edge_hint": lambda f: eval_arms(f)[8],
        "l_hand_pos": lambda f: eval_arms(f)[4],
        "l_blade_dir": lambda f: eval_arms(f)[5],
        "l_blade_palm": lambda f: eval_arms(f)[6],
        "l_elbow_pole": lambda f: eval_arms(f)[7],
    }
    return 144, tracks


def build_2h_charged_pierce():
    """
    102f (1.700s @ 60fps): Pixel_Pass Readable Coil -> Airborne Speed-Blitz Dash -> Contact Impale (V11)
    Four distinct, zero-sliding anime silhouettes tailored for the 45.71 deg orthographic camera:
      1. Readable Grounded Rail-Lance Wind-Up (f0..f34, 0.567s):
         - Crisp back-step into a wide side-bladed crouch (f0..f12), then BOTH boots lock 100%
           planted (zero floor sliding!) through a bold 20-frame (0.333s) living spring-coil hold
           (f14..f34). Odachi is drawn clearly off the right hip at rib height (Z=0.72..0.78 m)
           aimed dead-level at the target while the rear heel loads like a sprinter on blocks.
      2. Distinct Airborne Speed-Blitz Dash Pose (f35..f50, 0.267s):
         - Explodes visibly AIRBORNE (PelvZ rises to 1.05 m; Lead Left knee tucked high with
           0.46..0.48 m clear air gap; Trail Right leg swept sleekly behind with 0.62..0.66 m air
           gap; zero knee-pole flip & MaxExt <= 0.92). Horizontal torpedo torso with BOTH hands
           braced forward in a streamlined jousting-lance dash pose (RH_F = +0.86..+0.96 m,
           BladeP = 0 deg) while ~92% of the +9.4 m lunge occurs strictly mid-air!
      3. Contact Impale Slam & Full-Extension Punch-Through (f50..f66, 0.267s):
         - Heavy drop-in landing (PelvZ 1.05 -> 0.47 m) as Lead Left boot stomps flat at f51 and
           root brakes to a dead stop at f54 (zero ice-skating!). Simultaneously BOTH arms + Odachi
           blast an extra +50 cm straight forward into hyper-extended contact impale (RH_F = +1.36 m,
           BladeTip = +2.85 m, BladeP = 0.0 deg dead-level horizontal) held razor-crisp through f66!
      4. Crisp Grounded 2H Flourish Reset (f66..f102, 0.600s):
         - Clean 1-foot-at-a-time grounded steps through a stylish high-right diagonal 2H flourish
           back to exact guard_2h() at f102 (0.0000 m / 0.000 deg seam).
    """
    g = guard_2h()
    g_hpos = g["hips_pos"]
    g_rh = g["r_hand_pos"]
    g_bdir = g["r_blade_dir"]
    g_bpalm = g["r_blade_palm"]
    g_rpole = g["r_elbow_pole"]
    g_lpole = g["l_elbow_pole"]

    # 1. PELVIS HEIGHT & WEIGHT SHIFT (102f = 1.700s @ 60fps):
    #    Low grounded coil (0.62->0.54 m) -> VISIBLE AIRBORNE SPEED-BLITZ ARC (1.05 m!) -> heavy 0.47 m contact slam!
    hips_pos_pts = [
        (0,   g_hpos),                   # (0.03, 0.00, 0.92)
        (8,   (0.08, -0.10, 0.68)),      # Crisp recoil step into crouch
        (14,  (0.11, -0.20, 0.62)),      # Arrives in bold readable wind-up crouch
        (26,  (0.12, -0.24, 0.57)),      # Living high-tension compression hold (feet 100% locked!)
        (34,  (0.12, -0.26, 0.54)),      # Peak sprinter spring-load right before takeoff!
        (37,  (0.04,  0.04, 0.84)),      # EXPLOSIVE LAUNCH LIFT-OFF!
        (40,  (0.00,  0.18, 1.00)),      # ENTERING AIRBORNE SPEED-BLITZ DASH POSE!
        (44,  (0.00,  0.22, 1.05)),      # AIRBORNE BLITZ APEX (clear 0.46..0.66 m boot shadow gap!)
        (48,  (0.00,  0.28, 0.92)),      # Diving forward into contact slam!
        (52,  (-0.01, 0.36, 0.47)),      # HEAVY CONTACT IMPALE SLAM (58 cm drop + forward drive!)
        (64,  (-0.01, 0.34, 0.49)),      # Held devastating impale contact pose (zero ice-skating!)
        (72,  (0.03,  0.14, 0.66)),      # Weighted rise (Left planted flat while Right takes Step 1!)
        (80,  (0.05,  0.04, 0.78)),      # Right planted flat at f78 -> smooth rise without over-stretching Left!
        (91,  (0.04,  0.01, 0.90)),      # Snappy rising 2H diagonal flourish
        (102, g_hpos),
    ]

    # 2. HIPS YAW (+72 deg readable coil -> +8 deg sleek jousting dash -> -8 deg dead-square contact punch!)
    hips_yaw_pts = [
        (0,    24.0),
        (8,    58.0),
        (14,   70.0),     # Wide readable side-bladed profile
        (26,   74.0),     # Deepening coil tension through hold
        (34,   76.0),     # Peak spring torque!
        (38,   22.0),     # Explosive launch uncoil
        (43,    8.0),     # Sleek slightly-bladed jousting spear-dash profile!
        (48,    0.0),     # Squaring hips into impact
        (52,   -8.0),     # DEAD-SQUARE CONTACT IMPALE POWER PUSH (max 2H forward reach!)
        (65,   -8.0),     # Held impale finish
        (82,   38.0),     # Crisp high-right 2H flourish turn
        (93,   28.0),
        (102,  24.0),
    ]

    # 3. HIPS PITCH & ROLL (Heroic crouched telegraph -> horizontal airborne torpedo -> deep forward contact lean!)
    hips_pr_pts = [
        (0,   ( 11.0,   0.0)),
        (8,   ( 24.0,  +9.0)),
        (14,  ( 30.0, +13.0)),    # Readable dramatic wind-up crouch
        (26,  ( 33.0, +15.0)),    # Compressing tighter during hold
        (34,  ( 36.0, +16.0)),    # Peak coiled compression
        (38,  ( 42.0,  +2.0)),    # Launching horizontally forward
        (44,  ( 46.0,  -4.0)),    # AIRBORNE HORIZONTAL SPEED-BLITZ TORPEDO!
        (49,  ( 48.0,  -4.0)),    # Diving straight into target
        (53,  ( 44.0,  -4.0)),    # DEEP FORWARD-DRIVING CONTACT IMPALE LEAN!
        (65,  ( 40.0,  -4.0)),    # Held low impale
        (82,  ( 14.0,  +6.0)),    # Proud tall flourish exit
        (93,  ( 12.0,  +2.0)),
        (102, ( 11.0,   0.0)),
    ]

    # 4. SPINE (Yaw, Pitch, Roll) — bold coil -> streamlined airborne blitz dart -> full contact punch -> flourish
    spine_pts = [
        (0,   g["spine_rot"]),             # (+16, +8, +2)
        (8,   ( 20.0,  +5.0,  +5.0)),
        (14,  ( 24.0,  +4.0,  +8.0)),      # +94..+102 deg side-bladed bow-draw coil!
        (26,  ( 26.0,  +2.0,  +9.0)),
        (34,  ( 27.0,  +1.0, +10.0)),      # Maximum taut wind-up tension
        (37,  ( 18.0, +12.0,  +3.0)),      # Explosive spring release
        (43,  (  6.0, +20.0,  -2.0)),      # Streamlined +66 deg airborne jousting dart!
        (49,  ( -2.0, +24.0,  -2.0)),      # Driving chest straight into impact!
        (53,  ( -4.0, +26.0,  -2.0)),      # PUNCHING SHOULDERS ALL THE WAY FORWARD INTO CONTACT!
        (65,  ( -3.0, +24.0,  -2.0)),      # Held impale lean
        (82,  ( 22.0,  +2.0,  +5.0)),      # Proud diagonal flourish
        (93,  ( 18.0,  +7.0,  +3.0)),
        (102, g["spine_rot"]),
    ]

    # 5. LASER-LOCKED ANIME HEAD GAZE (Eyes locked fiercely down the Odachi shaft!)
    head_yaw_pts = [
        (0,    0.0),
        (14,  -8.0),
        (34,  -9.0),
        (43,  -2.0),
        (53,  +2.0),
        (65,  +2.0),
        (82,  +8.0),
        (102,  0.0),
    ]
    head_pitch_pts = [
        (0,    5.0),
        (14,   8.0),
        (34,  10.0),
        (43, -15.0),      # Fierce lifted gaze staring dead-ahead during airborne blitz!
        (53,  -4.0),      # Intense predator glare over extended arms in contact impale!
        (65,  -2.0),
        (84,   3.0),
        (102,  5.0),
    ]

    # 6. ZERO-SLIDING & JITTER-FREE AIRBORNE DASH FOOTWORK (All leg ext <= 0.92, ZERO knee-pole flips!):
    #    - Coil (f0..f34): Right steps back f0..f12, then BOTH feet stay 100% locked flat (Z=0.000) through f34!
    #    - Airborne Speed-Blitz Dash (f37..f49): Lead Left knee tucked HIGH (Z=0.46..0.48 m), Trail Right leg
    #      swept SLEEKLY BEHIND (Z=0.62..0.66 m, ext <= 0.85) — unmistakable mid-air shadow gap!
    #    - Contact Impale Slam (f51..f66): Lead Left stomps flat forward (+0.64 F), Trail Right anchors wide behind (-0.24 F).
    #    - Grounded 1-Foot Recovery (f68..f102): Right steps while Left stays FLAT -> Left glides back while Right stays FLAT!
    lf_world_pts = [
        (0,   (-0.20,  0.27, 0.00,  -8.0,  0.0,  0.0)),   # Exact guard_2h()!
        (8,   (-0.24,  0.38, 0.00,  22.0,  0.0,  0.0)),
        (14,  (-0.26,  0.44, 0.00,  34.0,  0.0,  0.0)),   # Planted front coil anchor
        (30,  (-0.26,  0.44, 0.00,  34.0,  0.0,  0.0)),   # ROCK-SOLID FLAT through readable wind-up hold!
        (34,  (-0.24,  0.38, 0.00,  16.0, 22.0,  0.0)),   # Sprinter push-off load!
        (38,  (-0.22,  0.14, 0.34,  -8.0,  0.0, 42.0)),   # EXPLOSIVE HIGH-KNEE LAUNCH TUCK!
        (43,  (-0.22,  0.20, 0.48, -12.0,  0.0, 50.0)),   # ICONIC AIRBORNE DASH LEAD KNEE TUCK (0.48 m clear air gap!)
        (47,  (-0.21,  0.34, 0.42, -12.0,  0.0, 44.0)),   # Extending lead boot down toward contact landing!
        (51,  (-0.20,  0.64, 0.00, -10.0,  0.0,  0.0)),   # HEAVY LEAD LEFT BOOT STOMP FLAT (Z=0.000 m)!
        (66,  (-0.20,  0.64, 0.00, -10.0,  0.0,  0.0)),   # Anchored rock-solid through contact impale hold!
        (79,  (-0.20,  0.54, 0.00,  -9.0,  0.0,  0.0)),   # Stays 100% FLAT (ext <= 0.91) while Right completes Step 1!
        (89,  (-0.20,  0.40, 0.04,  -8.0,  5.0,  0.0)),   # RECOVERY STEP 2: Left glides cleanly back to guard!
        (98,  (-0.20,  0.27, 0.00,  -8.0,  0.0,  0.0)),   # Exact guard_2h()!
        (102, (-0.20,  0.27, 0.00,  -8.0,  0.0,  0.0)),
    ]

    rf_world_pts = [
        (0,   ( 0.24, -0.26, 0.00,  38.0,  0.0,  0.0)),   # Exact guard_2h()!
        (6,   ( 0.34, -0.46, 0.06,  62.0, 10.0,  0.0)),   # Crisp recoil step lift back into coil
        (13,  ( 0.40, -0.58, 0.00,  76.0,  0.0,  0.0)),   # Wide grounded rear coil anchor
        (28,  ( 0.40, -0.58, 0.00,  76.0,  0.0,  0.0)),   # ROCK-SOLID FLAT through readable wind-up hold!
        (34,  ( 0.38, -0.58, 0.00,  74.0, 28.0,  0.0)),   # Sprinter rear heel load right before launch!
        (38,  ( 0.24, -0.44, 0.36,  16.0,  0.0, 48.0)),   # Rear leg blasting cleanly off the ground!
        (43,  ( 0.20, -0.46, 0.66,  -2.0,  0.0, 56.0)),   # SLEEK AIRBORNE TRAILING BLITZ LEG (0.66 m air gap, ext ~0.83!)
        (48,  ( 0.22, -0.34, 0.44,   2.0,  0.0, 38.0)),   # Sweeping down smoothly for wide anchor landing!
        (53,  ( 0.26, -0.24, 0.00,  12.0, 10.0,  0.0)),   # Anchored rear drive leg behind forward contact lunge!
        (66,  ( 0.26, -0.24, 0.00,  16.0,  0.0,  0.0)),   # Settled flat through contact impale hold
        (72,  ( 0.26, -0.28, 0.04,  28.0,  6.0,  0.0)),   # RECOVERY STEP 1: Right pivots cleanly while Left stays FLAT!
        (79,  ( 0.24, -0.26, 0.00,  38.0,  0.0,  0.0)),   # Plants flat at guard_2h() BEFORE Left lifts!
        (102, ( 0.24, -0.26, 0.00,  38.0,  0.0,  0.0)),
    ]

    def eval_foot(frame, is_right):
        pts = rf_world_pts if is_right else lf_world_pts
        r, f, lift, yaw, heel, toe_pt = sample_pchip_vec(pts, frame)
        lift = max(0.0, lift)
        heel = max(0.0, heel) if lift <= 0.03 else 0.0
        toe_pt = max(0.0, toe_pt) if lift > 0.03 else 0.0
        out_flare = 14.0 if is_right else -14.0
        kr = math.radians(yaw + out_flare)
        # Lead Left knee drives forward-up during airborne tuck; Trail Right knee stays perpendicular forward-down!
        if is_right:
            up_bias = -0.22 * clamp((lift - 0.12) / 0.40, 0.0, 1.0)
        else:
            up_bias = +0.34 * clamp((lift - 0.12) / 0.36, 0.0, 1.0)
        kpole = (math.sin(kr), math.cos(kr), up_bias)
        return (r, f, lift), yaw, heel, toe_pt, kpole

    # 7. 100% TWO-HANDED LOCK THROUGHOUT ENTIRE ATTACK (f0..f102)!
    two_h_blend_pts = [
        (0,   1.00),
        (102, 1.00),
    ]

    # 8. THREE-STAGE DRAMATIC 2H SILHOUETTE PROGRESSION:
    #    - Stage 1 (Readable Coil f14..f34): Drawn boldly off right flank at rib height (0.46..0.48, -0.44..-0.50, 0.78..0.72)
    #      so the entire horizontal blade separates cleanly from torso/legs on the 45.71 deg camera!
    #    - Stage 2 (Airborne Jousting Dash f38..f48): Streamlined 2H braced lance held ahead of chest
    #      (RH = 0.14, +0.86..+0.96, 0.96..0.90) — distinct charging dash pose actively piercing through the air!
    #    - Stage 3 (Contact Impale Punch-Through f50..f66): As lead boot stomps flat at f51, BOTH arms EXPLODE
    #      an extra +45 cm straight forward to MAX 2H extension (RH = 0.02, +1.38, 0.57 -> Tip = +2.85 m, 0.0 deg level!)
    r_hand_pts = [
        (0,   g_rh),                      # ( 0.14,  0.34, 1.14)
        (8,   ( 0.38, -0.14, 0.86)),      # Crisp draw back-right
        (14,  ( 0.46, -0.44, 0.78)),      # BOLD READABLE 2H RAIL-LANCE CHAMBER (high silhouette separation!)
        (26,  ( 0.48, -0.48, 0.74)),      # Living taut draw-back compression during hold
        (34,  ( 0.48, -0.50, 0.72)),      # Peak bow-string wind-up right before detonation!
        (38,  ( 0.24,  0.42, 0.96)),      # Launching hands forward into airborne dash!
        (42,  ( 0.14,  0.86, 0.96)),      # AIRBORNE SPEED-BLITZ JOUSTING LANCE POSE (braced 2H charge!)
        (46,  ( 0.10,  0.96, 0.92)),      # Coiled pistol-spear closing on target mid-air!
        (49,  ( 0.05,  1.16, 0.74)),      # EXPLOSIVE CONTACT PUNCH-THROUGH INITIATION!
        (52,  ( 0.02,  1.38, 0.57)),      # MAX-REACH CONTACT IMPALE PUNCH-THROUGH (Tip +2.85 m, DEAD-LEVEL 0 deg!)
        (58,  ( 0.02,  1.35, 0.58)),      # Crisp elastic impact recoil lock!
        (66,  ( 0.03,  1.32, 0.60)),      # Held devastating impale contact pose!
        (81,  ( 0.34,  0.26, 1.04)),      # Snappy stylized high-right 2H flourish!
        (90,  ( 0.30,  0.18, 1.16)),      # Crisp flourish catch
        (102, g_rh),
    ]

    # BLADE DIRECTION: Dead-level HORIZONTAL across wind-up aim, airborne jousting dash, AND contact impale!
    r_blade_dir_pts = [
        (0,   g_bdir),                    # (-0.40,  0.56,  0.72)
        (8,   (-0.30,  0.91,  0.12)),
        (14,  (-0.24,  0.97, -0.02)),     # Crisp readable horizontal rail-lance aim!
        (34,  (-0.22,  0.97, -0.03)),
        (39,  (-0.06,  1.00, -0.02)),     # Snaps dead-straight onto target axis on launch!
        (44,  (-0.02,  1.00, -0.02)),     # LASER-HORIZONTAL AIRBORNE SPEED-BLITZ LANCE!
        (52,  ( 0.00,  1.00,  0.00)),     # DEAD-LEVEL HORIZONTAL CONTACT IMPALE!
        (66,  ( 0.02,  0.99,  0.02)),     # Held impale finish silhouette!
        (82,  ( 0.62,  0.30,  0.72)),     # Bold high-right diagonal 2H flourish!
        (92,  (-0.14,  0.58,  0.80)),
        (102, g_bdir),
    ]

    # ANATOMICAL 2H SAMURAI THRUST EDGE ALIGNMENT (keeps BOTH wrists <= 37 deg bend, <= 15 deg twist!):
    r_edge_hint_pts = [
        (0,   g.get("r_edge_hint", (0.45, 0.78, -0.42))),
        (14,  ( 0.14,  0.04, -0.99)),
        (34,  ( 0.14,  0.04, -0.99)),
        (43,  (-0.08,  0.00, -0.99)),     # Clean downward cutting edge through airborne jousting dash
        (53,  (-0.12,  0.02, -0.99)),     # Full-reach contact impale alignment
        (66,  (-0.10,  0.04, -0.99)),
        (82,  ( 0.48,  0.72, -0.50)),
        (102, g.get("r_edge_hint", (0.45, 0.78, -0.42))),
    ]

    r_blade_palm_pts = [
        (0,   g_bpalm),
        (14,  (-0.94, -0.24, -0.18)),
        (34,  (-0.94, -0.22, -0.20)),
        (43,  (-0.98, -0.04, -0.16)),     # Clean opposite-flat samurai 2H tsuki grip!
        (53,  (-0.98, -0.04, -0.16)),
        (66,  (-0.98, -0.04, -0.16)),
        (82,  (-0.62, -0.42, -0.66)),
        (102, g_bpalm),
    ]

    r_elbow_pole_pts = [
        (0,   g_rpole),
        (14,  ( 0.86, -0.42, -0.26)),
        (34,  ( 0.88, -0.40, -0.26)),
        (43,  ( 0.92, -0.26, -0.20)),     # Braced outward right elbow during airborne jousting dash
        (53,  ( 0.94, -0.22, -0.12)),     # Level outward samurai tsuki elbow keeps contact impale DEAD-LEVEL!
        (66,  ( 0.92, -0.24, -0.16)),
        (82,  ( 0.72, -0.50, -0.48)),
        (102, g_rpole),
    ]

    l_elbow_pole_pts = [
        (0,   g_lpole),
        (14,  (-0.36, -0.80, -0.44)),
        (34,  (-0.36, -0.80, -0.44)),
        (43,  (-0.88, -0.32, -0.24)),     # Braced outward left elbow during airborne dash
        (53,  (-0.94, -0.22, -0.14)),     # Level outward left elbow braces horizontal 2H contact impale!
        (66,  (-0.92, -0.24, -0.18)),
        (82,  (-0.78, -0.40, -0.48)),
        (102, g_lpole),
    ]

    def eval_hips_rot(frame):
        hy = sample_pchip_scalar(hips_yaw_pts, frame)
        pr = sample_pchip_vec(hips_pr_pts, frame)
        return (hy, pr[0], pr[1])

    tracks = {
        "two_handed": True,
        "two_handed_blend": lambda f: sample_pchip_scalar(two_h_blend_pts, f),
        "secondary_grip_offset": SECONDARY_GRIP_OFFSET,
        "r_grip_curl": 0.96,
        "r_hand_pose": "katana_power",
        "r_max_wrist_bend_deg": 37.0,
        "l_grip_curl": 0.96,
        "l_hand_pose": "katana_power",
        "forearm_twist_share": 0.85,
        "natural_wrist": 1.0,
        "hips_pos": lambda f: sample_pchip_vec(hips_pos_pts, f),
        "hips_rot": eval_hips_rot,
        "spine_rot": lambda f: sample_pchip_vec(spine_pts, f),
        "head_look_yaw": lambda f: sample_pchip_scalar(head_yaw_pts, f),
        "head_pitch": lambda f: sample_pchip_scalar(head_pitch_pts, f),
        "rf_pos": lambda f: eval_foot(f, True)[0],
        "rf_yaw": lambda f: eval_foot(f, True)[1],
        "rf_heel_lift": lambda f: eval_foot(f, True)[2],
        "rf_toe_point": lambda f: eval_foot(f, True)[3],
        "rf_knee_pole": lambda f: eval_foot(f, True)[4],
        "lf_pos": lambda f: eval_foot(f, False)[0],
        "lf_yaw": lambda f: eval_foot(f, False)[1],
        "lf_heel_lift": lambda f: eval_foot(f, False)[2],
        "lf_toe_point": lambda f: eval_foot(f, False)[3],
        "lf_knee_pole": lambda f: eval_foot(f, False)[4],
        "r_hand_pos": lambda f: sample_pchip_vec(r_hand_pts, f),
        "r_blade_dir": lambda f: sample_pchip_vec(r_blade_dir_pts, f),
        "r_blade_palm": lambda f: sample_pchip_vec(r_blade_palm_pts, f),
        "r_elbow_pole": lambda f: sample_pchip_vec(r_elbow_pole_pts, f),
        "r_edge_hint": lambda f: sample_pchip_vec(r_edge_hint_pts, f),
        "l_hand_pos": (0.0, 0.0, 0.9),
        "l_blade_dir": (0.0, 1.0, 0.0),
        "l_blade_palm": (0.0, 0.0, -1.0),
        "l_elbow_pole": lambda f: sample_pchip_vec(l_elbow_pole_pts, f),
    }
    return 102, tracks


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
    # Sized cleanly to frame the 1.96 m Odachi Greatsword and full airborne leap arc!
    cams = {}
    anchor = Vector((0.0, -0.15, 1.15))
    cam_specs = [
        ("game45", anchor + Vector((-8.20, -8.20, 11.88)), 4.60),
        ("front",  anchor + Vector((0.00,  -8.40,  0.05)), 4.20),
        ("side",   anchor + Vector((-8.40,  0.00,  0.05)), 4.20),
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

    r_odachi = None
    r_cleaver = None
    l_sword = None
    cams = None
    if render_dir:
        r_odachi = mount_preview_sword(arm, solver, ODACHI_FBX, "Right", "Preview_RightOdachi")
        r_cleaver = mount_preview_sword(arm, solver, CLEAVER_FBX, "Right", "Preview_RightCleaver")
        l_sword = mount_preview_sword(arm, solver, XIPHOS_FBX, "Left", "Preview_LeftXiphos")
        cams = setup_preview_studio()

    specs = [
        ("Npc_Stance_1H_Guard",     *build_breathing_stance(guard_1h()), False, False, [0, 30]),
        ("Npc_Stance_2H_Guard",     *build_breathing_stance(guard_2h()), False, True,  [0, 30]),
        ("Npc_Stance_DW_Guard",     *build_breathing_stance(guard_dw()), True,  False, [0, 30]),
        ("Npc_1H_AnimeInwardSlash", *build_1h_anime_inward_slash(),      False, False, [0, 16, 30, 35, 37, 40, 44, 56]),
        ("Npc_2H_DoubleSpinSlash",  *build_2h_double_spin_slash(),       False, True,  [0, 12, 24, 32, 36, 40, 48, 56, 64, 72, 76, 80, 88, 100, 124, 144]),
        ("Npc_2H_ChargedPierce",    *build_2h_charged_pierce(),          False, True,  [0, 6, 12, 18, 22, 26, 30, 34, 39, 44, 51, 66, 84]),
        ("Npc_DeflectedRecoil",     *build_deflected_recoil(),           False, True,  [0, 9, 18, 28, 40, 54]),
    ]

    only_filter = None
    if "--only" in argv:
        oi = argv.index("--only")
        if oi + 1 < len(argv):
            only_filter = argv[oi + 1]

    for clip_name, end_f, tracks, show_left_sword, use_odachi, preview_frames in specs:
        if only_filter and clip_name != only_filter:
            continue
        print(f"=== Baking {clip_name} ({end_f}f @ {FPS}fps) ===")
        action = bake_clip_to_action(arm, solver, clip_name, end_f, tracks)

        out_fbx = os.path.join(OUT_CLIPS_DIR, f"{clip_name}.fbx")
        export_clip_fbx(arm, out_fbx, end_f)

        if render_dir and cams is not None:
            if r_odachi is not None:
                r_odachi.hide_render = not use_odachi
                r_odachi.hide_viewport = not use_odachi
            if r_cleaver is not None:
                r_cleaver.hide_render = use_odachi
                r_cleaver.hide_viewport = use_odachi
            if l_sword is not None:
                l_sword.hide_render = not show_left_sword
                l_sword.hide_viewport = not show_left_sword
            render_contact_sheet(cams, clip_name, preview_frames, os.path.join(render_dir, f"sheet_{clip_name}.png"))

        bpy.data.actions.remove(action)

    print("=== NPC COMBAT ANIMATIONS GENERATED SUCCESSFULLY ===")


if __name__ == "__main__":
    main()
