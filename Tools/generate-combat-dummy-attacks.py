r"""
Generates bespoke, full-body, stylized Soulslike / anime-inspired combat animations for
`CombatDummy_XBot` (Mixamo 65-bone Humanoid rig) with real whole-body weight, pelvis-driven
center-of-gravity shifts, grounded analytical 2-bone Foot IK (Z = 0.000 m plants), staggered
hip -> torso -> shoulder -> arm kinetic overlap, clavicle-assisted 2-bone Arm IK, exact
Two-Handed lower-hilt grip lock, and coordinated Dual-Wielding choreography.

Outputs (Unity Humanoid animation FBXs on CombatDummy_XBot's exact 65-bone skeleton):
  Assets/Characters/CombatDummy/Animations/Clips/
    - Npc_Stance_1H_Guard.fbx        (60f  1.00s looping 1H combat guard)
    - Npc_Stance_2H_Guard.fbx        (60f  1.00s looping 2H greatsword guard)
    - Npc_Stance_DW_Guard.fbx        (60f  1.00s looping Dual-Wield crouch guard)
    - Npc_1H_HeavyWideSlash.fbx      (78f  1.30s wide dragging full-body horizontal cut)
    - Npc_1H_ChainedCrossCombo.fbx   (90f  1.50s aggressive 2-hit diagonal + rising backhand combo)
    - Npc_1H_LungingPiercer.fbx      (80f  1.33s crouched gap-closing full-body lunge thrust)
    - Npc_2H_OverheadBreaker.fbx     (96f  1.60s weighty two-handed hoist, drop-slam, recoil & heave)
    - Npc_2H_WhirlwindCleave.fbx     (112f 1.87s Special: coiled 360-deg full-body rotational cleave)
    - Npc_DW_TwinCrossFlurry.fbx     (104f 1.73s 3-beat Dual-Wield left hook -> right chop -> dual X-rend)

Optional visual verification renders (gameplay 45.71 deg ORTHO + level side view with real swords mounted):
  --render-dir <folder>

Run from repo root:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/generate-combat-dummy-attacks.py -- --render-dir <scratch_dir>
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


def ease_curve(t, mode="smooth"):
    t = clamp(t, 0.0, 1.0)
    if mode == "linear":
        return t
    if mode == "smooth":
        return t * t * (3.0 - 2.0 * t)
    if mode == "smoother":
        return t * t * t * (t * (t * 6.0 - 15.0) + 10.0)
    if mode == "heavy_in":
        # Slow weighty start, builds momentum late (lifting heavy steel / deep crouch coil)
        return t * t * t
    if mode == "heavy_out":
        # Fast burst decelerating into heavy catch/recovery
        u = 1.0 - t
        return 1.0 - u * u * u
    if mode == "whip":
        # Explosive anime strike acceleration (rapid snap across middle, crisp arrival)
        if t < 0.22:
            s = t / 0.22
            return 0.08 * s * s
        u = (t - 0.22) / 0.78
        return 0.08 + 0.92 * (1.0 - (1.0 - u) ** 3.2)
    if mode == "overshoot":
        # Carries momentum slightly past target then settles back (subtle 7% elastic recoil)
        u = 1.0 - t
        return 1.0 - (u * u * u) * math.cos(t * math.pi * 1.15)
    if mode == "hold_breath":
        # Compact living compression during anticipation hold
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

    # Law of cosines: angle at root between dir_n and upper bone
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

        # Cache rest world matrices (Armature is unit identity in CombatDummy_XBot.fbx)
        self.rest_mat = {b.name: b.matrix_local.to_3x3().copy() for b in self.bones}
        self.rest_head = {b.name: b.head_local.copy() for b in self.bones}
        self.rest_tail = {b.name: b.tail_local.copy() for b in self.bones}
        self.rest_dir = {b.name: (b.tail_local - b.head_local).normalized() for b in self.bones}
        self.rest_len = {b.name: (b.tail_local - b.head_local).length for b in self.bones}

        # Exact anatomical sword-grip rest basis matching HumanoidWeaponMount.cs (35 deg dip)
        self.hand_grip_basis = {}
        self.hand_grip_local_pos = {}
        self.hand_finger_axes = {}
        for side in ("Right", "Left"):
            self._compute_hand_grip_rest(side)

        # Previous frame quaternions for hemisphere continuity (prevents 360-deg spin unwind)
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

        # Columns: (edge, blade, palm) in Blender rest world space
        self.hand_grip_basis[side] = Matrix((
            (edge.x, blade.x, palm.x),
            (edge.y, blade.y, palm.y),
            (edge.z, blade.z, palm.z),
        ))
        # Exact palm grip seat offset from wrist head (matches HumanoidWeaponMount.cs)
        mid_off = m1.head_local - h.head_local
        self.hand_grip_local_pos[side] = mid_off * 0.72 + pm * 0.028

        # Finger curl axis in rest world space (from finger direction toward palm)
        curl_axis = fg.cross(pm).normalized()
        thumb_across = (-kn).normalized()
        thumb_target = (pm * 0.65 + thumb_across * 0.75).normalized()
        thumb_axis = fg.cross(thumb_target).normalized()
        self.hand_finger_axes[side] = (curl_axis, thumb_axis)

    def reset_continuity(self):
        self.prev_quats.clear()

    def set_bone_world_rot(self, bone_name, target_world_rot3, parent_world_mats):
        """
        Sets pose bone rotation_quaternion so its world orientation equals target_world_rot3,
        updating parent_world_mats[bone_name] for downstream children.
        """
        pb = self.pbones[bone_name]
        b = self.bones[bone_name]
        parent = b.parent

        if parent is not None:
            p_world = parent_world_mats[parent.name]
            p_rest = self.rest_mat[parent.name]
            # Local rest relative to parent rest: M_local_rest = p_rest^T @ b_rest
            # World rot = p_world @ M_local_rest @ R_pose
            # => R_pose = (p_world @ p_rest^T @ b_rest)^T @ target_world_rot3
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
        """Points bone's rest axis along desired_dir while aligning a secondary reference vector cleanly."""
        r_dir = self.rest_dir[bone_name]
        d_new = desired_dir.normalized()

        # Construct rest and target orthonormal frames using bone Y axis + reference axis
        m_rest = ortho_basis_from_y_z(r_dir, twist_ref_rest_axis)
        m_targ = ortho_basis_from_y_z(d_new, twist_ref_world_axis)
        delta_world = m_targ @ m_rest.transposed()
        target_world = delta_world @ self.rest_mat[bone_name]
        self.set_bone_world_rot(bone_name, target_world, parent_world_mats)
        return target_world

    def apply_finger_grip(self, side, curl_weight, parent_world_mats):
        """Curls fingers cleanly around sword hilt or into a tight martial fist."""
        curl_axis_rest, thumb_axis_rest = self.hand_finger_axes[side]
        hand_name = f"mixamorig:{side}Hand"
        hand_delta = parent_world_mats[hand_name] @ self.rest_mat[hand_name].transposed()

        # Thumb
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

        # Index, Middle, Ring, Pinky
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
        """
        Solves a full-body biomechanically grounded pose from high-level character-space targets:
          state dict keys:
            hips_pos:       Vector (right, fwd, z_height)
            hips_rot:       (yaw_r, pitch_f, roll_r) deg
            spine_rot:      (yaw_r, pitch_f, roll_r) deg  (cumulative torso twist/lean on top of hips)
            head_look_yaw:  deg (world-char yaw head aims at, typically 0 = straight toward opponent!)
            head_pitch:     deg
            rf_pos:         Vector (right, fwd, lift)     (right ankle plant target)
            rf_yaw:         deg, rf_heel_lift: deg
            lf_pos:         Vector (right, fwd, lift)     (left ankle plant target)
            lf_yaw:         deg, lf_heel_lift: deg
            r_hand_pos:     Vector (right, fwd, z)        (right wrist/grip center in char space)
            r_blade_dir:    Vector (right, fwd, z)        (desired right sword blade direction)
            r_blade_palm:   Vector (right, fwd, z)        (desired right palm normal / edge plane)
            r_elbow_pole:   Vector (right, fwd, z)        (elbow bend pole direction)
            r_grip_curl:    float [0..1]
            two_handed:     bool (if True, Left Hand locks automatically onto right sword lower hilt!)
            l_hand_pos:     Vector (right, fwd, z)        (used when two_handed == False)
            l_blade_dir:    Vector (right, fwd, z)        (used when dual-wielding or fist orientation)
            l_blade_palm:   Vector (right, fwd, z)
            l_elbow_pole:   Vector (right, fwd, z)
            l_grip_curl:    float [0..1]
        """
        w_mats = {}
        w_pos = {}

        # 1. HIPS (Pelvis Position & Orientation — true Center of Gravity driver!)
        hips_name = "mixamorig:Hips"
        hips_target_world = cvec(*state["hips_pos"])
        hips_delta_rot = crot(*state["hips_rot"])
        hips_world_rot = hips_delta_rot @ self.rest_mat[hips_name]

        pb_hips = self.pbones[hips_name]
        # Convert world location delta into Hips rest-local space
        world_loc_delta = hips_target_world - self.rest_head[hips_name]
        pb_hips.location = self.rest_mat[hips_name].transposed() @ world_loc_delta
        self.set_bone_world_rot(hips_name, hips_world_rot, w_mats)
        w_pos[hips_name] = hips_target_world

        # Helper to compute world head position of any child bone from its posed parent
        def child_head(bname):
            p = self.bones[bname].parent.name
            p_delta = w_mats[p] @ self.rest_mat[p].transposed()
            rel = self.rest_head[bname] - self.rest_head[p]
            return w_pos[p] + p_delta @ rel

        # 2. SPINE -> SPINE1 -> SPINE2 -> NECK -> HEAD Kinetic Chain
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

        # Head & Neck counter-track target smoothly so fighter spots opponent cleanly
        torso_yaw_deg = state["hips_rot"][0] + sy
        torso_pitch_deg = state["hips_rot"][1] + sp
        torso_roll_deg = state["hips_rot"][2] + sr

        desired_head_yaw = state.get("head_look_yaw", 0.0)
        desired_head_pitch = state.get("head_pitch", 4.0)
        # Shortest signed yaw diff so head tracks across 360-deg spin without snapping
        dyaw = ((desired_head_yaw - torso_yaw_deg + 180.0) % 360.0) - 180.0
        dyaw = clamp(dyaw, -68.0, 68.0)
        dpitch = clamp(desired_head_pitch - torso_pitch_deg * 0.65, -35.0, 35.0)
        droll = clamp(-torso_roll_deg * 0.55, -24.0, 24.0)

        head_accum = accum_rot
        for bname, frac in (("mixamorig:Neck", 0.38), ("mixamorig:Head", 0.62)):
            w_pos[bname] = child_head(bname)
            head_accum = head_accum @ crot(dyaw * frac, dpitch * frac, droll * frac)
            self.set_bone_world_rot(bname, head_accum @ self.rest_mat[bname], w_mats)

        # 3. GROUNDED ANALYTICAL 2-BONE LEG IK (Left & Right)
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

            # Knee bends naturally forward along the foot's facing direction (slight outward flare)
            out_flare = 10.0 if side == "Right" else -10.0
            knee_pole = rot_about_z_right(f_yaw + out_flare) @ cvec(0.0, 1.0, 0.0)

            knee_pt, ankle_pt = solve_two_bone_ik(
                hip_pt, ankle_target, self.rest_len[up_name], self.rest_len[lo_name], knee_pole
            )

            thigh_dir = (knee_pt - hip_pt).normalized()
            shin_dir = (ankle_pt - knee_pt).normalized()

            # Rest reference axis for legs: forward (-Y)
            rest_fwd = Vector((0.0, -1.0, 0.0))
            self.set_bone_world_dir(up_name, thigh_dir, knee_pole, rest_fwd, w_mats)
            w_pos[lo_name] = knee_pt
            self.set_bone_world_dir(lo_name, shin_dir, knee_pole, rest_fwd, w_mats)

            # Foot planted flat on floor (or lifted cleanly by heel_lift when pushing off toe!)
            w_pos[ft_name] = ankle_pt
            foot_rot_delta = rot_about_z_right(f_yaw) @ Matrix.Rotation(math.radians(-f_heel), 3, "X")
            self.set_bone_world_rot(ft_name, foot_rot_delta @ self.rest_mat[ft_name], w_mats)

            w_pos[tb_name] = child_head(tb_name)
            # Keep toes flat on floor when heel lifts so push-off foot bends cleanly at ball of foot!
            toe_rot_delta = rot_about_z_right(f_yaw) @ Matrix.Rotation(math.radians(min(0.0, -f_heel * 0.15)), 3, "X")
            self.set_bone_world_rot(tb_name, toe_rot_delta @ self.rest_mat[tb_name], w_mats)

        # 4. CLAVICLE-ASSISTED ANALYTICAL 2-BONE ARM IK + ANATOMICAL WEAPON HAND SOLVER
        # Solve Right Arm first (so Two-Handed Left Arm can lock onto Right Sword's lower hilt!)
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

        # Solve Left Arm: either LOCKED onto Right Sword lower hilt (Two-Handed) or independent (1H Hikite / Dual-Wield)!
        if state.get("two_handed", False):
            # Left hand physically holds the lower leather hilt / pommel neck of the Right-hand sword!
            sec_grip_w = r_grip_world - r_blade_dir_w * SECONDARY_GRIP_OFFSET
            # Left hand's blade axis matches Right sword's +blade direction; left palm wraps opposite/aligned with right palm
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

        # 1. Clavicle subtle follow toward reach target (prevents stiff boxy shoulders during overhead hoists & wide cuts!)
        w_pos[sh_name] = child_head_fn(sh_name)
        p_name = self.bones[sh_name].parent.name
        p_delta = w_mats[p_name] @ self.rest_mat[p_name].transposed()
        sh_default_dir = (p_delta @ self.rest_dir[sh_name]).normalized()
        to_hand = (hand_grip_target_w - w_pos[sh_name])
        if to_hand.length > 1e-4:
            to_hand_n = to_hand.normalized()
            # Blend clavicle ~26% toward target direction, clamped naturally
            clav_rot = rot_between(sh_default_dir, to_hand_n)
            clav_axis, clav_ang = clav_rot.to_quaternion().to_axis_angle()
            clav_ang = clamp(clav_ang * 0.28, -math.radians(24.0), math.radians(24.0))
            sh_world = Matrix.Rotation(clav_ang, 3, clav_axis) @ p_delta @ self.rest_mat[sh_name]
        else:
            sh_world = p_delta @ self.rest_mat[sh_name]
        self.set_bone_world_rot(sh_name, sh_world, w_mats)

        # 2. Compute exact desired Hand world rotation from desired (blade_dir, palm_dir)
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

        # Offset wrist head back from palm grip center so the actual sword handle sits at hand_grip_target_w!
        grip_offset_world = hand_delta @ self.hand_grip_local_pos[side]
        wrist_target_w = hand_grip_target_w - grip_offset_world

        # 3. Analytical 2-bone Arm IK (Shoulder socket -> Elbow -> Wrist)
        shoulder_pt = child_head_fn(up_name)
        w_pos[up_name] = shoulder_pt
        elbow_pt, wrist_pt = solve_two_bone_ik(
            shoulder_pt, wrist_target_w, self.rest_len[up_name], self.rest_len[lo_name], elbow_pole_w
        )

        upper_dir = (elbow_pt - shoulder_pt).normalized()
        fore_dir = (wrist_pt - elbow_pt).normalized()

        # Rest pole for Mixamo arms: elbow bends forward (-Y), so back of elbow points +Y
        rest_elbow_back = Vector((0.0, 1.0, 0.0))
        self.set_bone_world_dir(up_name, upper_dir, elbow_pole_w, rest_elbow_back, w_mats)
        w_pos[lo_name] = elbow_pt
        self.set_bone_world_dir(lo_name, fore_dir, elbow_pole_w, rest_elbow_back, w_mats)

        # 4. Hand & curled combat grip fingers
        w_pos[ha_name] = wrist_pt
        self.set_bone_world_rot(ha_name, hand_world_rot, w_mats)
        self.apply_finger_grip(side, grip_curl, w_mats)

        # Return realized world grip center (for Two-Handed Left Hand lock!)
        return wrist_pt + grip_offset_world


