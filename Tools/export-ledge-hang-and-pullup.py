"""
Generates refined derivative ledge-hanging and pull-up animation JSONs for Pixel_Pass
without modifying any original RigelFrix assets:
  - Assets/Characters/Niko/Data/climb-hang-refined.json
  - Assets/Characters/Niko/Data/climb-up-refined.json

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-ledge-hang-and-pullup.py -- --preview <out_dir>
"""
import json
import math
import os
import sys
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
RF_DIR = os.path.normpath(os.path.join(REPO, "..", "RigelFrix.github.io", "assets", "niko"))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")

REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
SRC_HANG_JSON = os.path.join(RF_DIR, "climb-hang.json")
SRC_IDLE_JSON = os.path.join(RF_DIR, "idle.json")
SRC_CLIMBUP_FBX = os.path.join(RF_DIR, "climb-up-to-settle.fbx")

OUT_HANG_JSON = os.path.join(LOCAL_DATA, "climb-hang-refined.json")
OUT_HANG_ONEHAND_L_JSON = os.path.join(LOCAL_DATA, "climb-hang-onehand-left.json")
OUT_CLIMBUP_JSON = os.path.join(LOCAL_DATA, "climb-up-refined.json")

# Verified ledge geometry constants matching climb-grab / climb-shimmy / LedgeHangController
LIP_OUT = 0.3644
LIP_Y = 1.7335
TOP_INSET = 0.4527
TOTAL_FWD = LIP_OUT + TOP_INSET  # 0.8171m

# glTF right-handed axes (+X forward into wall, +Y up, +Z right):
#   +angle about +Z swings +X -> +Y (head tilts UP, downward leg swings FORWARD into wall)
#   -angle about +Z swings +Y -> +X (torso pitches FORWARD, downward leg swings BACKWARD away from wall)
AX_PITCH = Vector((0.0, 0.0, 1.0))
AX_YAW = Vector((0.0, 1.0, 0.0))
AX_ROLL = Vector((1.0, 0.0, 0.0))


def clamp(v, lo, hi):
    return max(lo, min(hi, v))


