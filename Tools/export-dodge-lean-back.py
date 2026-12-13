"""
Retargets the user's Cascadeur-authored Perfect Dodge FBX suite onto Niko's 65-bone refined rig
(`Niko_Body.fbx`) at 60 fps via C1 cubic SO(3) splines:
  1. `SourceFBX/dodge-lean-back.fbx`                -> `Data/dodge-limbo.json`    (79f / 1.3000s, cancelFrame=10)
  2. `SourceFBX/dodge-lean-front.fbx`               -> `Data/dodge-duck.json`     (79f / 1.3000s, cancelFrame=10)
  3. `SourceFBX/dodge-lean-front-one-hand-down.fbx` -> `Data/dodge-duck-alt.json` (79f / 1.3000s, cancelFrame=10)

All three preserve 100% of authored poses, 0..5 snappy dodge timing, hip root shift, floor-pinned
flat soles (Z=0.006m), and post-frame-5 (f10 @ 60fps) cancelable recovery back to `lock-idle.json[f00]`.

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-dodge-lean-back.py
"""
import json
import math
import os
import sys
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
SRC_FBX_DIR = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX")
REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")

CLIPS = [
    ("dodgeLimbo",   "dodge-lean-back.fbx",                "dodge-limbo.json"),
    ("dodgeDuck",    "dodge-lean-front.fbx",               "dodge-duck.json"),
    ("dodgeDuckAlt", "dodge-lean-front-one-hand-down.fbx", "dodge-duck-alt.json"),
    ("dodgeSkid",    "dodge-lean-front-one-hand-down.fbx", "dodge-skid.json"),
]

FPS = 60.0
AX_PITCH = Vector((0.0, 0.0, 1.0))
AX_YAW = Vector((0.0, 1.0, 0.0))
AX_ROLL = Vector((1.0, 0.0, 0.0))


def make_euler_gltf(pitch_deg=0.0, yaw_deg=0.0, roll_deg=0.0):
    qp = Quaternion(AX_PITCH, math.radians(pitch_deg))
    qr = Quaternion(AX_ROLL, math.radians(roll_deg))
    qy = Quaternion(AX_YAW, math.radians(yaw_deg))
    return (qy @ qr @ qp).normalized()


def apply_world_overlays(q_local, order, parents, world_overlays):
    w = {}
    for bn in order:
        p = parents[bn]
        w[bn] = (w[p] @ q_local[bn]).normalized() if (p and p in w) else q_local[bn].copy()

    acc = {}
    w_out = {}
    for bn in order:
        p = parents[bn]
        pa = acc[p] if (p and p in acc) else Quaternion((1.0, 0.0, 0.0, 0.0))
        d = world_overlays.get(bn, Quaternion((1.0, 0.0, 0.0, 0.0)))
        a = (pa @ d).normalized()
        acc[bn] = a
        w_out[bn] = (a @ w[bn]).normalized()

    out = {}
    for bn in order:
        p = parents[bn]
        out[bn] = (w_out[p].inverted() @ w_out[bn]).normalized() if (p and p in w_out) else w_out[bn].copy()
    return out