# ---------------------------------------------------------------------------
# Keyframe Track Interpolation (With Staggered Kinetic Overlap!)
# ---------------------------------------------------------------------------
def sample_track(keyframes, frame):
    """
    keyframes: list of (frame_idx, value, ease_mode_to_this_key)
    Supports floats, tuples of floats, and 3-tuples representing vectors.
    """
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
        # Right hand near right hip/chest, blade held diagonally up-left across centerline (classic Soulslike 2H!)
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
        # Right Cleaver poised back-right high; Left Xiphos low forward guard!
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
    """Creates a living, grounded 60-frame (1.0s) seamless loop for a combat stance."""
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
# Clip Definitions: Choreographed with Staggered Kinetic Chains & Weight!
# ---------------------------------------------------------------------------
def build_1h_heavy_wide_slash():
    """
    78f (1.30s): Wide Dragging Anime Horizontal Cut
      - Anticipation (f0..f28): Drops hips low (0.81 m), steps back-right, drags blade low behind right hip
        with massive hip (+48) + spine (+46 -> 94 deg total!) coil while left arm sights forward.
      - Explosive Active Whip (f28..f39): Hips fire FIRST (f27->f34), chest whips +2f later (f29->f37),
        blade rips through a massive 215-deg sweeping horizontal slash across chest/waist height while left
        hand snaps into tight martial hikite pull!
      - Overshoot & Recoil (f39..f52): Carries full body weight onto deeply bent lead leg, torso twisted
        hard left (-76 deg total), blade overshoots wide left then recoils slightly.
      - Weighted Recovery (f52..f78): Plants rear foot, shifts CoM back cleanly into 1H Guard.
    """
    g = guard_1h()
    tracks = {
        "two_handed": False,
        "head_look_yaw": [(0, 0.0, "smooth"), (28, 8.0, "smooth"), (42, -10.0, "whip"), (78, 0.0, "smooth")],
        "head_pitch": [(0, 4.0, "smooth"), (28, 12.0, "heavy_in"), (40, 16.0, "whip"), (78, 4.0, "smooth")],
        "r_grip_curl": 0.96,
        "l_grip_curl": 0.92,

        # Pelvis leads the drop, step-in lunge, and snap rotation (2-3 frames ahead of torso!)
        "hips_pos": [
            (0,  g["hips_pos"], "smooth"),
            (16, (0.14, -0.10, 0.84), "heavy_in"),
            (26, (0.16, -0.12, 0.81), "hold_breath"),
            (35, (-0.06, 0.30, 0.82), "whip"),
            (46, (-0.09, 0.34, 0.84), "overshoot"),
            (62, (0.00, 0.14, 0.92), "heavy_out"),
            (78, g["hips_pos"], "smooth"),
        ],
        "hips_rot": [
            (0,  g["hips_rot"], "smooth"),
            (25, (52.0, 18.0, 8.0), "heavy_in"),
            (34, (-36.0, 22.0, -8.0), "whip"),
            (45, (-42.0, 20.0, -9.0), "overshoot"),
            (62, (6.0, 12.0, 0.0), "smooth"),
            (78, g["hips_rot"], "smooth"),
        ],
        # Spine lags behind hips by 3 frames to create elastic kinetic whip!
        "spine_rot": [
            (0,  g["spine_rot"], "smooth"),
            (28, (46.0, 18.0, 10.0), "heavy_in"),
            (38, (-40.0, 20.0, -10.0), "whip"),
            (49, (-46.0, 18.0, -11.0), "overshoot"),
            (65, (8.0, 10.0, 0.0), "smooth"),
            (78, g["spine_rot"], "smooth"),
        ],
        # Grounded Footwork: Left foot plants forward aggressively on lunge; right heel lifts on follow-through
        "rf_pos": [
            (0,  g["rf_pos"], "smooth"),
            (18, (0.34, -0.34, 0.0), "smooth"),
            (36, (0.28, -0.18, 0.0), "whip"),
            (52, (0.26, -0.16, 0.0), "smooth"),
            (64, (0.24, -0.22, 0.08), "smooth"),
            (78, g["rf_pos"], "smooth"),
        ],
        "rf_yaw": [(0, 34.0, "smooth"), (26, 62.0, "heavy_in"), (38, 12.0, "whip"), (78, 34.0, "smooth")],
        "rf_heel_lift": [(0, 0.0, "smooth"), (28, 0.0, "smooth"), (38, 34.0, "whip"), (50, 28.0, "smooth"), (66, 0.0, "smooth"), (78, 0.0, "smooth")],

        "lf_pos": [
            (0,  g["lf_pos"], "smooth"),
            (14, (-0.18, 0.28, 0.07), "smooth"),
            (24, (-0.22, 0.44, 0.0), "heavy_out"),
            (54, (-0.22, 0.44, 0.0), "linear"),
            (66, (-0.20, 0.34, 0.07), "smooth"),
            (78, g["lf_pos"], "smooth"),
        ],
        "lf_yaw": [(0, -10.0, "smooth"), (24, -22.0, "smooth"), (54, -22.0, "linear"), (78, -10.0, "smooth")],
        "lf_heel_lift": [(0, 0.0, "smooth"), (78, 0.0, "smooth")],

        # Right Sword Arm: drags low behind right hip -> explodes wide across front -> overshoots far left -> recovers
        "r_hand_pos": [
            (0,  g["r_hand_pos"], "smooth"),
            (20, (0.52, -0.28, 0.84), "heavy_in"),
            (29, (0.56, -0.34, 0.80), "hold_breath"),
            (33, (0.44, 0.38, 0.94), "whip"),
            (37, (-0.06, 0.64, 1.02), "linear"),
            (42, (-0.48, 0.32, 1.06), "heavy_out"),
            (50, (-0.44, 0.24, 1.08), "overshoot"),
            (64, (0.12, 0.26, 1.08), "smooth"),
            (78, g["r_hand_pos"], "smooth"),
        ],
        "r_blade_dir": [
            (0,  g["r_blade_dir"], "smooth"),
            (28, (0.55, -0.80, -0.24), "heavy_in"),   # Blade drags low back-right!
            (33, (0.84, 0.52, -0.05), "whip"),        # Whipping wide out right-forward
            (37, (-0.08, 0.99, 0.06), "linear"),      # Peak contact slicing dead across front!
            (42, (-0.94, 0.28, 0.20), "heavy_out"),   # Wide committed follow-through left
            (50, (-0.86, 0.14, 0.42), "overshoot"),   # Weighty recoil bounce
            (64, (-0.45, 0.68, 0.56), "smooth"),
            (78, g["r_blade_dir"], "smooth"),
        ],
        "r_blade_palm": [
            (0,  g["r_blade_palm"], "smooth"),
            (28, (0.05, 0.12, -0.98), "smooth"),
            (37, (0.05, 0.00, -0.99), "whip"),
            (46, (0.10, -0.15, -0.98), "smooth"),
            (78, g["r_blade_palm"], "smooth"),
        ],
        "r_elbow_pole": [
            (0,  g["r_elbow_pole"], "smooth"),
            (28, (0.60, -0.75, -0.25), "smooth"),
            (38, (0.30, -0.50, -0.80), "whip"),
            (50, (-0.40, -0.60, -0.68), "smooth"),
            (78, g["r_elbow_pole"], "smooth"),
        ],

        # Left Arm: purposeful forward lead-sight in windup -> snapping hikite torque pull to ribcage on slash!
        "l_hand_pos": [
            (0,  g["l_hand_pos"], "smooth"),
            (26, (-0.08, 0.48, 1.06), "heavy_in"),    # Lead sighting balance arm
            (37, (-0.36, -0.10, 1.02), "whip"),       # Tight hikite torque pull driving hip whip!
            (50, (-0.34, -0.12, 1.04), "overshoot"),
            (78, g["l_hand_pos"], "smooth"),
        ],
        "l_blade_dir": [(0, g["l_blade_dir"], "smooth"), (26, (0.10, 0.95, 0.20), "smooth"), (38, (-0.50, -0.75, -0.35), "whip"), (78, g["l_blade_dir"], "smooth")],
        "l_blade_palm": [(0, g["l_blade_palm"], "smooth"), (38, (0.65, 0.20, -0.70), "smooth"), (78, g["l_blade_palm"], "smooth")],
        "l_elbow_pole": [(0, g["l_elbow_pole"], "smooth"), (38, (-0.85, -0.50, -0.20), "whip"), (78, g["l_elbow_pole"], "smooth")],
    }
    return 78, tracks