def smoothstep(e0, e1, x):
    if abs(e1 - e0) < 1e-6:
        return 1.0 if x >= e1 else 0.0
    t = clamp((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def gltf_arr_to_q(arr):
    return Quaternion((arr[3], arr[0], arr[1], arr[2])).normalized()


def q_to_gltf_arr(q):
    qn = q.normalized()
    return [round(qn.x, 5), round(qn.y, 5), round(qn.z, 5), round(qn.w, 5)]


def bl_quat_to_gltf(bq):
    # Blender (-Y fwd, +Z up, -X right) -> glTF (+X fwd, +Y up, +Z right)
    q = bq.normalized()
    return Quaternion((q.w, -q.y, q.z, -q.x)).normalized()


def gltf_q_to_bl(gq):
    q = gq.normalized()
    return Quaternion((q.w, -q.z, -q.x, q.y)).normalized()


def gltf_vec_to_bl(v):
    return Vector((-v[2], -v[0], v[1]))


def bl_vec_to_gltf(v):
    return Vector((-v.y, v.z, -v.x))


def slerp_shortest(qa, qb, t):
    q1 = qa.normalized()
    q2 = qb.normalized()
    if q1.dot(q2) < 0.0:
        q2 = -q2
    return q1.slerp(q2, clamp(t, 0.0, 1.0)).normalized()


def load_rest_pose():
    rest_data = json.load(open(REST_JSON, "r", encoding="utf-8"))
    order = []
    parents = {}
    rest_local = {}
    rest_pos = {}
    for b in rest_data["bones"]:
        name = b["name"]
        order.append(name)
        parents[name] = b["parent"] or ""
        rest_local[name] = gltf_arr_to_q(b["q"])
        rest_pos[name] = Vector((b["pos"][0], b["pos"][1], b["pos"][2]))

    rest_world = {}
    for name in order:
        p = parents[name]
        if p and p in rest_world:
            rest_world[name] = (rest_world[p] @ rest_local[name]).normalized()
        else:
            rest_world[name] = rest_local[name].copy()
    scale_factor = float(rest_data.get("scaleFactor", 2.15501))
    return order, parents, rest_local, rest_world, rest_pos, scale_factor


def load_clip_pose(path, frame_idx=0):
    d = json.load(open(path, "r", encoding="utf-8"))
    quats = {}
    hips_pos = None
    for b in d["bones"]:
        name = b["name"]
        n = len(b["q"]) // 4
        fi = min(frame_idx, n - 1)
        quats[name] = gltf_arr_to_q(b["q"][fi * 4 : fi * 4 + 4])
        if name == "Hips" and b.get("pos"):
            np = len(b["pos"]) // 3
            pi = min(frame_idx, np - 1)
            hips_pos = Vector((b["pos"][pi * 3], b["pos"][pi * 3 + 1], b["pos"][pi * 3 + 2]))
    return quats, hips_pos


def local_to_world_gltf(local_q, order, parents):
    w = {}
    for name in order:
        p = parents[name]
        q = local_q[name]
        w[name] = (w[p] @ q).normalized() if (p and p in w) else q.copy()
    return w


def world_to_local_gltf(world_q, order, parents):
    loc = {}
    for name in order:
        p = parents[name]
        if p and p in world_q:
            loc[name] = (world_q[p].inverted() @ world_q[name]).normalized()
        else:
            loc[name] = world_q[name].copy()
    return loc


def rotate_bone_world_gltf(local_q, bone_name, axis_gltf, angle_rad, order, parents):
    if abs(angle_rad) < 1e-6:
        return local_q
    wq = local_to_world_gltf(local_q, order, parents)
    dq = Quaternion(axis_gltf.normalized(), angle_rad).normalized()
    p = parents[bone_name]
    pw = wq[p] if (p and p in wq) else Quaternion((1, 0, 0, 0))
    new_world = (dq @ wq[bone_name]).normalized()
    out = dict(local_q)
    out[bone_name] = (pw.inverted() @ new_world).normalized()
    return out


def setup_niko_armature():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=NIKO_FBX)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    arm.data.pose_position = "POSE"
    arm_rot_w = arm.matrix_world.to_quaternion().normalized()
    deform_map = {pb.name.replace("mixamorig:", ""): pb.name for pb in arm.pose.bones}
    arm_rest_world_bl = {}
    for name, bname in deform_map.items():
        arm_rest_world_bl[name] = (arm_rot_w @ arm.data.bones[bname].matrix_local.to_quaternion()).normalized()
    return arm, deform_map, arm_rest_world_bl


def apply_pose_to_niko(arm, local_q, hips_pos_gltf, root_loc_bl, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl):
    world_gltf = local_to_world_gltf(local_q, order, parents)
    for name in order:
        if name not in deform_map:
            continue
        bname = deform_map[name]
        pb = arm.pose.bones[bname]
        pb.rotation_mode = "QUATERNION"
        delta_gltf = (world_gltf[name] @ rest_world[name].inverted()).normalized()
        delta_bl = gltf_q_to_bl(delta_gltf)
        target_world_bl = (delta_bl @ arm_rest_world_bl[name]).normalized()
        p = parents[name]
        if p and p in deform_map:
            p_delta_gltf = (world_gltf[p] @ rest_world[p].inverted()).normalized()
            p_world_bl = (gltf_q_to_bl(p_delta_gltf) @ arm_rest_world_bl[p]).normalized()
            rest_rel = arm_rest_world_bl[p].inverted() @ arm_rest_world_bl[name]
            anim_rel = p_world_bl.inverted() @ target_world_bl
            pb.rotation_quaternion = (rest_rel.inverted() @ anim_rel).normalized()
        else:
            pb.rotation_quaternion = (arm_rest_world_bl[name].inverted() @ target_world_bl).normalized()

    hips_pb = arm.pose.bones[deform_map["Hips"]]
    if hips_pos_gltf is not None:
        d_gltf = hips_pos_gltf - rest_pos["Hips"]
        d_bl_world = gltf_vec_to_bl(d_gltf) * scale_factor
        bone_rest_world_mat = arm.matrix_world @ arm.data.bones[deform_map["Hips"]].matrix_local
        hips_pb.location = bone_rest_world_mat.to_3x3().inverted() @ d_bl_world
    else:
        hips_pb.location = Vector((0, 0, 0))
    arm.location = root_loc_bl


def read_niko_local_q_as_gltf(arm, order, parents, rest_world, deform_map, arm_rest_world_bl):
    arm_rot_w = arm.matrix_world.to_quaternion().normalized()
    world_gltf = {}
    for name in order:
        if name in deform_map:
            pb = arm.pose.bones[deform_map[name]]
            cur_bl_w = (arm_rot_w @ pb.matrix.to_quaternion()).normalized()
            delta_bl = (cur_bl_w @ arm_rest_world_bl[name].inverted()).normalized()
            delta_gltf = bl_quat_to_gltf(delta_bl)
            world_gltf[name] = (delta_gltf @ rest_world[name]).normalized()
        else:
            p = parents[name]
            world_gltf[name] = world_gltf[p] if (p and p in world_gltf) else rest_world[name]
    return world_to_local_gltf(world_gltf, order, parents)


def rotate_pose_bone_world_bl(arm, deform_map, bone_name, axis_bl, angle_rad):
    """Applies a world-space incremental rotation directly to a Blender pose bone."""
    if abs(angle_rad) < 1e-6 or bone_name not in deform_map:
        return
    M = arm.matrix_world
    M_q = M.to_quaternion().normalized()
    pb = arm.pose.bones[deform_map[bone_name]]
    cur_w = (M_q @ pb.matrix.to_quaternion()).normalized()
    dq = Quaternion(axis_bl.normalized(), angle_rad).normalized()
    new_w = (dq @ cur_w).normalized()
    parent_w = (M_q @ pb.parent.matrix.to_quaternion()).normalized() if pb.parent else M_q
    rest_rel = (pb.parent.bone.matrix_local.to_quaternion().inverted() @ pb.bone.matrix_local.to_quaternion()) if pb.parent else pb.bone.matrix_local.to_quaternion()
    anim_rel = parent_w.inverted() @ new_w
    pb.rotation_quaternion = (rest_rel.inverted() @ anim_rel).normalized()


def solve_two_bone_arm_ik_bl(arm, deform_map, side_prefix, target_world_bl, pole_world_bl, blend=1.0):
    if blend <= 1e-4:
        return
    u_name = deform_map[side_prefix + "Arm"]
    f_name = deform_map[side_prefix + "ForeArm"]
    h_name = deform_map[side_prefix + "Hand"]
    deps = bpy.context.evaluated_depsgraph_get()
    deps.update()

    M = arm.matrix_world
    M_q = M.to_quaternion().normalized()
    pb_u = arm.pose.bones[u_name]
    pb_f = arm.pose.bones[f_name]
    pb_h = arm.pose.bones[h_name]

    p_sh = M @ pb_u.head
    p_el = M @ pb_f.head
    p_ha = M @ pb_h.head

    L1 = (p_el - p_sh).length
    L2 = (p_ha - p_el).length
    if L1 < 1e-4 or L2 < 1e-4:
        return

    goal = p_ha.lerp(target_world_bl, clamp(blend, 0.0, 1.0))
    to_goal = goal - p_sh
    dist = clamp(to_goal.length, abs(L1 - L2) + 0.015, (L1 + L2) - 0.008)
    dir_g = to_goal.normalized()

    pole_vec = pole_world_bl - p_sh
    pole_perp = pole_vec - dir_g * pole_vec.dot(dir_g)
    if pole_perp.length < 1e-4:
        pole_perp = (p_el - p_sh) - dir_g * (p_el - p_sh).dot(dir_g)
    if pole_perp.length < 1e-4:
        return
    pole_dir = pole_perp.normalized()

    cos_a = clamp((L1 * L1 + dist * dist - L2 * L2) / (2.0 * L1 * dist), -1.0, 1.0)
    sin_a = math.sqrt(max(0.0, 1.0 - cos_a * cos_a))
    des_el = p_sh + dir_g * (L1 * cos_a) + pole_dir * (L1 * sin_a)
    des_ha = p_sh + dir_g * dist

    # Upper arm swing
    q_swing_u = (p_el - p_sh).normalized().rotation_difference((des_el - p_sh).normalized())
    if q_swing_u.angle > 1e-5:
        cur_u_world = (M_q @ pb_u.matrix.to_quaternion()).normalized()
        new_u_world = (q_swing_u @ cur_u_world).normalized()
        parent_u_world = (M_q @ pb_u.parent.matrix.to_quaternion()).normalized() if pb_u.parent else M_q
        rest_rel_u = (pb_u.parent.bone.matrix_local.to_quaternion().inverted() @ pb_u.bone.matrix_local.to_quaternion()) if pb_u.parent else pb_u.bone.matrix_local.to_quaternion()
        pb_u.rotation_quaternion = (rest_rel_u.inverted() @ (parent_u_world.inverted() @ new_u_world)).normalized()
        deps.update()

    # Forearm swing
    p_el2 = M @ pb_f.head
    p_ha2 = M @ pb_h.head
    q_swing_f = (p_ha2 - p_el2).normalized().rotation_difference((des_ha - p_el2).normalized())
    if q_swing_f.angle > 1e-5:
        cur_f_world = (M_q @ pb_f.matrix.to_quaternion()).normalized()
        new_f_world = (q_swing_f @ cur_f_world).normalized()
        parent_f_world = (M_q @ pb_f.parent.matrix.to_quaternion()).normalized()
        rest_rel_f = pb_f.parent.bone.matrix_local.to_quaternion().inverted() @ pb_f.bone.matrix_local.to_quaternion()
        pb_f.rotation_quaternion = (rest_rel_f.inverted() @ (parent_f_world.inverted() @ new_f_world)).normalized()
        deps.update()


def enforce_leg_wall_clearance_bl(arm, deform_map, wall_y=-LIP_OUT, wall_top_z=LIP_Y, margin=0.055):
    """
    Ensures knees, ankles, and toes below the ledge lip NEVER clip through the vertical wall face
    (Blender y < wall_y + margin while z < wall_top_z - 0.04).
    Rotates UpLeg/Leg cleanly outward (+X axis in Blender swings -Z toward +Y = away from wall!).
    """
    deps = bpy.context.evaluated_depsgraph_get()
    M = arm.matrix_world
    # In Blender (-Y forward into wall, +Z up, -X right):
    # Rotating by -angle about +X swings -Z (downward leg) -> +Y (away from wall)!
    # Check: Rx(theta) * (0, 0, -1) = (0, sin(theta), -cos(theta)). So +theta about +X swings -Z toward +Y!
    axis_out_bl = Vector((1.0, 0.0, 0.0))

    for side in ("Left", "Right"):
        for _ in range(12):
            deps.update()
            knee = M @ arm.pose.bones[deform_map[side + "Leg"]].head
            foot = M @ arm.pose.bones[deform_map[side + "Foot"]].head
            toe = M @ arm.pose.bones[deform_map[side + "ToeBase"]].head
            toe_end = M @ arm.pose.bones[deform_map[side + "ToeBase"]].tail

            # Check deepest wall penetration below ledge lip
            pen = 0.0
            knee_pen = 0.0
            for pt, is_knee in ((knee, True), (foot, False), (toe, False), (toe_end, False)):
                if pt.z < wall_top_z - 0.03:
                    p = (wall_y + margin) - pt.y
                    if p > pen:
                        pen = p
                    if is_knee and p > knee_pen:
                        knee_pen = p
            if pen <= 0.004:
                break
            # If knee itself penetrates, swing thigh outward; if only shin/foot/toe penetrates, swing thigh + shin outward
            thigh_step = clamp(pen * 1.4, 0.03, 0.14) if knee_pen > 0.004 else clamp(pen * 0.9, 0.02, 0.10)
            shin_step = clamp(pen * 1.1, 0.02, 0.12)
            rotate_pose_bone_world_bl(arm, deform_map, side + "UpLeg", axis_out_bl, +thigh_step)
            if knee_pen <= 0.004:
                rotate_pose_bone_world_bl(arm, deform_map, side + "Leg", axis_out_bl, +shin_step)
    deps.update()


def generate_refined_hang(order, parents, rest_world, rest_pos, scale_factor):
    """
    Authors a natural, living 2.40s seamless hanging idle loop:
    - Hands firmly hooked ON TOP of the ledge lip (z ~ 1.735, y ~ -0.37) via 2-bone arm IK.
    - Both knees, feet, and toes stay 100% clear of the vertical wall face (zero wall clipping!).
    - Natural athletic staggered leg hang, shoulder load, subtle ribcage breath, head glance,
      and overlapping leg counterbalance sway.
    """
    base_q, base_hips = load_clip_pose(SRC_HANG_JSON, 0)
    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()

    fps = 30.0
    last_frame = 72
    num_samples = last_frame + 1
    duration = last_frame / fps  # 2.40s

    # Static posture refinement (correct glTF RH pitch signs: -pitch swings downward leg BACKWARD away from wall!)
    base_clean = dict(base_q)
    # Relax right leg slightly away from wall so toes hang naturally with gravity without wall clipping
    base_clean = rotate_bone_world_gltf(base_clean, "RightUpLeg", AX_PITCH, math.radians(-10.0), order, parents)
    base_clean = rotate_bone_world_gltf(base_clean, "RightLeg", AX_PITCH, math.radians(-12.0), order, parents)
    base_clean = rotate_bone_world_gltf(base_clean, "RightFoot", AX_PITCH, math.radians(-38.0), order, parents)
    # Left leg hangs slightly lower and more relaxed (natural asymmetrical hang silhouette)
    base_clean = rotate_bone_world_gltf(base_clean, "LeftUpLeg", AX_PITCH, math.radians(-8.0), order, parents)
    base_clean = rotate_bone_world_gltf(base_clean, "LeftLeg", AX_PITCH, math.radians(-8.0), order, parents)
    base_clean = rotate_bone_world_gltf(base_clean, "LeftFoot", AX_PITCH, math.radians(-18.0), order, parents)
    # Subtle natural torso settle & slight upward head gaze toward the top edge
    base_clean = rotate_bone_world_gltf(base_clean, "Spine1", AX_PITCH, math.radians(-2.5), order, parents)
    base_clean = rotate_bone_world_gltf(base_clean, "Head", AX_PITCH, math.radians(6.0), order, parents)

    # Hand lip anchors in Blender world space (ledge lip is at y = -LIP_OUT = -0.3644, z = LIP_Y = 1.7335)
    lh_target = Vector((+0.232, -LIP_OUT - 0.008, LIP_Y + 0.006))
    rh_target = Vector((-0.232, -LIP_OUT - 0.008, LIP_Y + 0.006))
    l_pole = Vector((+0.42, 0.30, 1.25))
    r_pole = Vector((-0.42, 0.30, 1.25))

    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []

    for i in range(num_samples):
        u = i / float(last_frame)
        ang = 2.0 * math.pi * u  # Exact periodic cycle [0..2pi]

        breath = math.sin(ang)
        breath_lag = math.sin(ang - 0.65)
        sway = math.sin(ang + 0.35) * 0.55 + math.sin(2.0 * ang) * 0.20

        q = dict(base_clean)

        # Readable breathing expansion, weight shift & shoulder load
        q = rotate_bone_world_gltf(q, "Hips", AX_ROLL, math.radians(2.2 * sway), order, parents)
        q = rotate_bone_world_gltf(q, "Hips", AX_PITCH, math.radians(1.8 * breath), order, parents)
        q = rotate_bone_world_gltf(q, "Spine", AX_PITCH, math.radians(-2.2 * breath), order, parents)
        q = rotate_bone_world_gltf(q, "Spine1", AX_PITCH, math.radians(-2.6 * breath), order, parents)
        q = rotate_bone_world_gltf(q, "Spine2", AX_ROLL, math.radians(-1.8 * sway), order, parents)

        q = rotate_bone_world_gltf(q, "LeftShoulder", AX_ROLL, math.radians(2.5 * breath + 1.5 * sway), order, parents)
        q = rotate_bone_world_gltf(q, "RightShoulder", AX_ROLL, math.radians(-2.5 * breath + 1.5 * sway), order, parents)

        # Subtle living head glance / breath peering over ledge
        q = rotate_bone_world_gltf(q, "Neck", AX_PITCH, math.radians(2.5 * breath_lag), order, parents)
        q = rotate_bone_world_gltf(q, "Head", AX_YAW, math.radians(5.0 * math.sin(ang)), order, parents)
        q = rotate_bone_world_gltf(q, "Head", AX_PITCH, math.radians(2.2 * breath_lag), order, parents)

        # Overlapping hanging leg counterbalance & gentle knee/ankle pendulum
        q = rotate_bone_world_gltf(q, "LeftUpLeg", AX_PITCH, math.radians(3.8 * breath_lag), order, parents)
        q = rotate_bone_world_gltf(q, "LeftUpLeg", AX_ROLL, math.radians(2.0 * sway), order, parents)
        q = rotate_bone_world_gltf(q, "LeftLeg", AX_PITCH, math.radians(-4.5 * math.sin(ang - 1.1)), order, parents)
        q = rotate_bone_world_gltf(q, "LeftFoot", AX_PITCH, math.radians(3.5 * math.sin(ang - 1.4)), order, parents)

        q = rotate_bone_world_gltf(q, "RightUpLeg", AX_PITCH, math.radians(-2.8 * breath_lag), order, parents)
        q = rotate_bone_world_gltf(q, "RightUpLeg", AX_ROLL, math.radians(1.6 * sway), order, parents)
        q = rotate_bone_world_gltf(q, "RightLeg", AX_PITCH, math.radians(3.2 * math.sin(ang - 1.0)), order, parents)
        q = rotate_bone_world_gltf(q, "RightFoot", AX_PITCH, math.radians(-2.5 * math.sin(ang - 1.3)), order, parents)

        # Calm vertical hanging breath (+/- 2.2cm) & slight lateral weight shift (+/- 1.3cm)
        hp = Vector((
            base_hips.x - 0.0040 * breath,
            base_hips.y - 0.0100 * breath,
            base_hips.z + 0.0060 * sway,
        ))

        apply_pose_to_niko(arm, q, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()

        # Guarantee zero leg/foot clipping into vertical wall face
        enforce_leg_wall_clearance_bl(arm, deform_map, wall_y=-LIP_OUT, wall_top_z=LIP_Y, margin=0.055)

        # Pin BOTH hands cleanly onto the ledge lip while body hangs & breathes beneath
        solve_two_bone_arm_ik_bl(arm, deform_map, "Left", lh_target, l_pole, blend=1.0)
        solve_two_bone_arm_ik_bl(arm, deform_map, "Right", rh_target, r_pole, blend=1.0)

        # Gently pitch wrists downward so palms hook cleanly over the lip corner
        rotate_pose_bone_world_bl(arm, deform_map, "LeftHand", Vector((1.0, 0.0, 0.0)), math.radians(+22.0))
        rotate_pose_bone_world_bl(arm, deform_map, "RightHand", Vector((1.0, 0.0, 0.0)), math.radians(+22.0))
        deps.update()

        solved_q = read_niko_local_q_as_gltf(arm, order, parents, rest_world, deform_map, arm_rest_world_bl)
        for name in order:
            if "Hand" in name and name not in ("LeftHand", "RightHand"):
                solved_q[name] = base_q[name]

        for name in order:
            qn = solved_q[name]
            if bone_tracks_q[name] and bone_tracks_q[name][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[name].append(qn)
        hips_pos_track.append(hp)

    # Exact seamless loop closure f[last] == f[0]
    for name in order:
        q0 = bone_tracks_q[name][0]
        q_prev = bone_tracks_q[name][-2]
        bone_tracks_q[name][-1] = -q0 if q_prev.dot(q0) < 0.0 else q0.copy()
    hips_pos_track[-1] = hips_pos_track[0].copy()

    times = [round(i / fps, 5) for i in range(num_samples)]
    bones_out = []
    for name in order:
        q_flat = []
        for q in bone_tracks_q[name]:
            q_flat.extend(q_to_gltf_arr(q))
        entry = {"name": name, "times": times, "q": q_flat}
        if name == "Hips":
            pos_flat = []
            for p in hips_pos_track:
                pos_flat.extend([round(p.x, 5), round(p.y, 5), round(p.z, 5)])
            entry["posTimes"] = times
            entry["pos"] = pos_flat
        bones_out.append(entry)

    clip = {
        "name": "climbHang",
        "duration": round(duration, 4),
        "inplace": True,
        "fps": fps,
        "lastFrame": last_frame,
        "lipOffsetOut": LIP_OUT,
        "lipOffsetY": LIP_Y,
        "times": times,
        "bones": bones_out,
    }

    with open(OUT_HANG_JSON, "w", encoding="utf-8") as f:
        json.dump(clip, f, separators=(",", ":"))
    print(f"EXPORTED {OUT_HANG_JSON} ({os.path.getsize(OUT_HANG_JSON)} bytes, dur={duration:.2f}s, frames={num_samples})")
    return clip


def generate_onehand_hang_left(hang_clip, order, parents, rest_world, rest_pos, scale_factor):
    """
    Authors a natural, phase-locked 2.40s one-handed edge hang clip (Left hand gripping the ledge,
    Right hand released because the ledge ends on Niko's right).
    NikoJsonClipImporter mirrors this clip sagittally to produce ClimbHangOneHandR (Right gripping,
    Left released) and hemisphere-matches both to ClimbHang for seamless single-clock blending.
    """
    idle_q0, _ = load_clip_pose(SRC_IDLE_JSON, 0)
    hang_bones = {b["name"]: b for b in hang_clip["bones"]}
    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()

    fps = 30.0
    last_frame = 72
    num_samples = last_frame + 1
    duration = last_frame / fps  # Exact 2.40s phase match with climb-hang-refined!

    # Gripping Left hand stays firmly anchored on the ledge lip (matching climb-hang-refined)
    lh_target = Vector((+0.218, -LIP_OUT - 0.008, LIP_Y + 0.006))
    l_pole = Vector((+0.40, 0.28, 1.32))

    # Right arm bones initialized from idle.json relaxed natural arm pose (never yanked from overhead!)
    right_arm_bones = {
        name for name in order
        if name.startswith("RightArm") or name.startswith("RightForeArm") or name.startswith("RightHand")
    }

    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []

    for i in range(num_samples):
        u = i / float(last_frame)
        ang = 2.0 * math.pi * u
        breath = math.sin(ang)
        breath_lag = math.sin(ang - 0.65)
        sway = math.sin(ang + 0.30) * 0.55 + math.sin(2.0 * ang) * 0.18

        # Start from the matching frame of climb-hang-refined so breathing/legs stay phase-locked
        q = {bn: gltf_arr_to_q(hang_bones[bn]["q"][i * 4 : i * 4 + 4]) for bn in order}
        hp_arr = hang_bones["Hips"]["pos"]
        base_hp = Vector((hp_arr[i * 3], hp_arr[i * 3 + 1], hp_arr[i * 3 + 2]))

        # Weight transfer under single-arm Left grip:
        # In glTF RH (+X fwd, +Y up, +Z right):
        #   -roll about +X leans +Y toward +Z (Right); +roll about +X leans +Y toward -Z (Left)!
        #   -yaw about +Y rotates +X toward +Z (turns chest/head slightly open toward released Right side)!
        q = rotate_bone_world_gltf(q, "Hips", AX_ROLL, math.radians(-3.5 + 1.4 * sway), order, parents)
        q = rotate_bone_world_gltf(q, "Hips", AX_YAW, math.radians(-6.5 + 1.5 * breath), order, parents)
        q = rotate_bone_world_gltf(q, "Spine", AX_ROLL, math.radians(3.0), order, parents)
        q = rotate_bone_world_gltf(q, "Spine1", AX_ROLL, math.radians(3.5 + 0.8 * breath), order, parents)
        q = rotate_bone_world_gltf(q, "Spine1", AX_YAW, math.radians(-5.0), order, parents)
        q = rotate_bone_world_gltf(q, "Spine2", AX_ROLL, math.radians(2.5), order, parents)
        q = rotate_bone_world_gltf(q, "Spine2", AX_YAW, math.radians(-4.0), order, parents)

        # Left shoulder loads under full weight; Right shoulder relaxes naturally downward under gravity
        q = rotate_bone_world_gltf(q, "LeftShoulder", AX_ROLL, math.radians(5.5 + 1.5 * breath), order, parents)
        q = rotate_bone_world_gltf(q, "RightShoulder", AX_ROLL, math.radians(10.0 - 1.5 * breath), order, parents)

        # Head counter-rotates subtly to keep eyes looking cleanly toward the ledge / direction of hang
        q = rotate_bone_world_gltf(q, "Neck", AX_YAW, math.radians(5.0), order, parents)
        q = rotate_bone_world_gltf(q, "Head", AX_YAW, math.radians(7.0 + 3.0 * math.sin(ang)), order, parents)
        q = rotate_bone_world_gltf(q, "Head", AX_ROLL, math.radians(-4.0), order, parents)

        # Replace right arm with relaxed idle arm pose + natural hanging counterbalance poise
        for rn in right_arm_bones:
            if rn in idle_q0:
                q[rn] = idle_q0[rn].copy()

        # Shape released right arm: athletic outward counterbalance abduction (-roll swings -Y -> +Z right!)
        # with relaxed elbow bend and subtle breathing follow-through clear of torso/hip
        q = rotate_bone_world_gltf(q, "RightArm", AX_ROLL, math.radians(-38.0 - 3.2 * breath_lag), order, parents)
        q = rotate_bone_world_gltf(q, "RightArm", AX_PITCH, math.radians(-12.0 - 2.0 * sway), order, parents)
        q = rotate_bone_world_gltf(q, "RightForeArm", AX_PITCH, math.radians(+34.0 + 4.0 * breath_lag), order, parents)
        q = rotate_bone_world_gltf(q, "RightForeArm", AX_ROLL, math.radians(-12.0), order, parents)
        q = rotate_bone_world_gltf(q, "RightHand", AX_PITCH, math.radians(-12.0 - 2.5 * breath_lag), order, parents)

        # Hips settle ~2.5cm lower and ~3.5cm toward gripping Left side (-Z in glTF) under single-arm gravity
        hp = Vector((
            base_hp.x - 0.005,
            base_hp.y - 0.012,
            base_hp.z - 0.016,
        ))

        apply_pose_to_niko(arm, q, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()

        enforce_leg_wall_clearance_bl(arm, deform_map, wall_y=-LIP_OUT, wall_top_z=LIP_Y, margin=0.055)

        # Pin ONLY the gripping Left hand onto the ledge lip; Right arm stays 100% authored & relaxed!
        solve_two_bone_arm_ik_bl(arm, deform_map, "Left", lh_target, l_pole, blend=1.0)
        rotate_pose_bone_world_bl(arm, deform_map, "LeftHand", Vector((1.0, 0.0, 0.0)), math.radians(+22.0))
        deps.update()

        solved_q = read_niko_local_q_as_gltf(arm, order, parents, rest_world, deform_map, arm_rest_world_bl)
        # Keep clean gripping fingers on LeftHand and clean relaxed idle fingers on RightHand
        for name in order:
            if name.startswith("LeftHand") and name != "LeftHand":
                solved_q[name] = gltf_arr_to_q(hang_bones[name]["q"][:4])
            elif name.startswith("RightHand") and name != "RightHand" and name in idle_q0:
                solved_q[name] = idle_q0[name]

        for name in order:
            qn = solved_q[name]
            if bone_tracks_q[name] and bone_tracks_q[name][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[name].append(qn)
        hips_pos_track.append(hp)

    # Exact seamless loop closure f[last] == f[0]
    for name in order:
        q0 = bone_tracks_q[name][0]
        q_prev = bone_tracks_q[name][-2]
        bone_tracks_q[name][-1] = -q0 if q_prev.dot(q0) < 0.0 else q0.copy()
    hips_pos_track[-1] = hips_pos_track[0].copy()

    times = [round(i / fps, 5) for i in range(num_samples)]
    bones_out = []
    for name in order:
        q_flat = []
        for q in bone_tracks_q[name]:
            q_flat.extend(q_to_gltf_arr(q))
        entry = {"name": name, "times": times, "q": q_flat}
        if name == "Hips":
            pos_flat = []
            for p in hips_pos_track:
                pos_flat.extend([round(p.x, 5), round(p.y, 5), round(p.z, 5)])
            entry["posTimes"] = times
            entry["pos"] = pos_flat
        bones_out.append(entry)

    clip = {
        "name": "climbHangOneHandL",
        "duration": round(duration, 4),
        "inplace": True,
        "fps": fps,
        "lastFrame": last_frame,
        "lipOffsetOut": LIP_OUT,
        "lipOffsetY": LIP_Y,
        "times": times,
        "bones": bones_out,
    }

    with open(OUT_HANG_ONEHAND_L_JSON, "w", encoding="utf-8") as f:
        json.dump(clip, f, separators=(",", ":"))
    print(f"EXPORTED {OUT_HANG_ONEHAND_L_JSON} ({os.path.getsize(OUT_HANG_ONEHAND_L_JSON)} bytes, dur={duration:.2f}s, frames={num_samples})")
    return clip


def generate_refined_pullup(hang_clip, order, parents, rest_world, rest_pos, scale_factor):
    """
    Authors a physically grounded, athletic pull-up from climb-up-to-settle.fbx:
    - Starts seamlessly from climb-hang-refined f0 (zero entry pop!).
    - Smooth monotonic upCurve [0..1] and fwdCurve [0..1] (NEVER negative!).
    - Hands stay firmly planted on the ledge lip during pull-up & mantle press (2-bone arm IK).
    - Explicit geometric wall-clearance + top-deck foot-grounding pass so knees/feet NEVER
      clip through the vertical wall face OR sink below the top deck!
    - Finishes cleanly in upright balanced standing (idle.json f0) ready for idle or Jog handoff.
    """
    hang_q0 = {b["name"]: gltf_arr_to_q(b["q"][:4]) for b in hang_clip["bones"]}
    hang_hips0 = Vector(next(b["pos"][:3] for b in hang_clip["bones"] if b["name"] == "Hips"))
    idle_q0, idle_hips0 = load_clip_pose(SRC_IDLE_JSON, 0)

    # 1. Sample raw Mixamo climb-up-to-settle.fbx
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=SRC_CLIMBUP_FBX)
    src_arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    deps = bpy.context.evaluated_depsgraph_get()
    src_map = {b.name.replace("mixamorig:", ""): b.name for b in src_arm.pose.bones}
    src_rot_w = src_arm.matrix_world.to_quaternion().normalized()
    src_M = src_arm.matrix_world

    src_rest_world_gltf = {}
    for clean, bname in src_map.items():
        r_bl = (src_rot_w @ src_arm.data.bones[bname].matrix_local.to_quaternion()).normalized()
        src_rest_world_gltf[clean] = bl_quat_to_gltf(r_bl)

    bpy.context.scene.frame_set(1)
    deps.update()
    mix_hips_f1 = src_M @ src_arm.pose.bones[src_map["Hips"]].head
    mix_lh_f1 = src_M @ src_arm.pose.bones[src_map["LeftHand"]].head
    mix_rh_f1 = src_M @ src_arm.pose.bones[src_map["RightHand"]].head
    mix_hang_drop = 0.5 * (mix_lh_f1.z + mix_rh_f1.z) - mix_hips_f1.z
    niko_hang_drop = LIP_Y - (hang_hips0.y * scale_factor)
    geom_scale = clamp(niko_hang_drop / max(0.3, mix_hang_drop), 0.55, 0.90)

    bpy.context.scene.frame_set(48)
    deps.update()
    mix_lh_48 = src_M @ src_arm.pose.bones[src_map["LeftHand"]].head
    mix_rh_48 = src_M @ src_arm.pose.bones[src_map["RightHand"]].head
    mix_lip_y = 0.5 * (mix_lh_48.y + mix_rh_48.y)
    mix_lip_z = 0.5 * (mix_lh_48.z + mix_rh_48.z)

    fps = 60.0
    last_frame = 81
    num_samples = last_frame + 1
    duration = last_frame / fps  # 1.35s

    def remap_src_frame(u):
        # u 0.00..0.16: arm engagement & pre-pull load (src f48..f54 — skips awkward f42 deep wall-tuck!)
        # u 0.16..0.52: strong athletic pull-up & mantle over lip (src f54..f82)
        # u 0.52..0.76: step onto top deck & transfer weight onto feet (src f82..f104)
        # u 0.76..1.00: smooth upright rise into balanced standing (src f104..f112 -> idle f0)
        if u <= 0.16:
            t = u / 0.16
            return 48.0 + 6.0 * (0.35 * t + 0.65 * t * t)
        elif u <= 0.52:
            t = (u - 0.16) / 0.36
            return 54.0 + 28.0 * t
        elif u <= 0.76:
            t = (u - 0.52) / 0.24
            return 82.0 + 22.0 * t
        else:
            t = (u - 0.76) / 0.24
            return 104.0 + 8.0 * smoothstep(0.0, 1.0, t)

    raw_local_q = []
    raw_hips_rel_lip = []

    for i in range(num_samples):
        u = i / float(last_frame)
        sf = remap_src_frame(u)
        f_int = int(math.floor(sf))
        bpy.context.scene.frame_set(f_int, subframe=sf - f_int)
        deps.update()

        niko_world = {}
        for name in order:
            if name in src_map:
                pb = src_arm.pose.bones[src_map[name]]
                anim_bl = (src_rot_w @ pb.matrix.to_quaternion()).normalized()
                anim_gltf = bl_quat_to_gltf(anim_bl)
                delta = (anim_gltf @ src_rest_world_gltf[name].inverted()).normalized()
                niko_world[name] = (delta @ rest_world[name]).normalized()
            else:
                p = parents[name]
                niko_world[name] = niko_world[p] if (p and p in niko_world) else rest_world[name]

        raw_local_q.append(world_to_local_gltf(niko_world, order, parents))
        hp = src_M @ src_arm.pose.bones[src_map["Hips"]].head
        raw_hips_rel_lip.append(Vector((
            hp.x * geom_scale,
            (hp.y - mix_lip_y) * geom_scale,
            (hp.z - mix_lip_z) * geom_scale,
        )))

    # 2. Construct physically coherent Hips world trajectory + monotonic Root curves [0..1]
    start_hips_bl = Vector((0.0, -hang_hips0.x * scale_factor, hang_hips0.y * scale_factor))
    end_hips_bl = Vector((
        -idle_hips0.z * scale_factor,
        -TOTAL_FWD - idle_hips0.x * scale_factor,
        LIP_Y + idle_hips0.y * scale_factor,
    ))

    target_hips_world_bl = []
    up_curve = []
    fwd_curve = []

    for i in range(num_samples):
        u = i / float(last_frame)
        rel = raw_hips_rel_lip[i]

        # Vertical lift: subtle -2.5cm engagement load at u~0.06, strong rise through mantle, then upright stand-up
        mix_z = LIP_Y + rel.z
        # Keep hips outside the wall while pulling vertically up (u < 0.36), then carry cleanly over the lip
        wall_clear_y = 0.04 * (1.0 - smoothstep(0.28, 0.56, u))
        mix_y = max(-LIP_OUT - 0.55, -LIP_OUT + clamp(rel.y, -0.55, 0.42))
        if u < 0.46:
            # Ensure hips never push prematurely into the wall while chest is still clearing the lip
            min_y_outside = 0.06 - 0.34 * smoothstep(0.18, 0.46, u)
            mix_y = max(mix_y, min_y_outside)

        mix_hips = Vector((clamp(rel.x, -0.08, 0.08), mix_y + wall_clear_y, mix_z))

        w_start = 1.0 - smoothstep(0.0, 0.18, u)
        w_end = smoothstep(0.70, 1.0, u)

        h_bl = mix_hips.copy()
        if w_start > 1e-4:
            dip = Vector((0.0, 0.015, -0.025)) * math.sin(smoothstep(0.0, 0.16, u) * math.pi)
            h_bl = h_bl.lerp(start_hips_bl + dip, w_start)
        if w_end > 1e-4:
            h_bl = h_bl.lerp(end_hips_bl, w_end)

        # Ensure smooth continuous elevation over top deck once stepping up (u >= 0.52)
        if u >= 0.48:
            t_rise = smoothstep(0.48, 0.98, u)
            min_deck_hips_z = LIP_Y + 0.52 + (end_hips_bl.z - (LIP_Y + 0.52)) * (t_rise ** 1.35)
            h_bl.z = max(h_bl.z, min_deck_hips_z)

        h_bl.z = max(start_hips_bl.z - 0.03, h_bl.z)
        target_hips_world_bl.append(h_bl)

        up_curve.append(smoothstep(0.06, 0.64, u))
        fwd_curve.append(smoothstep(0.30, 0.78, u))

    # Light 3-tap smoothing on hips trajectory (endpoints locked)
    for _ in range(3):
        sm = target_hips_world_bl[:]
        for i in range(1, last_frame):
            sm[i] = target_hips_world_bl[i - 1] * 0.25 + target_hips_world_bl[i] * 0.5 + target_hips_world_bl[i + 1] * 0.25
        target_hips_world_bl = sm
    target_hips_world_bl[0] = start_hips_bl.copy()
    target_hips_world_bl[-1] = end_hips_bl.copy()

    # 3. Evaluate on Niko_Body.fbx, enforce wall clearance + deck foot grounding + lip arm IK
    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()
    M = arm.matrix_world
    rest_hips_bl = gltf_vec_to_bl(rest_pos["Hips"]) * scale_factor

    lh_lip = Vector((+0.232, -LIP_OUT - 0.012, LIP_Y + 0.010))
    rh_lip = Vector((-0.232, -LIP_OUT - 0.012, LIP_Y + 0.010))
    lh_deck = Vector((+0.24, -LIP_OUT - 0.26, LIP_Y + 0.025))
    rh_deck = Vector((-0.24, -LIP_OUT - 0.16, LIP_Y + 0.025))

    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []
    toe_floor = []

    for i in range(num_samples):
        u = i / float(last_frame)
        root_loc = Vector((0.0, -TOTAL_FWD * fwd_curve[i], LIP_Y * up_curve[i]))
        h_world = target_hips_world_bl[i].copy()

        # Blend rotations cleanly: hang f0 (u=0..0.18) -> Mixamo pull/mantle -> idle f0 (u=0.68..1.00)
        w_start = 1.0 - smoothstep(0.0, 0.18, u)
        w_end = smoothstep(0.68, 1.0, u)
        q_frame = {}
        for name in order:
            q = raw_local_q[i][name]
            if w_start > 1e-4 and name in hang_q0:
                q = slerp_shortest(q, hang_q0[name], w_start)
            if w_end > 1e-4 and name in idle_q0:
                ew = smoothstep(0.64, 0.96, u) if ("Arm" in name or "Hand" in name or "Shoulder" in name or name in ("Neck", "Head")) else w_end
                q = slerp_shortest(q, idle_q0[name], ew)
            q_frame[name] = q

        def hp_from_world(hw):
            d_bl = (hw - root_loc) - rest_hips_bl
            return rest_pos["Hips"] + bl_vec_to_gltf(d_bl) / scale_factor

        hp_gltf = hp_from_world(h_world)
        apply_pose_to_niko(arm, q_frame, hp_gltf, root_loc, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()

        # (A) Enforce vertical wall clearance on legs below the ledge lip (zero wall clipping!)
        enforce_leg_wall_clearance_bl(arm, deform_map, wall_y=-LIP_OUT, wall_top_z=LIP_Y, margin=0.055)

        # (B) Once feet are stepping onto the top deck (u >= 0.56), lift Hips.z if any foot/toe
        #     over the deck sinks below the top deck plane (LIP_Y)!
        if u >= 0.54 and u < 0.99:
            deck_lift_w = smoothstep(0.54, 0.66, u)
            l_toe = M @ arm.pose.bones[deform_map["LeftToeBase"]].head
            r_toe = M @ arm.pose.bones[deform_map["RightToeBase"]].head
            l_foot = M @ arm.pose.bones[deform_map["LeftFoot"]].head
            r_foot = M @ arm.pose.bones[deform_map["RightFoot"]].head

            min_over_deck_z = 999.0
            for pt in (l_toe, r_toe, Vector((l_foot.x, l_foot.y, l_foot.z - 0.08)), Vector((r_foot.x, r_foot.y, r_foot.z - 0.08))):
                if pt.y <= -LIP_OUT + 0.02:
                    min_over_deck_z = min(min_over_deck_z, pt.z)
            if min_over_deck_z < LIP_Y + 0.005:
                lift = ((LIP_Y + 0.005) - min_over_deck_z) * deck_lift_w
                h_world.z += clamp(lift, 0.0, 0.32)
                hp_gltf = hp_from_world(h_world)
                # Re-apply Hips location only (preserving cleared leg rotations!)
                d_gltf = hp_gltf - rest_pos["Hips"]
                d_bl_w = gltf_vec_to_bl(d_gltf) * scale_factor
                bone_rest_mat = arm.matrix_world @ arm.data.bones[deform_map["Hips"]].matrix_local
                arm.pose.bones[deform_map["Hips"]].location = bone_rest_mat.to_3x3().inverted() @ d_bl_w
                deps.update()

        # (C) Analytical 2-bone arm IK hand pinning onto ledge lip -> deck press -> smooth release!
        w_pin_l = 1.0 - smoothstep(0.50, 0.64, u)
        w_pin_r = 1.0 - smoothstep(0.54, 0.68, u)
        t_deck_l = smoothstep(0.42, 0.54, u)
        t_deck_r = smoothstep(0.48, 0.60, u)
        tgt_l = lh_lip.lerp(lh_deck, t_deck_l)
        tgt_r = rh_lip.lerp(rh_deck, t_deck_r)

        mantle_t = smoothstep(0.24, 0.52, u)
        pole_z = 1.25 + 0.95 * mantle_t
        pole_y = 0.30 - 0.14 * mantle_t
        l_pole = Vector((+0.52, pole_y, pole_z))
        r_pole = Vector((-0.52, pole_y, pole_z))

        if w_pin_l > 1e-4:
            solve_two_bone_arm_ik_bl(arm, deform_map, "Left", tgt_l, l_pole, blend=w_pin_l)
        if w_pin_r > 1e-4:
            solve_two_bone_arm_ik_bl(arm, deform_map, "Right", tgt_r, r_pole, blend=w_pin_r)
        deps.update()

        l_toe = M @ arm.pose.bones[deform_map["LeftToeBase"]].head
        r_toe = M @ arm.pose.bones[deform_map["RightToeBase"]].head
        l_foot = M @ arm.pose.bones[deform_map["LeftFoot"]].head
        r_foot = M @ arm.pose.bones[deform_map["RightFoot"]].head
        min_foot_z = min(l_toe.z, r_toe.z, l_foot.z - 0.08, r_foot.z - 0.08)
        toe_floor.append(round(min_foot_z, 4))

        solved_q = read_niko_local_q_as_gltf(arm, order, parents, rest_world, deform_map, arm_rest_world_bl)
        for name in order:
            qn = solved_q[name]
            if bone_tracks_q[name] and bone_tracks_q[name][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[name].append(qn)
        hips_pos_track.append(hp_gltf)

    times = [round(i / fps, 5) for i in range(num_samples)]
    bones_out = []
    for name in order:
        q_flat = []
        for q in bone_tracks_q[name]:
            q_flat.extend(q_to_gltf_arr(q))
        entry = {"name": name, "times": times, "q": q_flat}
        if name == "Hips":
            pos_flat = []
            for p in hips_pos_track:
                pos_flat.extend([round(p.x, 5), round(p.y, 5), round(p.z, 5)])
            entry["posTimes"] = times
            entry["pos"] = pos_flat
        bones_out.append(entry)

    clip = {
        "name": "climbUp",
        "source": "Refined derivative of climb-up-to-settle.fbx (lip-anchored pull-up & mantle, zero wall-clip, monotonic curves)",
        "fps": fps,
        "duration": round(duration, 4),
        "lastFrame": last_frame,
        "rootTimes": times,
        "modelScale": scale_factor,
        "lipOffsetOut": LIP_OUT,
        "lipOffsetY": LIP_Y,
        "topLandingInset": TOP_INSET,
        "upCurve": [round(v, 4) for v in up_curve],
        "fwdCurve": [round(v, 4) for v in fwd_curve],
        "toeFloor": toe_floor,
        "times": times,
        "bones": bones_out,
    }

    with open(OUT_CLIMBUP_JSON, "w", encoding="utf-8") as f:
        json.dump(clip, f, separators=(",", ":"))
    print(f"EXPORTED {OUT_CLIMBUP_JSON} ({os.path.getsize(OUT_CLIMBUP_JSON)} bytes, dur={duration:.2f}s, frames={num_samples})")
    return clip


def render_contact_sheet(name, clip, sample_indices, use_pullup_root, out_dir, order, parents, rest_world, rest_pos, scale_factor, end_on_right=False):
    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.render.resolution_x = 320
    scene.render.resolution_y = 320
    scene.render.film_transparent = False
    scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.color = (0.16, 0.18, 0.22)

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    wall_cx = +1.05 if end_on_right else 0.0  # In Blender, +X is Left, -X is Right -> ends right at x = -0.05!
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(wall_cx, -(LIP_OUT + 1.0), LIP_Y * 0.5))
    wall = bpy.context.active_object
    wall.scale = (2.2, 2.0, LIP_Y)

    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(wall_cx, -LIP_OUT, LIP_Y))
    lip_bar = bpy.context.active_object
    lip_bar.scale = (2.2, 0.04, 0.04)

    bone_lookup = {b["name"]: b for b in clip["bones"]}
    up_curve = clip.get("upCurve") or []
    fwd_curve = clip.get("fwdCurve") or []

    if use_pullup_root:
        cams = [
            (Vector((-5.2, -0.40, 2.25)), Vector((0.0, -0.40, 1.95))),
            (Vector((-3.5, 2.9, 3.55)), Vector((0.0, -0.35, 1.90))),
        ]
    else:
        cams = [
            (Vector((-3.4, -0.10, 1.05)), Vector((0.0, -0.10, 1.00))),
            (Vector((-2.2, 2.3, 2.15)), Vector((0.0, -0.15, 1.05))),
        ]

    print(f"\n--- VERIFY REFINED: {name} ---")
    rows = []
    for c_idx, (cpos, ctgt) in enumerate(cams):
        cam_obj.location = cpos
        cam_obj.rotation_euler = (ctgt - cpos).normalized().to_track_quat("-Z", "Y").to_euler()
        row = []
        for i_f, s_idx in enumerate(sample_indices):
            q_frame = {bn: gltf_arr_to_q(bone_lookup[bn]["q"][s_idx * 4 : s_idx * 4 + 4]) for bn in order}
            hp_arr = bone_lookup["Hips"]["pos"]
            hp = Vector((hp_arr[s_idx * 3], hp_arr[s_idx * 3 + 1], hp_arr[s_idx * 3 + 2]))
            root_loc = Vector((0.0, -TOTAL_FWD * fwd_curve[s_idx], LIP_Y * up_curve[s_idx])) if use_pullup_root else Vector((0.0, 0.0, 0.0))

            apply_pose_to_niko(arm, q_frame, hp, root_loc, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
            deps.update()

            if c_idx == 0:
                def ppos(bn):
                    return arm.matrix_world @ arm.pose.bones[deform_map[bn]].head
                lh, rh = ppos("LeftHand"), ppos("RightHand")
                hips, head = ppos("Hips"), ppos("Head")
                lt, rt = ppos("LeftToeBase"), ppos("RightToeBase")
                print(
                    f"  f{s_idx:02d}: LH=({lh.x:+.2f},{lh.y:+.2f},{lh.z:+.2f}) RH=({rh.x:+.2f},{rh.y:+.2f},{rh.z:+.2f}) "
                    f"Hips=({hips.y:+.2f},{hips.z:+.2f}) HeadZ={head.z:+.2f} "
                    f"LToe=({lt.y:+.2f},{lt.z:+.2f}) RToe=({rt.y:+.2f},{rt.z:+.2f})"
                )

            fp = os.path.join(out_dir, f"_ref_{name}_{c_idx}_{i_f}.png")
            scene.render.filepath = fp
            bpy.ops.render.render(write_still=True)
            row.append(fp)
        rows.append(row)

    loaded = [[bpy.data.images.load(p) for p in r] for r in rows]
    w, h = loaded[0][0].size
    ncols, nrows = len(loaded[0]), len(loaded)
    W, H = w * ncols, h * nrows
    grid = bpy.data.images.new(f"Grid_{name}", width=W, height=H, alpha=False)
    px_out = [0.0] * (W * H * 4)
    for r_i, row in enumerate(loaded):
        y_off = (nrows - 1 - r_i) * h
        for c_i, im in enumerate(row):
            px = list(im.pixels)
            x_off = c_i * w
            for y in range(h):
                src = y * w * 4
                dst = ((y_off + y) * W + x_off) * 4
                px_out[dst : dst + w * 4] = px[src : src + w * 4]
    out_png = os.path.join(out_dir, f"refined_{name}.png")
    grid.pixels = px_out
    grid.filepath_raw = out_png
    grid.file_format = "PNG"
    grid.save()
    for r in rows:
        for p in r:
            if os.path.exists(p):
                os.remove(p)
    print("PREVIEW_SAVED:", out_png)


if __name__ == "__main__":
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    hang_clip = generate_refined_hang(order, parents, rest_world, rest_pos, scale_factor)
    onehand_l_clip = generate_onehand_hang_left(hang_clip, order, parents, rest_world, rest_pos, scale_factor)
    pullup_clip = generate_refined_pullup(hang_clip, order, parents, rest_world, rest_pos, scale_factor)

    if "--preview" in sys.argv:
        idx = sys.argv.index("--preview")
        if idx + 1 < len(sys.argv):
            out_dir = sys.argv[idx + 1]
            os.makedirs(out_dir, exist_ok=True)
            render_contact_sheet("climb_hang_onehand_l", onehand_l_clip, [0, 18, 36, 54, 72], False, out_dir, order, parents, rest_world, rest_pos, scale_factor, end_on_right=True)