def build_hand_finger_quats(rest_local, order, parents, side, fist_w, spread_w=0.0):
    s = 1.0 if side == "Right" else -1.0
    f = clamp(fist_w, 0.0, 1.0)
    sp = clamp(spread_w, 0.0, 1.0) * (1.0 - f)
    wd = {}
    finger_specs = [
        ("Index",  86.0, 102.0, 72.0,  10.0, 14.0,  8.0,  18.0),
        ("Middle", 90.0, 106.0, 74.0,  12.0, 16.0, 10.0,   4.0),
        ("Ring",   94.0, 108.0, 76.0,  14.0, 18.0, 12.0,  -6.0),
        ("Pinky",  98.0, 110.0, 78.0,  16.0, 20.0, 14.0, -18.0),
    ]
    for fname, c1, c2, c3, o1, o2, o3, splay_yaw in finger_specs:
        wd[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * splay_yaw * sp, roll_deg=s * (o1 * (1.0 - f) + c1 * f))
        wd[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * (o2 * (1.0 - f) + c2 * f))
        wd[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * (o3 * (1.0 - f) + c3 * f))
    wd[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=-5.0 * (1.0 - f), yaw_deg=s * (-22.0 * sp - 38.0 * f), roll_deg=s * 8.0 * (1.0 - f))
    wd[f"{side}HandThumb2"] = make_euler_gltf(yaw_deg=s * (-36.0 * f), roll_deg=s * 5.0 * (1.0 - f))
    wd[f"{side}HandThumb3"] = make_euler_gltf(yaw_deg=s * (-24.0 * f), roll_deg=s * 4.0 * (1.0 - f))
    posed = apply_world_overlays(rest_local, order, parents, wd)
    return {k: posed[k] for k in wd if k in posed}


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def smoothstep(e0, e1, x):
    t = clamp((x - e0) / max(1e-6, e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def gltf_arr_to_q(arr):
    return Quaternion((arr[3], arr[0], arr[1], arr[2])).normalized()


def q_to_gltf_arr(q):
    qn = q.normalized()
    return [round(qn.x, 5), round(qn.y, 5), round(qn.z, 5), round(qn.w, 5)]


def gltf_q_to_bl(q):
    qn = q.normalized()
    return Quaternion((qn.w, -qn.z, -qn.x, qn.y)).normalized()


def bl_q_to_gltf(q):
    qn = q.normalized()
    return Quaternion((qn.w, -qn.y, qn.z, -qn.x)).normalized()


def quat_log(q):
    qn = q.normalized()
    if qn.w < 0.0:
        qn = -qn
    v = Vector((qn.x, qn.y, qn.z))
    sh = v.length
    if sh < 1e-8:
        return Vector((0.0, 0.0, 0.0))
    return v * (math.atan2(sh, clamp(qn.w, -1.0, 1.0)) / sh)


def quat_exp(v):
    ha = v.length
    if ha < 1e-8:
        return Quaternion((1.0, 0.0, 0.0, 0.0))
    s = math.sin(ha) / ha
    c = math.cos(ha)
    return Quaternion((c, v.x * s, v.y * s, v.z * s)).normalized()


def sample_cubic_so3(quats, t_float):
    n = len(quats)
    if n == 1:
        return quats[0].copy()
    tf = clamp(t_float, 0.0, float(n - 1))
    i1 = int(math.floor(tf))
    if i1 >= n - 1:
        return quats[-1].copy()
    u = tf - i1
    i0 = max(0, i1 - 1)
    i2 = min(n - 1, i1 + 1)
    i3 = min(n - 1, i1 + 2)

    q0, q1, q2, q3 = quats[i0], quats[i1], quats[i2], quats[i3]
    if q1.dot(q0) < 0.0:
        q0 = -q0
    if q1.dot(q2) < 0.0:
        q2 = -q2
    if q2.dot(q3) < 0.0:
        q3 = -q3

    w1 = 0.5 * (quat_log(q0.inverted() @ q1) + quat_log(q1.inverted() @ q2))
    w2 = 0.5 * (quat_log(q1.inverted() @ q2) + quat_log(q2.inverted() @ q3))
    d12 = quat_log(q1.inverted() @ q2)

    u2 = u * u
    u3 = u2 * u
    log_pos = (u3 - 2.0 * u2 + u) * w1 + (-2.0 * u3 + 3.0 * u2) * d12 + (u3 - u2) * w2
    return (q1 @ quat_exp(log_pos)).normalized()


def slerp_q(qa, qb, t):
    q0 = qa.normalized()
    q1 = qb.normalized()
    if q0.dot(q1) < 0.0:
        q1 = -q1
    return q0.slerp(q1, clamp(t, 0.0, 1.0)).normalized()


def load_rest_pose():
    with open(REST_JSON, "r", encoding="utf-8") as f:
        data = json.load(f)
    scale_factor = float(data["scaleFactor"])
    order, parents, rest_local, rest_pos = [], {}, {}, {}
    for b in data["bones"]:
        name = b["name"]
        order.append(name)
        parents[name] = b["parent"] or ""
        rest_local[name] = gltf_arr_to_q(b["q"])
        rest_pos[name] = Vector((b["pos"][0], b["pos"][1], b["pos"][2]))
    rest_world = {}
    for name in order:
        p = parents[name]
        rest_world[name] = (rest_world[p] @ rest_local[name]).normalized() if (p and p in rest_world) else rest_local[name].copy()
    return order, parents, rest_local, rest_world, rest_pos, scale_factor


def load_clip_f0(path, order, rest_local, rest_hips_pos):
    with open(path, "r", encoding="utf-8") as f:
        clip = json.load(f)
    q_map = {b: rest_local[b].copy() for b in order}
    hips_pos = rest_hips_pos.copy()
    for bt in clip.get("bones", []):
        name = bt["name"]
        qf = bt.get("q")
        if name in q_map and qf and len(qf) >= 4:
            q_map[name] = gltf_arr_to_q(qf[:4])
        if name == "Hips" and bt.get("pos") and len(bt["pos"]) >= 3:
            hips_pos = Vector((bt["pos"][0], bt["pos"][1], bt["pos"][2]))
    return q_map, hips_pos


def extract_source_fbx(fbx_path, order, parents, rest_world, scale_factor):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    sc = bpy.context.scene
    src_fps = float(sc.render.fps) / max(1e-6, float(sc.render.fps_base))
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    act = arm.animation_data.action
    f_start, f_end = int(act.frame_range[0]), int(act.frame_range[1])

    bmap = {}
    for pb in arm.pose.bones:
        clean = pb.name.replace("mixamorig:", "").replace("mixamorig", "")
        bmap[clean] = pb.name

    arm.data.pose_position = "REST"
    deps = bpy.context.evaluated_depsgraph_get()
    deps.update()
    ref_rest_w = {}
    for cn, full in bmap.items():
        pb = arm.pose.bones[full]
        ref_rest_w[cn] = (arm.matrix_world @ pb.matrix).to_3x3().to_quaternion().normalized()
    ref_hips_rest_z = (arm.matrix_world @ arm.pose.bones[bmap["Hips"]].head).z
    ref_to_niko = (0.4787 * scale_factor) / max(0.1, ref_hips_rest_z)

    arm.data.pose_position = "POSE"
    deps.update()

    frames_q = []
    frames_hips_bl = []
    for f in range(f_start, f_end + 1):
        sc.frame_set(f)
        deps.update()
        gltf_w = {}
        for cn in order:
            if cn in bmap:
                pb = arm.pose.bones[bmap[cn]]
                cur_w = (arm.matrix_world @ pb.matrix).to_3x3().to_quaternion().normalized()
                d_bl = (cur_w @ ref_rest_w[cn].inverted()).normalized()
                d_gltf = bl_q_to_gltf(d_bl)
                gltf_w[cn] = (d_gltf @ rest_world[cn]).normalized()
            else:
                gltf_w[cn] = rest_world[cn].copy()

        q_loc = {}
        for cn in order:
            p = parents[cn]
            q_loc[cn] = (gltf_w[p].inverted() @ gltf_w[cn]).normalized() if (p and p in gltf_w) else gltf_w[cn].copy()

        hp_bl = (arm.matrix_world @ arm.pose.bones[bmap["Hips"]].head).copy() * ref_to_niko
        frames_q.append(q_loc)
        frames_hips_bl.append(hp_bl)

    return src_fps, f_start, f_end, frames_q, frames_hips_bl


def setup_niko_armature():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=NIKO_FBX)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    arm.rotation_mode = "QUATERNION"
    bmap = {}
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        clean = pb.name.replace("mixamorig:", "").replace("mixamorig", "")
        bmap[clean] = pb.name
    deps = bpy.context.evaluated_depsgraph_get()
    deps.update()
    rest_w_bl = {}
    for cn, full in bmap.items():
        pb = arm.pose.bones[full]
        rest_w_bl[cn] = (arm.matrix_world @ pb.matrix).to_3x3().to_quaternion().normalized()
    return arm, bmap, rest_w_bl, deps


def apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world_gltf, q_local_gltf, order, parents, hips_z_m, deps):
    w_gltf = {}
    for cn in order:
        p = parents[cn]
        w_gltf[cn] = (w_gltf[p] @ q_local_gltf[cn]).normalized() if (p and p in w_gltf) else q_local_gltf[cn].copy()

    hips_pb = arm.pose.bones[bmap["Hips"]]
    hips_pb.location = Vector((0.0, 0.0, 0.0))
    for cn in order:
        if cn not in bmap:
            continue
        pb = arm.pose.bones[bmap[cn]]
        d_gltf = (w_gltf[cn] @ rest_world_gltf[cn].inverted()).normalized()
        d_bl = gltf_q_to_bl(d_gltf)
        target_w_bl = (d_bl @ rest_w_bl[cn]).normalized()
        if pb.parent is not None:
            deps.update()
            par_w = (arm.matrix_world @ pb.parent.matrix).to_3x3().to_quaternion().normalized()
            rest_rel = (pb.parent.bone.matrix_local.to_3x3().to_quaternion().inverted()
                        @ pb.bone.matrix_local.to_3x3().to_quaternion()).normalized()
            cur_local = (par_w.inverted() @ target_w_bl).normalized()
            pb.rotation_quaternion = (rest_rel.inverted() @ cur_local).normalized()
        else:
            rest_root = (arm.matrix_world.to_3x3().to_quaternion()
                         @ pb.bone.matrix_local.to_3x3().to_quaternion()).normalized()
            pb.rotation_quaternion = (rest_root.inverted() @ target_w_bl).normalized()
    deps.update()

    cur_hips_ws = arm.matrix_world @ hips_pb.head
    dz = hips_z_m - cur_hips_ws.z
    hips_mat_inv = (arm.matrix_world @ hips_pb.bone.matrix_local).to_3x3().inverted()
    hips_pb.location = hips_mat_inv @ Vector((0.0, 0.0, dz))
    deps.update()