def build_1h_chained_cross_combo():
    """
    90f (1.50s): Fast Aggressive 2-Hit Cross Combo
      - Strike 1 (f0..f38, Active f19..f28): Crisp stepping downward right-to-left diagonal slash,
        landing compressed on the left hip with coiled rebound energy.
      - Strike 2 (f38..f90, Active f48..f57): Immediate explosive counter-pivot into a fierce rising
        left-to-right backhand cleave carrying momentum high-right, weighty recoil, step back to guard.
    """
    g = guard_1h()
    tracks = {
        "two_handed": False,
        "head_look_yaw": [(0, 0.0, "smooth"), (24, -6.0, "whip"), (54, 8.0, "whip"), (90, 0.0, "smooth")],
        "head_pitch": [(0, 4.0, "smooth"), (26, 14.0, "whip"), (55, -2.0, "whip"), (90, 4.0, "smooth")],
        "r_grip_curl": 0.96,
        "l_grip_curl": 0.92,

        "hips_pos": [
            (0,  g["hips_pos"], "smooth"),
            (15, (0.08, -0.04, 0.89), "heavy_in"),
            (25, (-0.06, 0.26, 0.84), "whip"),      # Hit 1 forward weight drop
            (37, (-0.10, 0.24, 0.81), "heavy_in"),  # Coiled low rebound gathering for Hit 2!
            (52, (0.10, 0.44, 0.88), "whip"),       # Hit 2 explosive surge rising through!
            (64, (0.12, 0.42, 0.90), "overshoot"),
            (90, g["hips_pos"], "smooth"),
        ],
        "hips_rot": [
            (0,  g["hips_rot"], "smooth"),
            (15, (44.0, 12.0, 4.0), "heavy_in"),
            (26, (-38.0, 20.0, -7.0), "whip"),
            (38, (-46.0, 22.0, -10.0), "heavy_in"),
            (51, (48.0, 12.0, 8.0), "whip"),
            (63, (54.0, 10.0, 9.0), "overshoot"),
            (90, g["hips_rot"], "smooth"),
        ],
        "spine_rot": [
            (0,  g["spine_rot"], "smooth"),
            (17, (38.0, 10.0, 6.0), "heavy_in"),
            (29, (-38.0, 18.0, -8.0), "whip"),
            (40, (-44.0, 20.0, -10.0), "heavy_in"),
            (54, (46.0, 6.0, 10.0), "whip"),
            (66, (50.0, 4.0, 10.0), "overshoot"),
            (90, g["spine_rot"], "smooth"),
        ],

        "rf_pos": [
            (0,  g["rf_pos"], "smooth"),
            (26, (0.24, -0.18, 0.0), "smooth"),
            (42, (0.28, 0.14, 0.11), "smooth"),     # Steps right foot aggressively forward for Hit 2!
            (50, (0.30, 0.54, 0.0), "whip"),
            (68, (0.30, 0.54, 0.0), "linear"),
            (80, (0.24, 0.14, 0.08), "smooth"),
            (90, g["rf_pos"], "smooth"),
        ],
        "rf_yaw": [(0, 34.0, "smooth"), (26, 10.0, "whip"), (50, 44.0, "whip"), (90, 34.0, "smooth")],
        "rf_heel_lift": [(0, 0.0, "smooth"), (26, 26.0, "whip"), (40, 12.0, "smooth"), (50, 0.0, "smooth"), (90, 0.0, "smooth")],

        "lf_pos": [
            (0,  g["lf_pos"], "smooth"),
            (16, (-0.20, 0.36, 0.0), "smooth"),
            (52, (-0.20, 0.32, 0.0), "smooth"),
            (72, (-0.18, 0.28, 0.05), "smooth"),
            (90, g["lf_pos"], "smooth"),
        ],
        "lf_yaw": [(0, -10.0, "smooth"), (26, -24.0, "whip"), (54, 16.0, "whip"), (90, -10.0, "smooth")],
        "lf_heel_lift": [(0, 0.0, "smooth"), (46, 0.0, "smooth"), (56, 30.0, "whip"), (68, 22.0, "smooth"), (82, 0.0, "smooth"), (90, 0.0, "smooth")],

        "r_hand_pos": [
            (0,  g["r_hand_pos"], "smooth"),
            (16, (0.44, -0.08, 1.46), "heavy_in"),  # Hit 1 high right gather
            (22, (0.14, 0.58, 1.18), "whip"),       # Hit 1 slashing diagonally down-center
            (28, (-0.38, 0.34, 0.80), "heavy_out"), # Hit 1 deep low-left finish!
            (39, (-0.44, 0.24, 0.74), "heavy_in"),  # Rebound coil low-left
            (49, (0.04, 0.66, 1.06), "whip"),       # Hit 2 rising backhand surge across!
            (56, (0.50, 0.36, 1.44), "heavy_out"),  # Hit 2 dramatic high-right finish!
            (66, (0.48, 0.24, 1.42), "overshoot"),
            (90, g["r_hand_pos"], "smooth"),
        ],
        "r_blade_dir": [
            (0,  g["r_blade_dir"], "smooth"),
            (16, (0.48, -0.42, 0.77), "heavy_in"),
            (22, (-0.12, 0.96, 0.24), "whip"),
            (29, (-0.78, 0.42, -0.46), "heavy_out"),
            (39, (-0.82, 0.22, -0.52), "heavy_in"),
            (49, (0.12, 0.96, 0.26), "whip"),
            (57, (0.76, 0.28, 0.58), "heavy_out"),
            (66, (0.68, 0.18, 0.70), "overshoot"),
            (90, g["r_blade_dir"], "smooth"),
        ],
        "r_blade_palm": [
            (0,  g["r_blade_palm"], "smooth"),
            (16, (-0.55, 0.40, -0.72), "smooth"),
            (28, (-0.42, -0.35, -0.82), "whip"),
            (40, (0.50, -0.25, 0.82), "smooth"),    # Flip wrist cleanly for rising backhand edge!
            (56, (0.45, 0.30, 0.84), "whip"),
            (90, g["r_blade_palm"], "smooth"),
        ],
        "r_elbow_pole": [
            (0,  g["r_elbow_pole"], "smooth"),
            (16, (0.75, -0.45, -0.45), "smooth"),
            (29, (-0.45, -0.60, -0.66), "whip"),
            (56, (0.78, -0.55, -0.28), "whip"),
            (90, g["r_elbow_pole"], "smooth"),
        ],

        # Left Arm alternates hikite pull <-> balance guard opposite each strike!
        "l_hand_pos": [
            (0,  g["l_hand_pos"], "smooth"),
            (16, (-0.12, 0.44, 1.16), "smooth"),
            (28, (-0.34, -0.10, 1.02), "whip"),     # Hikite pull on Hit 1
            (40, (-0.28, 0.08, 1.00), "smooth"),
            (56, (-0.24, 0.36, 1.12), "whip"),      # Counterbalance guard on Hit 2
            (90, g["l_hand_pos"], "smooth"),
        ],
        "l_blade_dir": [(0, g["l_blade_dir"], "smooth"), (28, (-0.45, -0.72, -0.45), "whip"), (56, (0.15, 0.85, 0.45), "whip"), (90, g["l_blade_dir"], "smooth")],
        "l_blade_palm": [(0, g["l_blade_palm"], "smooth"), (90, g["l_blade_palm"], "smooth")],
        "l_elbow_pole": [(0, g["l_elbow_pole"], "smooth"), (28, (-0.85, -0.50, -0.20), "whip"), (90, g["l_elbow_pole"], "smooth")],
    }
    return 90, tracks


def build_1h_lunging_piercer():
    """
    80f (1.33s): Committed Sprinter-Coil Gap-Closing Lunge Thrust
      - Anticipation (f0..f28): Drops into deep low sprinter crouch (hips 0.77 m), draws sword hilt tight
        back beside right hip with blade level pointing dead at opponent like a spear.
      - Explosive Thrust (f28..f42): Launches entire body forward horizontally (front knee deeply bent,
        rear leg fully driving off lifted heel), extending spine + shoulder + right arm into a razor-long
        horizontal anime piercing silhouette!
      - Hold/Recoil & Recovery (f42..f80): Absorbs lunge momentum, snaps blade back cleanly, steps upright.
    """
    g = guard_1h()
    tracks = {
        "two_handed": False,
        "head_look_yaw": [(0, 0.0, "smooth"), (28, 4.0, "heavy_in"), (40, -6.0, "whip"), (80, 0.0, "smooth")],
        "head_pitch": [(0, 4.0, "smooth"), (28, 16.0, "heavy_in"), (40, 22.0, "whip"), (80, 4.0, "smooth")],
        "r_grip_curl": 0.96,
        "l_grip_curl": 0.92,

        "hips_pos": [
            (0,  g["hips_pos"], "smooth"),
            (18, (0.06, -0.20, 0.79), "heavy_in"),
            (27, (0.08, -0.22, 0.76), "hold_breath"),
            (37, (-0.02, 0.42, 0.78), "whip"),      # Deep long horizontal lunge!
            (49, (-0.03, 0.46, 0.80), "overshoot"),
            (66, (0.01, 0.16, 0.91), "heavy_out"),
            (80, g["hips_pos"], "smooth"),
        ],
        "hips_rot": [
            (0,  g["hips_rot"], "smooth"),
            (26, (48.0, 24.0, 4.0), "heavy_in"),
            (37, (-24.0, 32.0, -4.0), "whip"),
            (49, (-28.0, 30.0, -4.0), "overshoot"),
            (80, g["hips_rot"], "smooth"),
        ],
        "spine_rot": [
            (0,  g["spine_rot"], "smooth"),
            (28, (34.0, 22.0, 6.0), "heavy_in"),
            (39, (-32.0, 24.0, -4.0), "whip"),      # Full forward inclination projecting huge from 45-deg ortho!
            (51, (-34.0, 22.0, -4.0), "overshoot"),
            (80, g["spine_rot"], "smooth"),
        ],

        "rf_pos": [
            (0,  g["rf_pos"], "smooth"),
            (26, (0.26, -0.44, 0.0), "heavy_in"),   # Rear drive foot loaded far back
            (38, (0.24, -0.34, 0.0), "whip"),       # Pushes off toe, dragging slightly behind lunge
            (54, (0.24, -0.32, 0.0), "smooth"),
            (68, (0.22, -0.26, 0.08), "smooth"),
            (80, g["rf_pos"], "smooth"),
        ],
        "rf_yaw": [(0, 34.0, "smooth"), (26, 48.0, "heavy_in"), (40, 22.0, "whip"), (80, 34.0, "smooth")],
        "rf_heel_lift": [(0, 0.0, "smooth"), (27, 16.0, "heavy_in"), (39, 48.0, "whip"), (52, 42.0, "smooth"), (68, 0.0, "smooth"), (80, 0.0, "smooth")],

        "lf_pos": [
            (0,  g["lf_pos"], "smooth"),
            (26, (-0.18, 0.16, 0.0), "heavy_in"),
            (32, (-0.20, 0.44, 0.11), "whip"),      # Explosive front lunge step!
            (38, (-0.20, 0.68, 0.0), "heavy_out"),
            (54, (-0.20, 0.68, 0.0), "linear"),
            (68, (-0.18, 0.44, 0.09), "smooth"),
            (80, g["lf_pos"], "smooth"),
        ],
        "lf_yaw": [(0, -10.0, "smooth"), (38, -8.0, "smooth"), (80, -10.0, "smooth")],
        "lf_heel_lift": [(0, 0.0, "smooth"), (80, 0.0, "smooth")],

        "r_hand_pos": [
            (0,  g["r_hand_pos"], "smooth"),
            (22, (0.34, -0.30, 0.86), "heavy_in"),  # Pulled coiled right beside right hip!
            (29, (0.36, -0.34, 0.84), "hold_breath"),
            (38, (0.04, 0.96, 1.04), "whip"),       # Maximum straight-line piercing extension!
            (50, (0.06, 0.92, 1.03), "overshoot"),
            (66, (0.24, 0.36, 1.06), "heavy_out"),
            (80, g["r_hand_pos"], "smooth"),
        ],
        "r_blade_dir": [
            (0,  g["r_blade_dir"], "smooth"),
            (28, (-0.06, 0.99, 0.08), "heavy_in"),  # Blade aimed dead level like a lance!
            (39, (-0.02, 1.00, 0.02), "whip"),
            (52, (-0.04, 0.99, 0.06), "smooth"),
            (80, g["r_blade_dir"], "smooth"),
        ],
        "r_blade_palm": [(0, g["r_blade_palm"], "smooth"), (28, (-0.98, 0.0, -0.15), "smooth"), (40, (-0.96, 0.0, -0.25), "whip"), (80, g["r_blade_palm"], "smooth")],
        "r_elbow_pole": [(0, g["r_elbow_pole"], "smooth"), (28, (0.45, -0.82, -0.34), "heavy_in"), (39, (0.45, -0.40, -0.78), "whip"), (80, g["r_elbow_pole"], "smooth")],

        # Left Arm snaps tight into crisp bent-elbow hikite pull beside left ribcage (zero floating rear arm!)
        "l_hand_pos": [
            (0,  g["l_hand_pos"], "smooth"),
            (26, (-0.12, 0.42, 0.94), "heavy_in"),  # Sighting target low
            (39, (-0.28, -0.14, 0.86), "whip"),     # Tight bent-elbow hikite torque anchor at hip
            (52, (-0.26, -0.12, 0.88), "overshoot"),
            (80, g["l_hand_pos"], "smooth"),
        ],
        "l_blade_dir": [(0, g["l_blade_dir"], "smooth"), (39, (-0.25, -0.88, -0.35), "whip"), (80, g["l_blade_dir"], "smooth")],
        "l_blade_palm": [(0, g["l_blade_palm"], "smooth"), (80, g["l_blade_palm"], "smooth")],
        "l_elbow_pole": [(0, g["l_elbow_pole"], "smooth"), (39, (-0.75, -0.58, -0.32), "whip"), (80, g["l_elbow_pole"], "smooth")],
    }
    return 80, tracks