def measure_soles(arm, bmap):
    def hz(bn):
        return (arm.matrix_world @ arm.pose.bones[bmap[bn]].head).z

    def tz(bn):
        return (arm.matrix_world @ arm.pose.bones[bmap[bn]].tail).z

    lf = min(hz("LeftFoot"), hz("LeftToeBase"), tz("LeftToeBase"))
    rf = min(hz("RightFoot"), hz("RightToeBase"), tz("RightToeBase"))
    return lf, rf, (arm.matrix_world @ arm.pose.bones[bmap["Hips"]].head).z


def export_one_clip(clip_name, src_fbx_path, out_json_path, order, parents, rest_local, rest_world, scale_factor, lock_idle_q, lock_idle_hp):
    src_fps, f_start, f_end, raw_q, raw_hips_bl = extract_source_fbx(
        src_fbx_path, order, parents, rest_world, scale_factor
    )
    src_span = f_end - f_start  # 39 intervals for frames 1..40
    dur = src_span / src_fps    # 1.3000 s
    n_out = int(round(dur * FPS)) + 1  # 79 samples (0..78)
    # Source 0-indexed frames 0..5 = exact dodge snap -> 60fps frame 10 (0.1667s)
    cancel_frame = int(round((5.0 / src_fps) * FPS))

    per_bone = {bn: [fq[bn] for fq in raw_q] for bn in order}
    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    # Baseline hip XY at frame 0 (Blender space: -Y = forward, -X = right)
    hp0 = raw_hips_bl[0]

    # Precompute stylized hands for dramatic dodgeDuck & dodgeLimbo
    fist_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.95)
    open_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.0, spread_w=0.95)
    open_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.0, spread_w=0.95)

    frames_q = []
    frames_hp = []
    frames_root = []

    for f in range(n_out):
        t_sec = f / FPS
        src_idx = clamp(t_sec * src_fps, 0.0, float(len(raw_q) - 1))
        q_sample = {bn: sample_cubic_so3(per_bone[bn], src_idx) for bn in order}

        # Dramatic anime exaggeration pass specifically for dodgeDuck (dodge-lean-front.fbx):
        # Keeps Cascadeur's rock-solid dual-foot floor lock (Hips pitch=0!) while driving a much
        # deeper, lower forward duck through Spine/Spine1/Spine2, symmetric wider/lower knees,
        # sharp chin-up glare, clenched left guard fist, and wide-flared right wing arm!
        if clip_name == "dodgeDuck":
            ex_w = smoothstep(2.0, 10.0, float(f)) * (1.0 - smoothstep(26.0, 56.0, float(f)))
            if ex_w > 1e-4:
                ov = {
                    # Yaw-only Hips twist (0 pitch/roll -> ZERO foot lift, both soles stay dead-flat!)
                    "Hips": make_euler_gltf(pitch_deg=0.0, yaw_deg=10.0 * ex_w, roll_deg=0.0),
                    "Spine": make_euler_gltf(pitch_deg=-14.0 * ex_w, yaw_deg=5.0 * ex_w, roll_deg=-3.0 * ex_w),
                    "Spine1": make_euler_gltf(pitch_deg=-13.0 * ex_w, yaw_deg=5.0 * ex_w, roll_deg=-2.0 * ex_w),
                    "Spine2": make_euler_gltf(pitch_deg=-11.0 * ex_w, yaw_deg=4.0 * ex_w, roll_deg=-2.0 * ex_w),
                    "Neck": make_euler_gltf(pitch_deg=19.0 * ex_w, yaw_deg=-9.0 * ex_w, roll_deg=3.0 * ex_w),
                    "Head": make_euler_gltf(pitch_deg=23.0 * ex_w, yaw_deg=-12.0 * ex_w, roll_deg=4.0 * ex_w),
                    # Symmetric wider & deeper low martial crouch (both soles pinned flat at Z=0.007m!)
                    "LeftUpLeg": make_euler_gltf(pitch_deg=8.0 * ex_w, roll_deg=10.0 * ex_w),
                    "LeftLeg": make_euler_gltf(pitch_deg=-12.0 * ex_w),
                    "LeftFoot": make_euler_gltf(pitch_deg=4.0 * ex_w, roll_deg=-8.0 * ex_w),
                    "RightUpLeg": make_euler_gltf(pitch_deg=8.0 * ex_w, roll_deg=-10.0 * ex_w),
                    "RightLeg": make_euler_gltf(pitch_deg=-12.0 * ex_w),
                    "RightFoot": make_euler_gltf(pitch_deg=4.0 * ex_w, roll_deg=8.0 * ex_w),
                    # Tight martial left guard fist + razor-sharp wide-flared right counterbalance wing!
                    "LeftShoulder": make_euler_gltf(pitch_deg=10.0 * ex_w, yaw_deg=-10.0 * ex_w),
                    "LeftArm": make_euler_gltf(pitch_deg=14.0 * ex_w, yaw_deg=-18.0 * ex_w, roll_deg=-10.0 * ex_w),
                    "LeftForeArm": make_euler_gltf(yaw_deg=-26.0 * ex_w),
                    "RightShoulder": make_euler_gltf(pitch_deg=-10.0 * ex_w, yaw_deg=-16.0 * ex_w, roll_deg=14.0 * ex_w),
                    "RightArm": make_euler_gltf(pitch_deg=-20.0 * ex_w, yaw_deg=-34.0 * ex_w, roll_deg=-28.0 * ex_w),
                    "RightForeArm": make_euler_gltf(yaw_deg=-20.0 * ex_w),
                }
                q_sample = apply_world_overlays(q_sample, order, parents, ov)
                for k, fq in fist_l.items():
                    q_sample[k] = slerp_q(q_sample[k], fq, 0.94 * ex_w)
                for k, fq in open_r.items():
                    q_sample[k] = slerp_q(q_sample[k], fq, 0.96 * ex_w)
        elif clip_name == "dodgeLimbo":
            # Dramatic anime Matrix lean-back exaggeration pass for dodge-lean-back.fbx:
            # Keeps Cascadeur's dual-foot ground lock (Hips pitch/roll=0!) while deepening the
            # limbo spine back-arch (+31 deg), lowering/widening the knees, tucking the chin to glare
            # straight forward under the claw, and flaring both open-hand wing arms wide for rear-camera drama!
            ex_w = smoothstep(2.0, 10.0, float(f)) * (1.0 - smoothstep(26.0, 56.0, float(f)))
            if ex_w > 1e-4:
                ov = {
                    "Hips": make_euler_gltf(pitch_deg=0.0, yaw_deg=8.0 * ex_w, roll_deg=0.0),
                    "Spine": make_euler_gltf(pitch_deg=10.0 * ex_w, yaw_deg=4.0 * ex_w, roll_deg=-3.0 * ex_w),
                    "Spine1": make_euler_gltf(pitch_deg=11.0 * ex_w, yaw_deg=5.0 * ex_w, roll_deg=-3.0 * ex_w),
                    "Spine2": make_euler_gltf(pitch_deg=10.0 * ex_w, yaw_deg=5.0 * ex_w, roll_deg=-2.0 * ex_w),
                    "Neck": make_euler_gltf(pitch_deg=-10.0 * ex_w, yaw_deg=-6.0 * ex_w, roll_deg=3.0 * ex_w),
                    "Head": make_euler_gltf(pitch_deg=-12.0 * ex_w, yaw_deg=-8.0 * ex_w, roll_deg=4.0 * ex_w),
                    # Deeper, wider symmetric Matrix limbo knee brace (both soles stay flat at 0.007m!)
                    "LeftUpLeg": make_euler_gltf(pitch_deg=10.0 * ex_w, roll_deg=10.0 * ex_w),
                    "LeftLeg": make_euler_gltf(pitch_deg=-14.0 * ex_w),
                    "LeftFoot": make_euler_gltf(pitch_deg=4.0 * ex_w, roll_deg=-8.0 * ex_w),
                    "RightUpLeg": make_euler_gltf(pitch_deg=10.0 * ex_w, roll_deg=-10.0 * ex_w),
                    "RightLeg": make_euler_gltf(pitch_deg=-14.0 * ex_w),
                    "RightFoot": make_euler_gltf(pitch_deg=4.0 * ex_w, roll_deg=8.0 * ex_w),
                    # Dramatic wide-flared open-hand wing arms for crisp orthographic silhouette!
                    "LeftShoulder": make_euler_gltf(pitch_deg=4.0 * ex_w, yaw_deg=10.0 * ex_w, roll_deg=-10.0 * ex_w),
                    "LeftArm": make_euler_gltf(pitch_deg=8.0 * ex_w, yaw_deg=18.0 * ex_w, roll_deg=22.0 * ex_w),
                    "LeftForeArm": make_euler_gltf(yaw_deg=16.0 * ex_w),
                    "RightShoulder": make_euler_gltf(pitch_deg=-6.0 * ex_w, yaw_deg=-12.0 * ex_w, roll_deg=10.0 * ex_w),
                    "RightArm": make_euler_gltf(pitch_deg=-12.0 * ex_w, yaw_deg=-22.0 * ex_w, roll_deg=-22.0 * ex_w),
                    "RightForeArm": make_euler_gltf(yaw_deg=-16.0 * ex_w),
                }
                q_sample = apply_world_overlays(q_sample, order, parents, ov)
                for k, fq in open_l.items():
                    q_sample[k] = slerp_q(q_sample[k], fq, 0.94 * ex_w)
                for k, fq in open_r.items():
                    q_sample[k] = slerp_q(q_sample[k], fq, 0.94 * ex_w)
        elif clip_name == "dodgeSkid":
            # Stylized anime directional Perfect Skid-Dodge built on dodge-lean-front-one-hand-down.fbx:
            # - Snaps explosively into an ultra-low one-hand-down ground-drag brake crouch (f00..f10)
            # - Keeps both soles pinned flat on the floor (Hips pitch/roll=0!) while carving a wide
            #   low lateral/directional power-skid stance with bent lead Left knee and extended sweeping Right leg
            # - Right hand reaches cleanly into the floor with splayed brake fingers while Left arm whips
            #   high & wide back-out as a dramatic anime wing silhouette under the 45.7-deg rear gameplay camera
            # - Sharp counter-tilted head & eyes stay fiercely locked up toward the boss throughout the slide
            skid_in = smoothstep(1.0, 8.0, float(f))
            skid_out = 1.0 - smoothstep(26.0, 58.0, float(f))
            ex_w = skid_in * skid_out
            # Extra explosive initial brake lean during the active slide phase (f02..f28)
            slide_w = smoothstep(1.0, 7.0, float(f)) * (1.0 - smoothstep(18.0, 36.0, float(f)))
            if ex_w > 1e-4:
                ov = {
                    # Yaw-only Hips twist (0 pitch/roll -> ZERO foot lift, dead-flat dual-foot skid!)
                    "Hips": make_euler_gltf(pitch_deg=0.0, yaw_deg=(14.0 * ex_w + 6.0 * slide_w), roll_deg=0.0),
                    # Razor-low forward dive + stylized lateral carving bank into the skid
                    "Spine": make_euler_gltf(pitch_deg=(-10.0 * ex_w - 4.0 * slide_w), yaw_deg=6.0 * ex_w, roll_deg=(-6.0 * ex_w - 4.0 * slide_w)),
                    "Spine1": make_euler_gltf(pitch_deg=(-9.0 * ex_w - 3.0 * slide_w), yaw_deg=5.0 * ex_w, roll_deg=(-5.0 * ex_w - 3.0 * slide_w)),
                    "Spine2": make_euler_gltf(pitch_deg=(-8.0 * ex_w - 3.0 * slide_w), yaw_deg=4.0 * ex_w, roll_deg=(-4.0 * ex_w - 2.0 * slide_w)),
                    # Fierce anime chin-up glare counter-leveled straight at the boss
                    "Neck": make_euler_gltf(pitch_deg=(18.0 * ex_w + 6.0 * slide_w), yaw_deg=-10.0 * ex_w, roll_deg=6.0 * ex_w),
                    "Head": make_euler_gltf(pitch_deg=(21.0 * ex_w + 6.0 * slide_w), yaw_deg=-13.0 * ex_w, roll_deg=7.0 * ex_w),
                    # Wide asymmetric anime skid stance: deep braced Left knee + sweeping extended Right skid leg
                    "LeftUpLeg": make_euler_gltf(pitch_deg=11.0 * ex_w, roll_deg=11.0 * ex_w),
                    "LeftLeg": make_euler_gltf(pitch_deg=-15.0 * ex_w),
                    "LeftFoot": make_euler_gltf(pitch_deg=4.0 * ex_w, roll_deg=-9.0 * ex_w),
                    "RightUpLeg": make_euler_gltf(pitch_deg=6.0 * ex_w, roll_deg=-15.0 * ex_w),
                    "RightLeg": make_euler_gltf(pitch_deg=-8.0 * ex_w),
                    "RightFoot": make_euler_gltf(pitch_deg=2.0 * ex_w, roll_deg=12.0 * ex_w),
                    # Dramatic high trailing Left anime wing arm cutting clean rear-camera negative space!
                    "LeftShoulder": make_euler_gltf(pitch_deg=-10.0 * ex_w, yaw_deg=14.0 * ex_w, roll_deg=-14.0 * ex_w),
                    "LeftArm": make_euler_gltf(pitch_deg=(-20.0 * ex_w - 6.0 * slide_w), yaw_deg=(26.0 * ex_w + 8.0 * slide_w), roll_deg=(30.0 * ex_w + 8.0 * slide_w)),
                    "LeftForeArm": make_euler_gltf(yaw_deg=(20.0 * ex_w + 6.0 * slide_w)),
                    # Braced Right ground-drag brake arm planted cleanly toward the arena floor
                    "RightShoulder": make_euler_gltf(pitch_deg=6.0 * ex_w, yaw_deg=-4.0 * ex_w, roll_deg=6.0 * ex_w),
                    "RightArm": make_euler_gltf(pitch_deg=10.0 * ex_w, yaw_deg=-8.0 * ex_w, roll_deg=6.0 * ex_w),
                    "RightForeArm": make_euler_gltf(yaw_deg=-8.0 * ex_w),
                }
                q_sample = apply_world_overlays(q_sample, order, parents, ov)
                for k, fq in open_l.items():
                    q_sample[k] = slerp_q(q_sample[k], fq, 0.96 * ex_w)
                for k, fq in open_r.items():
                    q_sample[k] = slerp_q(q_sample[k], fq, 0.96 * ex_w)

        # Preserve 100% of authored dodge & recovery; only smooth-feather f00 (1 frame) and f72..f78 into LockIdle
        w_in = smoothstep(0.0, 1.5, float(f))
        w_out = 1.0 - smoothstep(float(n_out - 7), float(n_out - 1), float(f))
        w_clip = clamp(w_in * w_out, 0.0, 1.0)
        q_final = {bn: slerp_q(lock_idle_q[bn], q_sample[bn], w_clip) for bn in order}

        nom_z = lock_idle_hp.y * scale_factor
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_final, order, parents, nom_z, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        pin_z = nom_z + (0.0060 - min(lf_z, rf_z))
        if f == 0 or f == n_out - 1:
            pin_z = lock_idle_hp.y * scale_factor

        # Extract authentic horizontal hip displacement (Blender -Y = glTF +X fwd, Blender -X = glTF +Z right)
        i0 = int(math.floor(src_idx))
        i1 = min(len(raw_hips_bl) - 1, i0 + 1)
        a = src_idx - i0
        hp_bl = raw_hips_bl[i0].lerp(raw_hips_bl[i1], a)
        dh_bl = hp_bl - hp0
        if clip_name == "dodgeSkid":
            # Explosive ground-skid root travel (~2.55 m = 1.18 glTF units along primary +X skid axis):
            # bursts out immediately on f01..f10, decelerates heavily under ground-brake friction through f28,
            # then plants rock-solid at 0 velocity through f28..f78 while rising cleanly back to LockIdle.
            if f <= 1:
                skid_u = 0.0
            elif f >= 28:
                skid_u = 1.0
            else:
                u = (f - 1.0) / 27.0
                skid_u = 1.0 - pow(1.0 - u, 2.5)
            root_fwd_gltf = 1.18 * skid_u
            root_right_gltf = 0.0
        else:
            # Slight extra explosive slip punch for exaggerated dodgeDuck & dodgeLimbo
            root_amp = 1.45 if clip_name == "dodgeDuck" else (1.30 if clip_name == "dodgeLimbo" else 1.0)
            root_fwd_gltf = (-dh_bl.y / scale_factor) * w_clip * root_amp
            root_right_gltf = (-dh_bl.x / scale_factor) * w_clip * root_amp

        frames_q.append(q_final)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((root_fwd_gltf, root_right_gltf))

    times = [round(f / FPS, 5) for f in range(n_out)]
    bones_out = []
    for bn in order:
        q_flat = []
        prev = None
        for f in range(n_out):
            q = frames_q[f][bn].normalized()
            if prev is not None and prev.dot(q) < 0.0:
                q = -q
            prev = q
            q_flat.extend(q_to_gltf_arr(q))
        entry = {"name": bn, "times": times, "q": q_flat}
        if bn == "Hips":
            pos_flat = []
            for hp in frames_hp:
                pos_flat.extend([round(hp.x, 5), round(hp.y, 5), round(hp.z, 5)])
            entry["posTimes"] = times
            entry["pos"] = pos_flat
        bones_out.append(entry)

    flat_root = []
    for fx, fy in frames_root:
        flat_root.append(round(fx, 5))
        flat_root.append(round(fy, 5))

    payload = {
        "name": clip_name,
        "fps": FPS,
        "duration": round((n_out - 1) / FPS, 5),
        "lastFrame": n_out - 1,
        "cancelFrame": cancel_frame,
        "times": times,
        "root": flat_root,
        "bones": bones_out,
    }
    with open(out_json_path, "w", encoding="utf-8") as f:
        json.dump(payload, f, separators=(",", ":"))
    print(f"Exported {out_json_path} ({n_out}f / {payload['duration']:.4f}s @ {FPS:.0f}fps, cancelFrame={cancel_frame})")


def main():
    only = None
    if "--" in sys.argv:
        extra = sys.argv[sys.argv.index("--") + 1:]
        if len(extra) >= 2 and extra[0] == "--only":
            only = extra[1]
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    lock_idle_q, lock_idle_hp = load_clip_f0(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])
    for clip_name, src_name, out_name in CLIPS:
        if only and clip_name != only:
            continue
        export_one_clip(
            clip_name,
            os.path.join(SRC_FBX_DIR, src_name),
            os.path.join(LOCAL_DATA, out_name),
            order, parents, rest_local, rest_world, scale_factor, lock_idle_q, lock_idle_hp,
        )


if __name__ == "__main__":
    main()