def build_2h_overhead_breaker():
    """
    96f (1.60s): Heavy Two-Handed Overhead Slam (BOTH Hands Locked on Hilt!)
      - Heavy Hoist Anticipation (f0..f36): Shifts entire body weight backward onto right heel,
        arches chest back (-18 deg), lifts Runed Cleaver high overhead/behind shoulder with visible steel weight,
        brief suspended apex hang (f30..f38).
      - Violent Gravity Drop Slam (f38..f49): Drops hips down to 0.72 m stepping left foot hard forward,
        whipping spine forward (+34 deg!) and chopping blade straight down to floor level!
      - Ground Impact Bounce / Recoil (f49..f62): Subtle elastic rebound where heavy impact shakes arms & chest.
      - Effortful Heavy Lift Recovery (f62..f96): Heaves heavy blade deliberately back up into 2H Guard.
    """
    g = guard_2h()
    tracks = {
        "two_handed": True,
        "head_look_yaw": [(0, 0.0, "smooth"), (34, 6.0, "heavy_in"), (48, -4.0, "whip"), (96, 0.0, "smooth")],
        "head_pitch": [(0, 5.0, "smooth"), (34, -10.0, "heavy_in"), (48, 26.0, "whip"), (62, 18.0, "smooth"), (96, 5.0, "smooth")],
        "r_grip_curl": 0.96,
        "l_grip_curl": 0.96,

        "hips_pos": [
            (0,  g["hips_pos"], "smooth"),
            (24, (0.06, -0.18, 0.98), "heavy_in"),   # Weight shifts back onto rear heel during heavy lift!
            (35, (0.05, -0.20, 1.00), "hold_breath"), # Suspended apex poise
            (46, (-0.02, 0.34, 0.72), "whip"),        # Massive full-body weight drop into ground slam!
            (54, (-0.02, 0.36, 0.76), "overshoot"),   # Impact recoil bounce up 4 cm
            (64, (-0.01, 0.30, 0.75), "smooth"),
            (82, (0.02, 0.12, 0.88), "heavy_in"),     # Effortful rise lifting heavy blade
            (96, g["hips_pos"], "smooth"),
        ],
        "hips_rot": [
            (0,  g["hips_rot"], "smooth"),
            (34, (18.0, -8.0, 2.0), "heavy_in"),
            (46, (-14.0, 30.0, -3.0), "whip"),
            (56, (-16.0, 26.0, -3.0), "overshoot"),
            (96, g["hips_rot"], "smooth"),
        ],
        "spine_rot": [
            (0,  g["spine_rot"], "smooth"),
            (36, (14.0, -18.0, 4.0), "heavy_in"),     # Chest arches back countering heavy hoisted steel!
            (48, (-16.0, 34.0, -4.0), "whip"),        # Full forward slam crunch
            (56, (-14.0, 26.0, -3.0), "overshoot"),   # Recoil snap
            (72, (4.0, 20.0, 0.0), "heavy_in"),
            (96, g["spine_rot"], "smooth"),
        ],

        "rf_pos": [
            (0,  g["rf_pos"], "smooth"),
            (34, (0.24, -0.34, 0.0), "heavy_in"),
            (48, (0.24, -0.32, 0.0), "linear"),
            (74, (0.24, -0.28, 0.06), "smooth"),
            (96, g["rf_pos"], "smooth"),
        ],
        "rf_yaw": [(0, 38.0, "smooth"), (34, 42.0, "smooth"), (48, 22.0, "whip"), (96, 38.0, "smooth")],
        "rf_heel_lift": [(0, 0.0, "smooth"), (36, 0.0, "smooth"), (48, 42.0, "whip"), (64, 34.0, "smooth"), (82, 0.0, "smooth"), (96, 0.0, "smooth")],

        "lf_pos": [
            (0,  g["lf_pos"], "smooth"),
            (34, (-0.19, 0.22, 0.0), "heavy_in"),     # Stays heavily planted during overhead hoist (zero flamingo lift!)
            (39, (-0.21, 0.40, 0.045), "whip"),       # Low skimming heavy driving step forward!
            (44, (-0.22, 0.58, 0.0), "heavy_out"),    # Heavy stomping step forward powering the slam!
            (68, (-0.22, 0.58, 0.0), "linear"),
            (82, (-0.20, 0.38, 0.06), "smooth"),
            (96, g["lf_pos"], "smooth"),
        ],
        "lf_yaw": [(0, -8.0, "smooth"), (44, -12.0, "smooth"), (96, -8.0, "smooth")],
        "lf_heel_lift": [(0, 0.0, "smooth"), (96, 0.0, "smooth")],

        # Right Hand (with Left Hand locked to lower hilt!) hoists high overhead -> slams straight down to floor!
        "r_hand_pos": [
            (0,  g["r_hand_pos"], "smooth"),
            (22, (0.14, 0.06, 1.62), "heavy_in"),
            (35, (0.10, -0.10, 1.76), "hold_breath"), # Dramatic high apex overhead!
            (42, (0.04, 0.52, 1.44), "whip"),         # Peak overhead arc slicing down
            (48, (0.00, 0.64, 0.56), "linear"),       # Ground-shattering low impact!
            (55, (0.00, 0.58, 0.68), "overshoot"),    # Heavy impact recoil bounce!
            (66, (0.02, 0.54, 0.62), "smooth"),       # Heavy weight settle before lifting
            (82, (0.10, 0.38, 0.90), "heavy_in"),     # Effortful two-handed heave back up
            (96, g["r_hand_pos"], "smooth"),
        ],
        "r_blade_dir": [
            (0,  g["r_blade_dir"], "smooth"),
            (22, (0.16, -0.45, 0.88), "heavy_in"),
            (36, (0.12, -0.84, 0.52), "hold_breath"), # Heavy blade tips back behind head at apex!
            (42, (0.02, 0.52, 0.85), "whip"),         # Vertical whip over top
            (48, (-0.02, 0.86, -0.50), "linear"),     # Blade tip slams straight into ground!
            (55, (-0.02, 0.94, -0.30), "overshoot"),  # Elastic steel bounce
            (66, (-0.02, 0.88, -0.44), "smooth"),
            (82, (-0.22, 0.72, 0.36), "heavy_in"),
            (96, g["r_blade_dir"], "smooth"),
        ],
        "r_blade_palm": [
            (0,  g["r_blade_palm"], "smooth"),
            (35, (-0.98, 0.0, 0.14), "smooth"),       # Vertical cutting plane dead straight down!
            (48, (-0.98, 0.0, -0.14), "whip"),
            (72, (-0.88, -0.25, 0.25), "smooth"),
            (96, g["r_blade_palm"], "smooth"),
        ],
        "r_elbow_pole": [
            (0,  g["r_elbow_pole"], "smooth"),
            (35, (0.55, 0.65, -0.50), "heavy_in"),
            (48, (0.72, -0.38, -0.58), "whip"),
            (96, g["r_elbow_pole"], "smooth"),
        ],
        "l_elbow_pole": [
            (0,  g["l_elbow_pole"], "smooth"),
            (35, (-0.55, 0.65, -0.50), "heavy_in"),
            (48, (-0.72, -0.38, -0.58), "whip"),
            (96, g["l_elbow_pole"], "smooth"),
        ],
    }
    return 96, tracks


def build_2h_whirlwind_cleave():
    """
    112f (1.87s): Special Ability — Full-Body 360-Degree Rotational Momentum Cleave!
      - Deep Coiled Charge (f0..f40): Drops into low coiled crouch (hips 0.79 m), winds hips (+54) and
        spine (+52 -> +106 deg!) far right with heavy two-handed blade trailing low behind right flank.
      - Explosive 360-Degree Spin Cleave (f40..f68): Pivots explosively CCW (-360 deg total!) around
        planted foot while surging forward; hips lead spin by ~25 deg while chest & heavy blade drag
        behind with true centrifugal sweep, slicing a dramatic wide 360-deg horizontal storm!
      - Braced Skid-Stop Overshoot (f68..f84): Plants wide low braced stance absorbing rotational momentum,
        blade sweeping past left flank with heavy follow-through recoil!
      - Weighted Recovery (f84..f112): Unwinds back into poised 2H Guard.
    """
    g = guard_2h()

    # Build continuous 360-deg CCW spin vectors cleanly in character space!
    # At spin angle theta (deg CCW = negative yaw_right):
    #   direction vector (right, fwd) = (-sin(theta), cos(theta)) -> wait:
    #   +yaw_right turns fwd(0,1) toward right(1,0), so yaw_r = angle:
    #     facing(yaw_r) = (sin(yaw_r), cos(yaw_r))
    #     right_of(yaw_r) = (cos(yaw_r), -sin(yaw_r))
    def spin_hand_and_blade(yaw_r_deg, radius=0.58, z_h=0.98, blade_lag_deg=32.0, blade_up=0.06):
        # Sweeping CCW (decreasing yaw_r_deg): blade trails BEHIND (+yaw_r) due to heavy rotational inertia!
        rad = math.radians(yaw_r_deg)
        hr = math.sin(rad) * radius
        hf = math.cos(rad) * radius
        brad = math.radians(yaw_r_deg + blade_lag_deg)
        br = math.sin(brad)
        bf = math.cos(brad)
        return (hr, hf, z_h), (br, bf, blade_up)

    # Key spin milestones (wide athletic sweep radius + centrifugal lean!)
    h40, b40 = spin_hand_and_blade(118.0, radius=0.54, z_h=0.80, blade_lag_deg=36.0, blade_up=-0.16)
    h47, b47 = spin_hand_and_blade(15.0,  radius=0.64, z_h=0.92, blade_lag_deg=40.0, blade_up=-0.04)
    h53, b53 = spin_hand_and_blade(-95.0, radius=0.66, z_h=0.96, blade_lag_deg=38.0, blade_up=0.04)
    h59, b59 = spin_hand_and_blade(-205.0, radius=0.64, z_h=0.95, blade_lag_deg=34.0, blade_up=0.05)
    h65, b65 = spin_hand_and_blade(-315.0, radius=0.66, z_h=0.92, blade_lag_deg=26.0, blade_up=0.02)
    h72, b72 = spin_hand_and_blade(-418.0, radius=0.56, z_h=0.96, blade_lag_deg=12.0, blade_up=0.14)  # -58 deg left overshoot!
    h82, b82 = spin_hand_and_blade(-410.0, radius=0.48, z_h=1.00, blade_lag_deg=8.0,  blade_up=0.26)

    # Keep elbow poles smoothly oriented behind the spinning body
    def spin_pole(yaw_r_deg, side_sign):
        rad = math.radians(yaw_r_deg + side_sign * 70.0)
        return (math.sin(rad) * 0.72, -math.cos(rad) * 0.55, -0.45)

    tracks = {
        "two_handed": True,
        "head_look_yaw": [(0, 0.0, "smooth"), (40, 12.0, "heavy_in"), (68, -12.0, "smooth"), (112, 0.0, "smooth")],
        "head_pitch": [(0, 5.0, "smooth"), (38, 16.0, "heavy_in"), (68, 18.0, "smooth"), (112, 5.0, "smooth")],
        "r_grip_curl": 0.96,
        "l_grip_curl": 0.96,

        "hips_pos": [
            (0,   g["hips_pos"], "smooth"),
            (22,  (0.14, -0.14, 0.80), "heavy_in"),
            (38,  (0.16, -0.16, 0.77), "hold_breath"),  # Tense low compressed coil!
            (52,  (0.02, 0.14, 0.86), "whip"),          # Surging into 360 spin!
            (66,  (-0.08, 0.34, 0.78), "linear"),       # Braced low catch at spin finish!
            (80,  (-0.10, 0.38, 0.81), "overshoot"),    # Momentum skid settle
            (96,  (0.00, 0.16, 0.89), "heavy_out"),
            (112, g["hips_pos"], "smooth"),
        ],
        # Continuous CCW 360-deg rotation (-360 deg = full revolution, ending cleanly at +26 - 360 = -334 deg!)
        "hips_rot": [
            (0,   (26.0, 11.0, 0.0), "smooth"),
            (36,  (58.0, 22.0, 8.0), "heavy_in"),
            (46,  (-38.0, 18.0, -6.0), "whip"),         # Hips lead the 360 launch!
            (55,  (-175.0, 16.0, -4.0), "linear"),
            (64,  (-315.0, 22.0, -8.0), "linear"),
            (72,  (-398.0, 24.0, -10.0), "heavy_out"),  # -38 deg left braced overshoot!
            (82,  (-394.0, 20.0, -8.0), "overshoot"),
            (112, (-334.0, 11.0, 0.0), "smooth"),       # Exact 26 - 360 = seamless return to 2H Guard!
        ],
        "spine_rot": [
            (0,   g["spine_rot"], "smooth"),
            (40,  (50.0, 18.0, 10.0), "heavy_in"),      # Extreme upper-body coil (+108 deg total!)
            (50,  (24.0, 16.0, 6.0), "whip"),           # Torso lags behind hips during spin (elastic torque!)
            (62,  (-18.0, 18.0, -6.0), "linear"),       # Torso whips ahead to complete cleave!
            (74,  (-42.0, 18.0, -10.0), "heavy_out"),
            (84,  (-36.0, 16.0, -8.0), "overshoot"),
            (112, g["spine_rot"], "smooth"),
        ],

        # Wide circular pivot footwork: Left foot anchors cleanly on the ground while Right foot orbits wide around it (zero knee bunching!)
        "rf_pos": [
            (0,   g["rf_pos"], "smooth"),
            (36,  (0.36, -0.36, 0.0), "heavy_in"),
            (46,  (0.46, 0.14, 0.08), "whip"),          # Wide circular step outside-right!
            (54,  (0.08, 0.56, 0.09), "linear"),        # Wide front-arc swing around pivot foot!
            (61,  (-0.36, 0.12, 0.06), "linear"),       # Wide left-rear sweep!
            (69,  (0.30, -0.28, 0.0), "heavy_out"),     # Heavy wide rear catch stance!
            (86,  (0.30, -0.28, 0.0), "linear"),
            (112, g["rf_pos"], "smooth"),
        ],
        "rf_yaw": [
            (0, 38.0, "smooth"), (38, 66.0, "heavy_in"), (54, -140.0, "linear"),
            (69, -322.0, "heavy_out"), (112, -322.0, "smooth"),
        ],
        "rf_heel_lift": [(0, 0.0, "smooth"), (44, 14.0, "whip"), (69, 28.0, "smooth"), (86, 18.0, "smooth"), (102, 0.0, "smooth"), (112, 0.0, "smooth")],

        "lf_pos": [
            (0,   g["lf_pos"], "smooth"),
            (36,  (-0.22, 0.24, 0.0), "heavy_in"),
            (54,  (-0.16, 0.22, 0.0), "linear"),        # Firm grounded ball-of-foot pivot anchor!
            (62,  (-0.22, 0.42, 0.04), "whip"),
            (68,  (-0.26, 0.58, 0.0), "heavy_out"),     # Deep wide front catch foot absorbing spin momentum!
            (86,  (-0.26, 0.58, 0.0), "linear"),
            (98,  (-0.22, 0.40, 0.06), "smooth"),
            (112, g["lf_pos"], "smooth"),
        ],
        "lf_yaw": [
            (0, -8.0, "smooth"), (38, -14.0, "smooth"), (54, -190.0, "linear"),
            (68, -384.0, "heavy_out"), (112, -368.0, "smooth"),
        ],
        "lf_heel_lift": [(0, 0.0, "smooth"), (46, 16.0, "whip"), (60, 14.0, "linear"), (68, 0.0, "heavy_out"), (112, 0.0, "smooth")],

        "r_hand_pos": [
            (0,   g["r_hand_pos"], "smooth"),
            (28,  (0.42, -0.26, 0.84), "heavy_in"),
            (40,  h40, "hold_breath"),
            (47,  h47, "whip"),
            (53,  h53, "linear"),
            (59,  h59, "linear"),
            (65,  h65, "linear"),
            (72,  h72, "heavy_out"),
            (82,  h82, "overshoot"),
            (98,  (0.06, 0.34, 1.06), "smooth"),
            (112, g["r_hand_pos"], "smooth"),
        ],
        "r_blade_dir": [
            (0,   g["r_blade_dir"], "smooth"),
            (40,  b40, "heavy_in"),
            (47,  b47, "whip"),
            (53,  b53, "linear"),
            (59,  b59, "linear"),
            (65,  b65, "linear"),
            (72,  b72, "heavy_out"),
            (82,  b82, "overshoot"),
            (98,  (-0.52, 0.54, 0.66), "smooth"),
            (112, g["r_blade_dir"], "smooth"),
        ],
        "r_blade_palm": [
            (0,   g["r_blade_palm"], "smooth"),
            (40,  (0.0, 0.08, -0.99), "smooth"),
            (72,  (0.08, -0.10, -0.99), "smooth"),
            (112, g["r_blade_palm"], "smooth"),
        ],
        "r_elbow_pole": [
            (0,   g["r_elbow_pole"], "smooth"),
            (40,  spin_pole(108.0, 1.0), "heavy_in"),
            (50,  spin_pole(-30.0, 1.0), "linear"),
            (60,  spin_pole(-190.0, 1.0), "linear"),
            (72,  spin_pole(-398.0, 1.0), "heavy_out"),
            (112, g["r_elbow_pole"], "smooth"),
        ],
        "l_elbow_pole": [
            (0,   g["l_elbow_pole"], "smooth"),
            (40,  spin_pole(108.0, -1.0), "heavy_in"),
            (50,  spin_pole(-30.0, -1.0), "linear"),
            (60,  spin_pole(-190.0, -1.0), "linear"),
            (72,  spin_pole(-398.0, -1.0), "heavy_out"),
            (112, g["l_elbow_pole"], "smooth"),
        ],
    }
    return 112, tracks


def build_dw_twin_cross_flurry():
    """
    104f (1.73s): Coordinated 3-Beat Dual-Wielding Choreography (Right Cleaver + Left Xiphos!)
      - Beat 1 (f0..f30, Active f15..f23): Left Xiphos leads with a fast snapping inward horizontal hook
        as hips twist right (+42 deg); Right Cleaver simultaneously hoists high-right loading Beat 2!
      - Beat 2 (f30..f54, Active f37..f45): Right Cleaver crashes down diagonally right-to-left as hips
        whip hard left (-44 deg); Left Xiphos coils low-left preparing the twin finisher!
      - Beat 3 (f54..f104, Active f68..f77): Dramatic anime Dual-Wield X-Gather — hips drop deep (0.76 m)
        and BOTH arms spread wide back like twin scythes (f54..f66), then scissor-cross explosively forward
        in a full-body lunging Twin X-Rend (f67..f78), wide rebound flare (f79..f88), snap back to DW guard!
    """
    g = guard_dw()
    tracks = {
        "two_handed": False,
        "head_look_yaw": [(0, 0.0, "smooth"), (22, 6.0, "whip"), (44, -8.0, "whip"), (76, 0.0, "whip"), (104, 0.0, "smooth")],
        "head_pitch": [(0, 4.0, "smooth"), (22, 10.0, "whip"), (44, 14.0, "whip"), (64, 18.0, "heavy_in"), (76, 22.0, "whip"), (104, 4.0, "smooth")],
        "r_grip_curl": 0.96,
        "l_grip_curl": 0.96,

        "hips_pos": [
            (0,   g["hips_pos"], "smooth"),
            (14,  (-0.06, -0.02, 0.85), "heavy_in"),
            (23,  (0.06, 0.16, 0.84), "whip"),       # Beat 1 left hook weight transfer
            (43,  (-0.08, 0.26, 0.82), "whip"),      # Beat 2 right cleave drop
            (63,  (0.00, 0.04, 0.76), "heavy_in"),   # Beat 3 deep coiled X-gather!
            (75,  (0.00, 0.44, 0.79), "whip"),       # Beat 3 explosive lunging twin X-rend!
            (86,  (0.00, 0.46, 0.82), "overshoot"),
            (104, g["hips_pos"], "smooth"),
        ],
        "hips_rot": [
            (0,   g["hips_rot"], "smooth"),
            (13,  (-26.0, 14.0, -4.0), "heavy_in"),
            (23,  (38.0, 18.0, 6.0), "whip"),        # Whip right powering Left Xiphos hook!
            (43,  (-42.0, 22.0, -8.0), "whip"),      # Counter-whip left powering Right Cleaver chop!
            (64,  (0.0, 24.0, 0.0), "heavy_in"),     # Squared low coil for twin scissor!
            (75,  (0.0, 28.0, 0.0), "whip"),         # Explosive forward chest drive!
            (86,  (2.0, 22.0, 0.0), "overshoot"),
            (104, g["hips_rot"], "smooth"),
        ],
        "spine_rot": [
            (0,   g["spine_rot"], "smooth"),
            (15,  (-28.0, 10.0, -5.0), "heavy_in"),
            (25,  (36.0, 14.0, 7.0), "whip"),
            (45,  (-40.0, 18.0, -9.0), "whip"),
            (65,  (0.0, -10.0, 0.0), "heavy_in"),    # Chest opens wide on X-gather!
            (76,  (0.0, 32.0, 0.0), "whip"),         # Violent forward torso snap on twin cross!
            (87,  (0.0, 22.0, 0.0), "overshoot"),
            (104, g["spine_rot"], "smooth"),
        ],

        "rf_pos": [
            (0,   g["rf_pos"], "smooth"),
            (22,  (0.28, 0.12, 0.0), "whip"),
            (44,  (0.26, 0.04, 0.0), "smooth"),
            (64,  (0.32, -0.22, 0.0), "heavy_in"),
            (76,  (0.28, -0.18, 0.0), "whip"),
            (104, g["rf_pos"], "smooth"),
        ],
        "rf_yaw": [(0, 32.0, "smooth"), (22, 40.0, "whip"), (44, 14.0, "whip"), (66, 36.0, "smooth"), (104, 32.0, "smooth")],
        "rf_heel_lift": [(0, 0.0, "smooth"), (44, 24.0, "whip"), (64, 0.0, "smooth"), (76, 38.0, "whip"), (90, 20.0, "smooth"), (104, 0.0, "smooth")],

        "lf_pos": [
            (0,   g["lf_pos"], "smooth"),
            (22,  (-0.22, 0.22, 0.0), "smooth"),
            (44,  (-0.24, 0.40, 0.0), "whip"),
            (64,  (-0.26, 0.26, 0.0), "heavy_in"),
            (70,  (-0.24, 0.48, 0.11), "whip"),
            (75,  (-0.24, 0.64, 0.0), "heavy_out"),  # Heavy forward catch lunge on Twin X-Rend!
            (90,  (-0.24, 0.64, 0.0), "linear"),
            (98,  (-0.23, 0.42, 0.08), "smooth"),
            (104, g["lf_pos"], "smooth"),
        ],
        "lf_yaw": [(0, -16.0, "smooth"), (44, -22.0, "whip"), (75, -14.0, "smooth"), (104, -16.0, "smooth")],
        "lf_heel_lift": [(0, 0.0, "smooth"), (23, 22.0, "whip"), (36, 0.0, "smooth"), (104, 0.0, "smooth")],

        # RIGHT CLEAVER: Coils high during Beat 1 -> heavy diagonal chop Beat 2 -> wide wing gather -> twin X-cross Beat 3!
        "r_hand_pos": [
            (0,   g["r_hand_pos"], "smooth"),
            (24,  (0.46, -0.14, 1.48), "heavy_in"),  # Coiled high-right while Left strikes!
            (38,  (0.18, 0.56, 1.18), "whip"),       # Beat 2 heavy diagonal cleave!
            (46,  (-0.34, 0.36, 0.80), "heavy_out"),
            (65,  (0.58, -0.14, 1.18), "heavy_in"),  # Beat 3 wide right gather!
            (74,  (-0.24, 0.64, 0.94), "whip"),      # Beat 3 explosive forward scissor cross!
            (84,  (-0.34, 0.54, 0.92), "overshoot"),
            (104, g["r_hand_pos"], "smooth"),
        ],
        "r_blade_dir": [
            (0,   g["r_blade_dir"], "smooth"),
            (24,  (0.55, -0.45, 0.70), "heavy_in"),
            (38,  (-0.10, 0.96, 0.24), "whip"),
            (46,  (-0.76, 0.42, -0.48), "heavy_out"),
            (65,  (0.82, -0.42, 0.38), "heavy_in"),  # Wide twin-scythe silhouette!
            (74,  (-0.76, 0.62, -0.18), "whip"),     # Crisp X-cross slash!
            (84,  (-0.72, 0.52, -0.28), "overshoot"),
            (104, g["r_blade_dir"], "smooth"),
        ],
        "r_blade_palm": [
            (0,   g["r_blade_palm"], "smooth"),
            (38,  (-0.40, -0.25, -0.88), "whip"),
            (65,  (-0.25, 0.15, -0.95), "smooth"),
            (74,  (-0.15, -0.20, -0.96), "whip"),
            (104, g["r_blade_palm"], "smooth"),
        ],
        "r_elbow_pole": [
            (0,   g["r_elbow_pole"], "smooth"),
            (24,  (0.75, -0.45, -0.45), "smooth"),
            (46,  (-0.45, -0.55, -0.70), "whip"),
            (65,  (0.65, -0.68, -0.32), "heavy_in"),
            (74,  (0.20, -0.50, -0.84), "whip"),
            (104, g["r_elbow_pole"], "smooth"),
        ],

        # LEFT XIPHOS: Fast snapping lead hook Beat 1 -> coils tight during Beat 2 -> wide gather -> twin X-cross Beat 3!
        "l_hand_pos": [
            (0,   g["l_hand_pos"], "smooth"),
            (13,  (-0.48, -0.06, 1.00), "heavy_in"), # Fast windup left
            (21,  (0.28, 0.52, 1.06), "whip"),       # Beat 1 snapping left-to-right hook!
            (32,  (-0.22, 0.18, 0.98), "heavy_out"),
            (46,  (-0.38, -0.14, 0.96), "smooth"),   # Compact torque tuck during Right chop
            (65,  (-0.56, -0.14, 1.14), "heavy_in"), # Beat 3 wide left gather mirroring Right!
            (74,  (0.24, 0.64, 1.04), "whip"),       # Beat 3 explosive forward scissor cross over Right Cleaver!
            (84,  (0.32, 0.54, 1.06), "overshoot"),
            (104, g["l_hand_pos"], "smooth"),
        ],
        "l_blade_dir": [
            (0,   g["l_blade_dir"], "smooth"),
            (13,  (-0.82, -0.45, 0.25), "heavy_in"),
            (21,  (0.84, 0.52, 0.12), "whip"),       # Sharp slicing arc right!
            (46,  (-0.58, -0.68, -0.42), "smooth"),
            (65,  (-0.84, -0.40, 0.34), "heavy_in"), # Twin scythe wing!
            (74,  (0.76, 0.62, 0.16), "whip"),       # Forms bold crisp X with Right Cleaver!
            (84,  (0.70, 0.52, 0.26), "overshoot"),
            (104, g["l_blade_dir"], "smooth"),
        ],
        "l_blade_palm": [
            (0,   g["l_blade_palm"], "smooth"),
            (21,  (0.15, -0.15, -0.96), "whip"),
            (65,  (0.25, 0.15, -0.95), "smooth"),
            (74,  (0.15, -0.20, -0.96), "whip"),
            (104, g["l_blade_palm"], "smooth"),
        ],
        "l_elbow_pole": [
            (0,   g["l_elbow_pole"], "smooth"),
            (21,  (-0.20, -0.50, -0.84), "whip"),
            (46,  (-0.82, -0.52, -0.24), "smooth"),
            (65,  (-0.65, -0.68, -0.32), "heavy_in"),
            (74,  (-0.20, -0.50, -0.84), "whip"),
            (104, g["l_elbow_pole"], "smooth"),
        ],
    }
    return 104, tracks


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
            (10, (0.06, -0.14, 0.92), "whip"),       # Knocked sharply backward off contact!
            (22, (0.08, -0.24, 0.87), "overshoot"),  # Heavy off-balance catch drop
            (36, (0.06, -0.18, 0.90), "smooth"),
            (54, g["hips_pos"], "smooth"),
        ],
        "hips_rot": [
            (0,  (-10.0, 14.0, 0.0), "smooth"),
            (10, (36.0, -10.0, 10.0), "whip"),       # Hips jar backward-right!
            (24, (42.0, -6.0, 8.0), "overshoot"),
            (38, (32.0, 4.0, 4.0), "smooth"),
            (54, g["hips_rot"], "smooth"),
        ],
        "spine_rot": [
            (0,  (-8.0, 12.0, 0.0), "smooth"),
            (11, (44.0, -20.0, 12.0), "whip"),       # Upper chest blown wide open exposing front!
            (25, (38.0, -12.0, 10.0), "overshoot"),
            (38, (24.0, 2.0, 4.0), "smooth"),
            (54, g["spine_rot"], "smooth"),
        ],

        "rf_pos": [
            (0,  (0.22, -0.10, 0.0), "smooth"),
            (8,  (0.28, -0.26, 0.08), "whip"),       # Rear foot stumbles back to avoid falling!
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

        # Weapon bounces VIOLENTLY upward & wide right out of guard!
        "r_hand_pos": [
            (0,  (0.08, 0.42, 1.06), "smooth"),
            (9,  (0.56, 0.04, 1.54), "whip"),        # Flung high and wide-right off the parry!
            (22, (0.60, -0.06, 1.44), "overshoot"),  # Heavy sword wobble/settle wide open
            (36, (0.48, 0.08, 1.28), "smooth"),
            (54, g["r_hand_pos"], "smooth"),
        ],
        "r_blade_dir": [
            (0,  (-0.15, 0.96, 0.22), "smooth"),
            (9,  (0.76, -0.18, 0.62), "whip"),       # Blade deflected straight up-right!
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

        # Left arm flares outward briefly trying to recover balance!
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

    # Reset all pose bones once so untouched bones (e.g., unused toes) stay identity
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

    # Create a tiny sibling empty so Unity does NOT collapse the single-root 'Armature' node
    # into the filename root (keeping exact 'Armature -> mixamorig:Hips' hierarchy parity with
    # CombatDummy_XBot.fbx so CopyFromOther Avatar retargeting succeeds with 0 Rig Errors!).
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

    # Join weapon meshes if multiple
    bpy.ops.object.select_all(action="DESELECT")
    for o in added:
        o.select_set(True)
    bpy.context.view_layer.objects.active = added[0]
    if len(added) > 1:
        bpy.ops.object.join()
    sw = bpy.context.view_layer.objects.active
    sw.name = name

    # Apply imported FBX Y-up -> Z-up rotation cleanly onto vertices so local +Z is truly along the blade!
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    # Style preview sword cleanly (metallic steel + dark hilt contrast)
    mat = bpy.data.materials.new(name=f"{name}_PreviewMat")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.86, 0.24, 0.16, 1.0) if side == "Right" else (0.16, 0.72, 0.88, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.35
    sw.data.materials.clear()
    sw.data.materials.append(mat)

    # Align weapon (+Z = blade, +Y = palm, -X = edge in Blender!) to exact anatomical hand socket
    # hand_grip_basis columns = (edge, blade, palm). Weapon local +Z = blade, local +Y = palm, local +X = -edge ->
    # Wait: in generate-runed-cleaver-sword.py, blade = +Z, cutting edge = -X, flat face = +/-Y.
    # Match HumanoidWeaponMount.cs: blade -> +Z_w, palm -> +Y_w, edge -> -X_w!
    m_grip = solver.hand_grip_basis[side]  # cols: (edge, blade, palm)
    edge_v = m_grip.col[0]
    blade_v = m_grip.col[1]
    palm_v = m_grip.col[2]
    # Weapon local X = -edge (so -X_w = edge!), local Y = palm, local Z = blade -> check det = (-e x p) . b = +1!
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

    # Parent cleanly to hand bone using Bone parenting
    sw.matrix_world = Matrix.Translation(grip_world) @ rot_w.to_4x4()
    sw.parent = arm
    sw.parent_type = "BONE"
    sw.parent_bone = hand_bone_name
    # Compute exact matrix_parent_inverse for Blender BONE parenting (relative to bone tail!)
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

    # Neutral light studio world
    world = bpy.data.worlds.new("PreviewWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.14, 0.16, 0.21, 1.0)
        bg.inputs["Strength"].default_value = 1.0

    # Ground grid disc at Z = 0.000 so foot plants & height read crisply!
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

    # Key + Rim lights
    bpy.ops.object.light_add(type="SUN", location=(3.0, -4.0, 6.0))
    sun = bpy.context.active_object
    sun.data.energy = 3.2
    sun.rotation_euler = Euler((math.radians(48.0), math.radians(15.0), math.radians(32.0)), "XYZ")

    bpy.ops.object.light_add(type="AREA", location=(-3.5, 3.0, 3.5))
    rim = bpy.context.active_object
    rim.data.energy = 120.0
    rim.data.size = 3.0

    # Cameras: Gameplay 45.71 deg ORTHO (Front-Right 45) + Level Side
    cams = {}
    anchor = Vector((0.0, -0.15, 0.95))
    cam_specs = [
        ("game45", anchor + Vector((-7.90, -7.90, 11.45)), 3.25),
        ("side",   anchor + Vector((-8.00,  0.00,  0.05)), 2.90),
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
    """Renders 2 rows (Row 0: Gameplay 45.71 deg ORTHO, Row 1: Level Side) x N keyframes into one crisp PNG."""
    scene = bpy.context.scene
    w, h = scene.render.resolution_x, scene.render.resolution_y
    n = len(sample_frames)
    sheet_w = w * n
    sheet_h = h * 2

    sheet = bpy.data.images.new(f"Sheet_{clip_name}", width=sheet_w, height=sheet_h, alpha=False)
    buf = [0.0] * (sheet_w * sheet_h * 4)
    tmp_path = os.path.join(os.path.dirname(out_png), f"_tmp_{clip_name}.png")

    for row_idx, cam_key in enumerate(("side", "game45")):  # bottom row = side, top row = game45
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
    print(f"  Rendered contact sheet: {out_png}")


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

    # Style X Bot meshes cleanly for inspection renders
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

    # Mount preview swords only if rendering inspection sheets (never exported into animation-only FBXs!)
    r_sword = None
    l_sword = None
    cams = None
    if render_dir:
        r_sword = mount_preview_sword(arm, solver, CLEAVER_FBX, "Right", "Preview_RightCleaver")
        l_sword = mount_preview_sword(arm, solver, XIPHOS_FBX, "Left", "Preview_LeftXiphos")
        cams = setup_preview_studio()

    specs = [
        ("Npc_Stance_1H_Guard",      *build_breathing_stance(guard_1h()), False, [0, 30]),
        ("Npc_Stance_2H_Guard",      *build_breathing_stance(guard_2h()), False, [0, 30]),
        ("Npc_Stance_DW_Guard",      *build_breathing_stance(guard_dw()), True,  [0, 30]),
        ("Npc_1H_HeavyWideSlash",    *build_1h_heavy_wide_slash(),        False, [0, 26, 33, 38, 46, 66]),
        ("Npc_1H_ChainedCrossCombo", *build_1h_chained_cross_combo(),     False, [0, 16, 23, 39, 50, 62]),
        ("Npc_1H_LungingPiercer",    *build_1h_lunging_piercer(),         False, [0, 26, 34, 40, 52, 68]),
        ("Npc_2H_OverheadBreaker",   *build_2h_overhead_breaker(),        False, [0, 34, 42, 48, 56, 80]),
        ("Npc_2H_WhirlwindCleave",   *build_2h_whirlwind_cleave(),        False, [0, 38, 47, 56, 65, 74]),
        ("Npc_DW_TwinCrossFlurry",   *build_dw_twin_cross_flurry(),       True,  [0, 21, 42, 65, 74, 86]),
        ("Npc_DeflectedRecoil",      *build_deflected_recoil(),           False, [0, 9, 18, 28, 40, 54]),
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

    print("=== ALL 9 FULL-BODY NPC COMBAT ANIMATIONS GENERATED SUCCESSFULLY ===")


if __name__ == "__main__":
    main()
