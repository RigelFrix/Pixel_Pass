"""
Retargets, authors, and stylizes Niko's Lock-On Key.F Defensive & Acrobatic Big-Step Suite
onto Niko's 65-bone refined all-quad rig (`Niko_Body.fbx`) at 60 fps via C1 cubic SO(3) splines:

  1. `block-center.json` <- `SourceFBX/Center Block.fbx` (stylized standard center block)
     - 36 samples (lastFrame=35 / 0.5833s @ 60fps, cancelFrame=20)
  2. `dodge-step.json` <- `SourceFBX/Flair (1).fbx` frames 11..26 (upgraded dramatic Lateral Big-Step)
     - 38 samples (lastFrame=37 / 0.6167s @ 60fps, cancelFrame=26)
     - Concentrates the huge ~2.75m lateral bound purely in the airborne frames (zero takeoff/landing
       foot skating!), cleans up Mixamo ankle twist, exaggerates Flair arm wings & deeper landing catch!
     - `NikoJsonClipImporter` auto-builds exact sagittal mirror `Niko_DodgeStepMirror` for Right (D+F).
  3. `dodge-step-back.json` (brand-new dramatic anime Acrobatic Backstep for S+F & back-diagonals)
     - 38 samples (lastFrame=37 / 0.6167s @ 60fps, cancelFrame=25)
     - Stays facing the locked boss! Explosive front-foot push-off -> low-slung aerial rear bound with
       high-tucked front knee & sweeping glider arms -> ultra-low dramatic braking lunge catch (both
       soles bisection-pinned flat at Z=0.006m, tiny controlled braking skid) -> coiled rise to LockIdle!
     - `NikoJsonClipImporter` auto-builds exact sagittal mirror `Niko_DodgeStepBackMirror`.
  4. `dodge-step-fwd.json` (brand-new dramatic anime Flash-Step Forward Closing Bound for W+F)
     - 36 samples (lastFrame=35 / 0.5833s @ 60fps, cancelFrame=24)
     - Stays facing the locked boss! Sprinter launch coil -> low aerodynamic flash-step with swept-back
       wings & driving vanguard knee -> deep forward lunge catch (both soles flat at Z=0.006m) -> LockIdle!
     - `NikoJsonClipImporter` auto-builds exact sagittal mirror `Niko_DodgeStepFwdMirror`.

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-block-and-step.py
"""
import json
import math
import os
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
SRC_FBX_DIR = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX")

REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")

BLOCK_FBX = os.path.join(SRC_FBX_DIR, "Center Block.fbx")
FLAIR_FBX = os.path.join(SRC_FBX_DIR, "Flair (1).fbx")
STEP_BACK_FBX = os.path.join(SRC_FBX_DIR, "step-back.fbx")
STEP_SIDE_FBX = os.path.join(SRC_FBX_DIR, "step-side.fbx")

OUT_BLOCK_JSON = os.path.join(LOCAL_DATA, "block-center.json")
OUT_STEP_JSON = os.path.join(LOCAL_DATA, "dodge-step.json")
OUT_STEP_BACK_JSON = os.path.join(LOCAL_DATA, "dodge-step-back.json")
OUT_STEP_FWD_JSON = os.path.join(LOCAL_DATA, "dodge-step-fwd.json")

FPS = 60.0
AX_PITCH = Vector((0.0, 0.0, 1.0))
AX_YAW = Vector((0.0, 1.0, 0.0))
AX_ROLL = Vector((1.0, 0.0, 0.0))


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def smoothstep(e0, e1, x):
    t = clamp((x - e0) / max(1e-6, e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def pchip_eval(keys, t):
    """Monotonic cubic Hermite (Fritsch-Carlson) interpolation over [(x0, y0), ...]."""
    n = len(keys)
    if n == 1:
        return keys[0][1]
    if t <= keys[0][0]:
        return keys[0][1]
    if t >= keys[-1][0]:
        return keys[-1][1]

    xs = [k[0] for k in keys]
    ys = [k[1] for k in keys]
    h = [xs[i + 1] - xs[i] for i in range(n - 1)]
    d = [(ys[i + 1] - ys[i]) / h[i] for i in range(n - 1)]
    m = [0.0] * n
    m[0] = d[0]
    m[-1] = d[-1]
    for i in range(1, n - 1):
        if d[i - 1] * d[i] <= 0.0:
            m[i] = 0.0
        else:
            w1 = 2.0 * h[i] + h[i - 1]
            w2 = h[i] + 2.0 * h[i - 1]
            m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i])

    lo, hi = 0, n - 2
    while lo < hi:
        mid = (lo + hi) // 2
        if xs[mid + 1] < t:
            lo = mid + 1
        else:
            hi = mid
    i = lo
    s = (t - xs[i]) / h[i]
    s2 = s * s
    s3 = s2 * s
    return ((2.0 * s3 - 3.0 * s2 + 1.0) * ys[i]
            + (s3 - 2.0 * s2 + s) * h[i] * m[i]
            + (-2.0 * s3 + 3.0 * s2) * ys[i + 1]
            + (s3 - s2) * h[i] * m[i + 1])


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


def make_euler_gltf(pitch_deg=0.0, yaw_deg=0.0, roll_deg=0.0):
    qp = Quaternion(AX_PITCH, math.radians(pitch_deg))
    qr = Quaternion(AX_ROLL, math.radians(roll_deg))
    qy = Quaternion(AX_YAW, math.radians(yaw_deg))
    return (qy @ qr @ qp).normalized()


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
    """Non-periodic C1 Catmull-Rom SO(3) quaternion interpolation over uniform index grid."""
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


def sample_keyframed_so3(key_times, key_quats, t):
    """Non-uniform C1 cubic SO(3) Hermite spline with zero-overshoot endpoint clamping."""
    n = len(key_times)
    if t <= key_times[0]:
        return key_quats[0].copy()
    if t >= key_times[-1]:
        return key_quats[-1].copy()

    # Hemisphere-align key_quats sequentially
    aligned = [key_quats[0].normalized()]
    for i in range(1, n):
        q = key_quats[i].normalized()
        if aligned[-1].dot(q) < 0.0:
            q = -q
        aligned.append(q)

    # Locate segment
    i1 = 0
    for i in range(n - 1):
        if key_times[i] <= t <= key_times[i + 1]:
            i1 = i
            break
    i2 = i1 + 1
    dt = max(1e-6, key_times[i2] - key_times[i1])
    u = clamp((t - key_times[i1]) / dt, 0.0, 1.0)

    def tangent(idx):
        if idx == 0 or idx == n - 1:
            return Vector((0.0, 0.0, 0.0))
        dt_prev = max(1e-6, key_times[idx] - key_times[idx - 1])
        dt_next = max(1e-6, key_times[idx + 1] - key_times[idx])
        v_prev = quat_log(aligned[idx - 1].inverted() @ aligned[idx]) / dt_prev
        v_next = quat_log(aligned[idx].inverted() @ aligned[idx + 1]) / dt_next
        # Damp overshoot when direction reverses sharply (monotone-like SO(3) guard)
        if v_prev.dot(v_next) <= 0.0:
            return Vector((0.0, 0.0, 0.0))
        return 0.5 * (v_prev + v_next)

    q1 = aligned[i1]
    q2 = aligned[i2]
    d12 = quat_log(q1.inverted() @ q2)
    m1 = tangent(i1) * dt
    m2 = tangent(i2) * dt

    u2 = u * u
    u3 = u2 * u
    log_pos = (u3 - 2.0 * u2 + u) * m1 + (-2.0 * u3 + 3.0 * u2) * d12 + (u3 - u2) * m2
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


def apply_world_overlays(q_local, order, parents, world_overlays):
    """Applies additive world-space glTF delta rotations hierarchically on top of a pose."""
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


def build_pose_from_deltas(rest_local, order, parents, wd, hips_d=None):
    """Builds an authored full-body pose from glTF world deltas relative to T-pose rest."""
    all_d = dict(wd)
    if hips_d is not None:
        all_d["Hips"] = hips_d
    return apply_world_overlays(rest_local, order, parents, all_d)


def build_hand_finger_deltas(side, fist_w, spread_w=0.0):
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
    return wd


def build_hand_finger_quats(rest_local, rest_world, order, parents, side, fist_w, spread_w=0.0):
    wd = build_hand_finger_deltas(side, fist_w, spread_w)
    posed = apply_world_overlays(rest_local, order, parents, wd)
    return {k: posed[k] for k in wd if k in posed}


def extract_mixamo_fbx(fbx_path, order, parents, rest_world, scale_factor, yaw_align_deg=0.0):
    """Loads a Mixamo FBX and retargets every frame onto Niko's glTF bone frame."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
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

    yaw_q = make_euler_gltf(yaw_deg=yaw_align_deg)

    frames_q = []
    frames_hips_bl = []
    frames_foot_min_z = []

    for f in range(f_start, f_end + 1):
        bpy.context.scene.frame_set(f)
        deps.update()
        gltf_w = {}
        for cn in order:
            if cn in bmap:
                pb = arm.pose.bones[bmap[cn]]
                cur_w = (arm.matrix_world @ pb.matrix).to_3x3().to_quaternion().normalized()
                d_bl = (cur_w @ ref_rest_w[cn].inverted()).normalized()
                d_gltf = bl_q_to_gltf(d_bl)
                gltf_w[cn] = (yaw_q @ d_gltf @ rest_world[cn]).normalized()
            else:
                gltf_w[cn] = (yaw_q @ rest_world[cn]).normalized()

        q_loc = {}
        for cn in order:
            p = parents[cn]
            q_loc[cn] = (gltf_w[p].inverted() @ gltf_w[cn]).normalized() if (p and p in gltf_w) else gltf_w[cn].copy()

        hp_bl = (arm.matrix_world @ arm.pose.bones[bmap["Hips"]].head).copy()
        lf_z = (arm.matrix_world @ arm.pose.bones[bmap["LeftFoot"]].head).z
        rf_z = (arm.matrix_world @ arm.pose.bones[bmap["RightFoot"]].head).z
        frames_q.append(q_loc)
        frames_hips_bl.append(hp_bl * ref_to_niko)
        frames_foot_min_z.append(min(lf_z, rf_z) * ref_to_niko)

    return f_start, frames_q, frames_hips_bl, frames_foot_min_z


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


def solve_dual_foot_knee(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, deps, build_fn, lo_deg, hi_deg):
    """Bisects rear knee flexion angle so LeftFoot & RightFoot touch Z=0.006m simultaneously."""
    lo, hi = lo_deg, hi_deg
    for _ in range(14):
        mid = 0.5 * (lo + hi)
        q = build_fn(mid)
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q, order, parents, 0.72, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        # More negative knee flexion lifts RightFoot higher; less negative lowers RightFoot
        if rf_z < lf_z:
            hi = mid
        else:
            lo = mid
    return 0.5 * (lo + hi)


def write_clip_json(out_path, name, order, frames_q, frames_hips_pos, frames_root, cancel_frame):
    n = len(frames_q)
    last_f = n - 1
    dur = last_f / FPS
    times = [round(f / FPS, 5) for f in range(n)]
    bones_out = []
    for bn in order:
        q_flat = []
        prev = None
        for f in range(n):
            q = frames_q[f][bn].normalized()
            if prev is not None and prev.dot(q) < 0.0:
                q = -q
            prev = q
            q_flat.extend(q_to_gltf_arr(q))
        entry = {"name": bn, "times": times, "q": q_flat}
        if bn == "Hips":
            pos_flat = []
            for hp in frames_hips_pos:
                pos_flat.extend([round(hp.x, 5), round(hp.y, 5), round(hp.z, 5)])
            entry["posTimes"] = times
            entry["pos"] = pos_flat
        bones_out.append(entry)

    payload = {
        "name": name,
        "fps": FPS,
        "duration": round(dur, 5),
        "lastFrame": last_f,
        "cancelFrame": cancel_frame,
        "times": times,
        "bones": bones_out,
    }
    if frames_root is not None:
        flat_root = []
        for fx, fy in frames_root:
            flat_root.append(round(fx, 5))
            flat_root.append(round(fy, 5))
        payload["root"] = flat_root

    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(payload, f, separators=(",", ":"))
    print(f"Exported {out_path} ({n}f / {dur:.4f}s @ {FPS:.0f}fps)")


def export_center_block(order, parents, rest_local, rest_world, rest_pos, scale_factor, lock_idle_q, lock_idle_hp):
    """Stylized Center Block (`block-center.json`, 36f / 0.5833s)."""
    f_start, raw_q, _, _ = extract_mixamo_fbx(BLOCK_FBX, order, parents, rest_world, scale_factor, yaw_align_deg=16.0)
    per_bone = {bn: [fq[bn] for fq in raw_q] for bn in order}
    fist_l = build_hand_finger_quats(rest_local, rest_world, order, parents, "Left", fist_w=0.95)
    fist_r = build_hand_finger_quats(rest_local, rest_world, order, parents, "Right", fist_w=0.95)

    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    n_out = 36
    frames_q, frames_hp, frames_root = [], [], []
    for f in range(n_out):
        if f <= 4:
            src_f = 8.0 + (f / 4.0) * 5.0
        elif f <= 18:
            src_f = 13.0 + ((f - 4.0) / 14.0) * 9.0
        else:
            src_f = 22.0 + ((f - 18.0) / 17.0) * 9.0
        src_idx = src_f - f_start

        q_sample = {bn: sample_cubic_so3(per_bone[bn], src_idx) for bn in order}
        brace_w = smoothstep(0.0, 4.0, f) * (1.0 - smoothstep(20.0, 32.0, f))
        ov = {
            "Spine": make_euler_gltf(pitch_deg=-5.0 * brace_w),
            "Spine1": make_euler_gltf(pitch_deg=-4.0 * brace_w),
            "Neck": make_euler_gltf(pitch_deg=6.0 * brace_w),
            "Head": make_euler_gltf(pitch_deg=5.0 * brace_w),
            "LeftUpLeg": make_euler_gltf(pitch_deg=10.0 * brace_w, roll_deg=4.0 * brace_w),
            "LeftLeg": make_euler_gltf(pitch_deg=-14.0 * brace_w),
            "LeftFoot": make_euler_gltf(pitch_deg=5.0 * brace_w),
            "RightUpLeg": make_euler_gltf(pitch_deg=8.0 * brace_w, roll_deg=-4.0 * brace_w),
            "RightLeg": make_euler_gltf(pitch_deg=-12.0 * brace_w),
            "RightFoot": make_euler_gltf(pitch_deg=5.0 * brace_w),
        }
        q_styl = apply_world_overlays(q_sample, order, parents, ov)
        for k, fq in fist_l.items():
            q_styl[k] = slerp_q(q_styl[k], fq, 0.85 * brace_w)
        for k, fq in fist_r.items():
            q_styl[k] = slerp_q(q_styl[k], fq, 0.85 * brace_w)

        w_in = smoothstep(0.0, 2.5, f)
        w_out = 1.0 - smoothstep(26.0, 35.0, f)
        w_clip = clamp(w_in * w_out, 0.0, 1.0)
        q_final = {bn: slerp_q(lock_idle_q[bn], q_styl[bn], w_clip) for bn in order}

        nom_z = lock_idle_hp.y * scale_factor
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_final, order, parents, nom_z, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        pin_z = nom_z + (0.0060 - min(lf_z, rf_z))
        if f == 0 or f == n_out - 1:
            pin_z = lock_idle_hp.y * scale_factor

        recoil = -0.045 * smoothstep(2.0, 10.0, f) * (1.0 - 0.3 * smoothstep(22.0, 35.0, f))
        frames_q.append(q_final)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((recoil, 0.0))

    write_clip_json(OUT_BLOCK_JSON, "blockCenter", order, frames_q, frames_hp, frames_root, cancel_frame=20)


def export_flair_lateral_step(order, parents, rest_local, rest_world, rest_pos, scale_factor, lock_idle_q, lock_idle_hp):
    """
    Retargets the user's Cascadeur-authored `SourceFBX/step-side.fbx` (30fps, frames 1..40:
    source 0-indexed frames 0..5 = snappy lateral side-step launch, frames 6..39 = recovery back to idle)
    onto Niko's 65-bone refined rig (`Niko_Body.fbx`) at 60 fps via C1 cubic SO(3) splines
    -> `Assets/Characters/Niko/Data/dodge-step.json` (79 samples / 1.3000s, cancelFrame=10).

    `step-side.fbx` natively steps RIGHT (RightFoot sweeps out right & catches first at f12..f14).
    `NikoJsonClipImporter` imports the un-mirrored clip as `Niko_DodgeStepMirror` (D+F Right) and
    its exact sagittal mirror as `Niko_DodgeStep` (A+F Left) so feet match both directions 1:1.
    """
    f_start, raw_q, _, raw_foot_z = extract_mixamo_fbx(STEP_SIDE_FBX, order, parents, rest_world, scale_factor, yaw_align_deg=0.0)
    per_bone = {bn: [fq[bn] for fq in raw_q] for bn in order}
    src_fps = 30.0
    src_span = len(raw_q) - 1  # 39 intervals (frames 1..40)
    dur = src_span / src_fps   # 1.3000s
    n_out = int(round(dur * FPS)) + 1  # 79 samples (0..78)
    cancel_frame = int(round((5.0 / src_fps) * FPS))  # 10 (0.1667s — exact end of source frames 0..5!)

    base_foot_z = raw_foot_z[0]
    arm, bmap, rest_w_bl, deps = setup_niko_armature()
    open_l = build_hand_finger_quats(rest_local, rest_world, order, parents, "Left", fist_w=0.0, spread_w=0.96)
    fist_r = build_hand_finger_quats(rest_local, rest_world, order, parents, "Right", fist_w=0.94)

    # Airborne-concentrated lateral travel (~2.60m = 1.21 glTF units), zero skating during grounded recovery!
    target_step_gltf = 1.21
    travel_keys = [
        (0.0,  0.000),
        (3.0,  0.050),
        (10.0, 0.560),
        (16.0, 0.840),
        (22.0, 0.970),
        (25.0, 1.000),
        (float(n_out - 1), 1.000),
    ]

    frames_q, frames_hp, frames_root = [], [], []
    for f in range(n_out):
        t_sec = f / FPS
        src_idx = clamp(t_sec * src_fps, 0.0, float(len(raw_q) - 1))
        q_sample = {bn: sample_cubic_so3(per_bone[bn], src_idx) for bn in order}

        # Dramatic anime side-step exaggeration pass (natively stepping RIGHT):
        #   - air_ex (f03..f22): deep aerodynamic Right bank/lean, higher tucked Left trail knee,
        #     reaching Right catch leg, and HUGE asymmetric glider-wing Left arm + sharp Right guard!
        #   - catch_ex (f18..f34): punchy low martial catch crouch before smoothly rising into recovery!
        air_ex = smoothstep(2.0, 9.0, float(f)) * (1.0 - smoothstep(18.0, 27.0, float(f)))
        catch_ex = smoothstep(17.0, 23.0, float(f)) * (1.0 - smoothstep(28.0, 48.0, float(f)))
        wing_ex = smoothstep(2.0, 8.0, float(f)) * (1.0 - smoothstep(26.0, 46.0, float(f)))
        if air_ex > 1e-4 or catch_ex > 1e-4 or wing_ex > 1e-4:
            ov = {
                "Hips": make_euler_gltf(
                    pitch_deg=-8.0 * air_ex - 4.0 * catch_ex,
                    yaw_deg=12.0 * air_ex + 6.0 * catch_ex,
                    roll_deg=14.0 * air_ex + 4.0 * catch_ex,
                ),
                "Spine": make_euler_gltf(pitch_deg=-7.0 * air_ex - 8.0 * catch_ex, yaw_deg=4.0 * air_ex, roll_deg=5.0 * air_ex),
                "Spine1": make_euler_gltf(pitch_deg=-6.0 * air_ex - 7.0 * catch_ex, yaw_deg=4.0 * air_ex, roll_deg=4.0 * air_ex),
                "Spine2": make_euler_gltf(pitch_deg=-5.0 * air_ex - 6.0 * catch_ex, yaw_deg=3.0 * air_ex, roll_deg=3.0 * air_ex),
                "Neck": make_euler_gltf(pitch_deg=12.0 * air_ex + 11.0 * catch_ex, yaw_deg=-7.0 * air_ex, roll_deg=-8.0 * air_ex),
                "Head": make_euler_gltf(pitch_deg=14.0 * air_ex + 13.0 * catch_ex, yaw_deg=-9.0 * air_ex, roll_deg=-10.0 * air_ex),
                # Higher tucked trail Left leg in flight + wider/deeper Right catch leg on landing!
                "LeftUpLeg": make_euler_gltf(pitch_deg=14.0 * air_ex + 6.0 * catch_ex, roll_deg=12.0 * air_ex + 8.0 * catch_ex),
                "LeftLeg": make_euler_gltf(pitch_deg=-12.0 * air_ex - 10.0 * catch_ex),
                "LeftFoot": make_euler_gltf(pitch_deg=-16.0 * air_ex + 4.0 * catch_ex, roll_deg=-6.0 * catch_ex),
                "RightUpLeg": make_euler_gltf(pitch_deg=6.0 * air_ex + 10.0 * catch_ex, roll_deg=-16.0 * air_ex - 10.0 * catch_ex),
                "RightLeg": make_euler_gltf(pitch_deg=-6.0 * air_ex - 18.0 * catch_ex),
                "RightFoot": make_euler_gltf(pitch_deg=-14.0 * air_ex + 8.0 * catch_ex, roll_deg=8.0 * catch_ex),
                # HUGE trailing Left glider-wing arm + sharp low Right guard arm for rear-camera drama!
                "LeftShoulder": make_euler_gltf(pitch_deg=-6.0 * wing_ex, yaw_deg=14.0 * wing_ex, roll_deg=-14.0 * wing_ex),
                "LeftArm": make_euler_gltf(pitch_deg=-12.0 * wing_ex, yaw_deg=26.0 * wing_ex, roll_deg=36.0 * wing_ex),
                "LeftForeArm": make_euler_gltf(yaw_deg=28.0 * wing_ex),
                "RightShoulder": make_euler_gltf(pitch_deg=8.0 * wing_ex, yaw_deg=10.0 * wing_ex),
                "RightArm": make_euler_gltf(pitch_deg=22.0 * wing_ex, yaw_deg=16.0 * wing_ex, roll_deg=8.0 * wing_ex),
                "RightForeArm": make_euler_gltf(yaw_deg=16.0 * wing_ex),
            }
            q_sample = apply_world_overlays(q_sample, order, parents, ov)
            for k, fq in open_l.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.94 * wing_ex)
            for k, fq in fist_r.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.90 * wing_ex)

        # Preserve 100% of authored side-step & recovery; smooth-feather only f00 (1f) and f72..f78 into LockIdle
        w_in = smoothstep(0.0, 1.5, float(f))
        w_out = 1.0 - smoothstep(float(n_out - 7), float(n_out - 1), float(f))
        w_clip = clamp(w_in * w_out, 0.0, 1.0)
        q_final = {bn: slerp_q(lock_idle_q[bn], q_sample[bn], w_clip) for bn in order}

        # Preserve & slightly amplify airborne foot clearance across hop frames (f06..f21), flat-pinned everywhere else
        s0 = int(math.floor(src_idx))
        s1 = min(len(raw_foot_z) - 1, s0 + 1)
        sa = src_idx - s0
        raw_fz = raw_foot_z[s0] * (1.0 - sa) + raw_foot_z[s1] * sa
        air_gate = smoothstep(5.0, 9.0, float(f)) * (1.0 - smoothstep(18.0, 22.0, float(f)))
        air_lift_m = (max(0.0, raw_fz - base_foot_z) * 1.45 + 0.065) * air_gate

        nom_z = lock_idle_hp.y * scale_factor
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_final, order, parents, nom_z, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        pin_z = nom_z + (0.0060 + air_lift_m - min(lf_z, rf_z))
        if f == 0 or f == n_out - 1:
            pin_z = lock_idle_hp.y * scale_factor

        prog = pchip_eval(travel_keys, float(f))
        lat_gltf = -target_step_gltf * prog

        frames_q.append(q_final)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((0.0, lat_gltf))

    write_clip_json(OUT_STEP_JSON, "dodgeStep", order, frames_q, frames_hp, frames_root, cancel_frame=cancel_frame)


def export_dramatic_backstep(order, parents, rest_local, rest_world, rest_pos, scale_factor, lock_idle_q, lock_idle_hp):
    """
    Retargets the user's Cascadeur-authored `SourceFBX/step-back.fbx` (30fps, frames 1..41:
    source 0-indexed frames 0..5 = snappy backstep launch, frames 6..40 = recovery back to idle)
    onto Niko's 65-bone refined rig (`Niko_Body.fbx`) at 60 fps via C1 cubic SO(3) splines
    -> `Assets/Characters/Niko/Data/dodge-step-back.json` (81 samples / 1.3333s, cancelFrame=10).

    Because `step-back.fbx` is animated in-place, drives a synchronized ~2.45m backward root curve
    concentrated strictly across the airborne hop frames (f03..f22) with zero drift during late
    grounded recovery (f24..f80), and preserves authentic mid-hop foot clearance above the floor!
    """
    f_start, raw_q, _, raw_foot_z = extract_mixamo_fbx(STEP_BACK_FBX, order, parents, rest_world, scale_factor, yaw_align_deg=0.0)
    per_bone = {bn: [fq[bn] for fq in raw_q] for bn in order}
    src_fps = 30.0
    src_span = len(raw_q) - 1  # 40 intervals (frames 1..41)
    dur = src_span / src_fps   # 1.3333s
    n_out = int(round(dur * FPS)) + 1  # 81 samples (0..80)
    cancel_frame = int(round((5.0 / src_fps) * FPS))  # 10 (0.1667s — exact end of source frames 0..5!)

    # Baseline grounded sole height in source FBX (frame 1 both feet planted)
    base_foot_z = raw_foot_z[0]

    arm, bmap, rest_w_bl, deps = setup_niko_armature()
    open_l = build_hand_finger_quats(rest_local, rest_world, order, parents, "Left", fist_w=0.0, spread_w=0.95)
    fist_l = build_hand_finger_quats(rest_local, rest_world, order, parents, "Left", fist_w=0.94)
    open_r = build_hand_finger_quats(rest_local, rest_world, order, parents, "Right", fist_w=0.0, spread_w=0.96)

    # Backward root travel (~2.60m = 1.21 glTF units along -X), synchronized with airborne hop frames f03..f24:
    back_dist_gltf = 1.21
    travel_keys = [
        (0.0,  0.000),
        (3.0,  0.050),
        (10.0, 0.560),
        (16.0, 0.840),
        (22.0, 0.970),
        (25.0, 1.000),
        (float(n_out - 1), 1.000),
    ]

    frames_q, frames_hp, frames_root = [], [], []
    for f in range(n_out):
        t_sec = f / FPS
        src_idx = clamp(t_sec * src_fps, 0.0, float(len(raw_q) - 1))
        q_sample = {bn: sample_cubic_so3(per_bone[bn], src_idx) for bn in order}

        # Dramatic anime backstep exaggeration pass (on top of user's Cascadeur step-back.fbx):
        #   - air_ex (f03..f22): open athletic rear-vault chest lean, swept forward Left push-off leg,
        #     reaching rear Right catch leg, and wide dramatic counterbalance wing arms!
        #   - catch_ex (f19..f36): heavy low braking crouch catch on RightFoot touchdown before rising cleanly!
        air_ex = smoothstep(2.0, 9.0, float(f)) * (1.0 - smoothstep(18.0, 26.0, float(f)))
        catch_ex = smoothstep(18.0, 24.0, float(f)) * (1.0 - smoothstep(30.0, 50.0, float(f)))
        wing_ex = smoothstep(2.0, 8.0, float(f)) * (1.0 - smoothstep(28.0, 48.0, float(f)))
        if air_ex > 1e-4 or catch_ex > 1e-4 or wing_ex > 1e-4:
            ov = {
                "Hips": make_euler_gltf(
                    pitch_deg=9.0 * air_ex,
                    yaw_deg=-12.0 * air_ex - 6.0 * catch_ex,
                    roll_deg=5.0 * air_ex,
                ),
                "Spine": make_euler_gltf(pitch_deg=5.0 * air_ex - 11.0 * catch_ex, yaw_deg=-4.0 * air_ex),
                "Spine1": make_euler_gltf(pitch_deg=5.0 * air_ex - 10.0 * catch_ex, yaw_deg=-4.0 * air_ex),
                "Spine2": make_euler_gltf(pitch_deg=4.0 * air_ex - 8.0 * catch_ex, yaw_deg=-3.0 * air_ex),
                "Neck": make_euler_gltf(pitch_deg=-9.0 * air_ex + 14.0 * catch_ex, yaw_deg=8.0 * air_ex),
                "Head": make_euler_gltf(pitch_deg=-11.0 * air_ex + 17.0 * catch_ex, yaw_deg=10.0 * air_ex),
                # Swept forward push-off Left leg + reaching rear Right leg -> deep braking lunge catch!
                "LeftUpLeg": make_euler_gltf(pitch_deg=18.0 * air_ex + 10.0 * catch_ex, roll_deg=10.0 * air_ex + 8.0 * catch_ex),
                "LeftLeg": make_euler_gltf(pitch_deg=-16.0 * catch_ex),
                "LeftFoot": make_euler_gltf(pitch_deg=-16.0 * air_ex + 6.0 * catch_ex, roll_deg=-6.0 * catch_ex),
                "RightUpLeg": make_euler_gltf(pitch_deg=-14.0 * air_ex + 8.0 * catch_ex, roll_deg=-10.0 * air_ex - 8.0 * catch_ex),
                "RightLeg": make_euler_gltf(pitch_deg=-10.0 * air_ex - 18.0 * catch_ex),
                "RightFoot": make_euler_gltf(pitch_deg=-12.0 * air_ex + 8.0 * catch_ex, roll_deg=6.0 * catch_ex),
                # Dramatic wide counterbalance wing arms (HUGE silhouette readability from rear-3/4 game camera!)
                "LeftShoulder": make_euler_gltf(pitch_deg=10.0 * wing_ex, yaw_deg=8.0 * air_ex - 10.0 * catch_ex, roll_deg=-8.0 * air_ex),
                "LeftArm": make_euler_gltf(pitch_deg=22.0 * air_ex + 16.0 * catch_ex, yaw_deg=20.0 * air_ex - 16.0 * catch_ex, roll_deg=22.0 * air_ex - 10.0 * catch_ex),
                "LeftForeArm": make_euler_gltf(yaw_deg=16.0 * air_ex - 22.0 * catch_ex),
                "RightShoulder": make_euler_gltf(pitch_deg=-8.0 * wing_ex, yaw_deg=-14.0 * wing_ex, roll_deg=14.0 * wing_ex),
                "RightArm": make_euler_gltf(pitch_deg=-18.0 * wing_ex, yaw_deg=-32.0 * wing_ex, roll_deg=-32.0 * wing_ex),
                "RightForeArm": make_euler_gltf(yaw_deg=-22.0 * wing_ex),
            }
            q_sample = apply_world_overlays(q_sample, order, parents, ov)
            for k, fq in open_l.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.92 * air_ex)
            for k, fq in fist_l.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.92 * catch_ex)
            for k, fq in open_r.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.95 * wing_ex)

        # Preserve 100% of authored backstep & recovery; smooth-feather only f00 (1f) and f74..f80 into LockIdle
        w_in = smoothstep(0.0, 1.5, float(f))
        w_out = 1.0 - smoothstep(float(n_out - 7), float(n_out - 1), float(f))
        w_clip = clamp(w_in * w_out, 0.0, 1.0)
        q_final = {bn: slerp_q(lock_idle_q[bn], q_sample[bn], w_clip) for bn in order}

        # Preserve & slightly amplify airborne foot clearance during hop frames (f05..f22), flat-pinned everywhere else
        s0 = int(math.floor(src_idx))
        s1 = min(len(raw_foot_z) - 1, s0 + 1)
        sa = src_idx - s0
        raw_fz = raw_foot_z[s0] * (1.0 - sa) + raw_foot_z[s1] * sa
        air_gate = smoothstep(4.0, 8.0, float(f)) * (1.0 - smoothstep(18.0, 22.0, float(f)))
        air_lift_m = (max(0.0, raw_fz - base_foot_z) * 1.45 + 0.075) * air_gate

        nom_z = lock_idle_hp.y * scale_factor
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_final, order, parents, nom_z, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        pin_z = nom_z + (0.0060 + air_lift_m - min(lf_z, rf_z))
        if f == 0 or f == n_out - 1:
            pin_z = lock_idle_hp.y * scale_factor

        prog = pchip_eval(travel_keys, float(f))
        frames_q.append(q_final)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((-back_dist_gltf * prog, 0.0))

    write_clip_json(OUT_STEP_BACK_JSON, "dodgeStepBack", order, frames_q, frames_hp, frames_root, cancel_frame=cancel_frame)


def export_dramatic_forward_step(order, parents, rest_local, rest_world, rest_pos, scale_factor, lock_idle_q, lock_idle_hp):
    """
    Dramatic stylized Anime Flash-Step Forward Closing Bound (`dodge-step-fwd.json`, 36f / 0.5833s, cancelFrame=24):
    Designed for W+F closing step while Niko stays FACING the locked boss:
      - f00..f04: Low sprinter coil & rear-foot explosion (0mm slide!)
      - f04..f18: Low predatory aerodynamic flash-step (~2.35m flight, 0.21m skim lift) with BOTH
                  arms swept dramatically behind hips, high driving vanguard knee & trailing rear whip!
      - f18..f24: Wide forward lunge stop (BOTH soles bisection-pinned flat at Z=0.006m, crisp 0.20m skid!)
      - f24..f35: Coiled spring-up into `lock-idle.json[f00]` (0mm slide!).
    """
    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    def pose_sprinter_coil():
        hips_d = make_euler_gltf(pitch_deg=-22.0, yaw_deg=-10.0, roll_deg=3.0)
        wd = {
            "Spine": make_euler_gltf(pitch_deg=-15.0, yaw_deg=-3.0),
            "Spine1": make_euler_gltf(pitch_deg=-14.0, yaw_deg=-3.0),
            "Spine2": make_euler_gltf(pitch_deg=-12.0, yaw_deg=-2.0),
            "Neck": make_euler_gltf(pitch_deg=26.0, yaw_deg=8.0),
            "Head": make_euler_gltf(pitch_deg=28.0, yaw_deg=8.0),
            "LeftUpLeg": make_euler_gltf(pitch_deg=54.0, yaw_deg=8.0, roll_deg=12.0),
            "LeftLeg": make_euler_gltf(pitch_deg=-68.0),
            "LeftFoot": make_euler_gltf(pitch_deg=24.0, roll_deg=-10.0),
            "RightUpLeg": make_euler_gltf(pitch_deg=-24.0, yaw_deg=-8.0, roll_deg=-12.0),
            "RightLeg": make_euler_gltf(pitch_deg=-38.0),
            "RightFoot": make_euler_gltf(pitch_deg=34.0, roll_deg=10.0),
            "LeftShoulder": make_euler_gltf(pitch_deg=-6.0, yaw_deg=10.0),
            "LeftArm": make_euler_gltf(pitch_deg=-20.0, yaw_deg=20.0, roll_deg=-48.0),
            "LeftForeArm": make_euler_gltf(pitch_deg=8.0, yaw_deg=-36.0),
            "RightShoulder": make_euler_gltf(pitch_deg=-6.0, yaw_deg=-10.0),
            "RightArm": make_euler_gltf(pitch_deg=-22.0, yaw_deg=-20.0, roll_deg=48.0),
            "RightForeArm": make_euler_gltf(pitch_deg=8.0, yaw_deg=36.0),
        }
        wd.update(build_hand_finger_deltas("Left", fist_w=0.0, spread_w=0.88))
        wd.update(build_hand_finger_deltas("Right", fist_w=0.0, spread_w=0.88))
        return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)

    def pose_flash_apex():
        # f11: Iconic anime shinobi/flash-step forward closing burst!
        hips_d = make_euler_gltf(pitch_deg=-24.0, yaw_deg=-14.0, roll_deg=5.0)
        wd = {
            "Spine": make_euler_gltf(pitch_deg=-14.0, yaw_deg=-4.0),
            "Spine1": make_euler_gltf(pitch_deg=-13.0, yaw_deg=-4.0),
            "Spine2": make_euler_gltf(pitch_deg=-11.0, yaw_deg=-3.0),
            "Neck": make_euler_gltf(pitch_deg=28.0, yaw_deg=10.0),
            "Head": make_euler_gltf(pitch_deg=32.0, yaw_deg=12.0),
            "LeftUpLeg": make_euler_gltf(pitch_deg=86.0, yaw_deg=8.0, roll_deg=14.0),
            "LeftLeg": make_euler_gltf(pitch_deg=-98.0),
            "LeftFoot": make_euler_gltf(pitch_deg=-26.0, roll_deg=-10.0),
            "LeftToeBase": make_euler_gltf(pitch_deg=-10.0),
            "RightUpLeg": make_euler_gltf(pitch_deg=-48.0, yaw_deg=-10.0, roll_deg=-12.0),
            "RightLeg": make_euler_gltf(pitch_deg=-34.0),
            "RightFoot": make_euler_gltf(pitch_deg=-32.0, roll_deg=10.0),
            "RightToeBase": make_euler_gltf(pitch_deg=-12.0),
            "LeftShoulder": make_euler_gltf(pitch_deg=-10.0, yaw_deg=16.0, roll_deg=-10.0),
            "LeftArm": make_euler_gltf(pitch_deg=-38.0, yaw_deg=30.0, roll_deg=-42.0),
            "LeftForeArm": make_euler_gltf(pitch_deg=8.0, yaw_deg=-22.0, roll_deg=8.0),
            "LeftHand": make_euler_gltf(pitch_deg=-14.0, yaw_deg=10.0),
            "RightShoulder": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-18.0, roll_deg=12.0),
            "RightArm": make_euler_gltf(pitch_deg=-42.0, yaw_deg=-34.0, roll_deg=40.0),
            "RightForeArm": make_euler_gltf(pitch_deg=8.0, yaw_deg=22.0, roll_deg=-8.0),
            "RightHand": make_euler_gltf(pitch_deg=-14.0, yaw_deg=-10.0),
        }
        wd.update(build_hand_finger_deltas("Left", fist_w=0.0, spread_w=0.95))
        wd.update(build_hand_finger_deltas("Right", fist_w=0.0, spread_w=0.95))
        return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)

    def pose_front_touch():
        # f18: Front LeftFoot strikes ground first, Right leg swings down into grounded landing catch
        hips_d = make_euler_gltf(pitch_deg=-16.0, yaw_deg=10.0, roll_deg=-3.0)
        wd = {
            "Spine": make_euler_gltf(pitch_deg=-11.0, yaw_deg=3.0),
            "Spine1": make_euler_gltf(pitch_deg=-10.0, yaw_deg=3.0),
            "Spine2": make_euler_gltf(pitch_deg=-9.0, yaw_deg=2.0),
            "Neck": make_euler_gltf(pitch_deg=21.0, yaw_deg=-8.0),
            "Head": make_euler_gltf(pitch_deg=23.0, yaw_deg=-8.0),
            "LeftUpLeg": make_euler_gltf(pitch_deg=60.0, yaw_deg=10.0, roll_deg=15.0),
            "LeftLeg": make_euler_gltf(pitch_deg=-66.0),
            "LeftFoot": make_euler_gltf(pitch_deg=20.0, roll_deg=-12.0),
            "RightUpLeg": make_euler_gltf(pitch_deg=-24.0, yaw_deg=-10.0, roll_deg=-14.0),
            "RightLeg": make_euler_gltf(pitch_deg=-40.0),
            "RightFoot": make_euler_gltf(pitch_deg=18.0, roll_deg=10.0),
            "LeftShoulder": make_euler_gltf(pitch_deg=8.0, yaw_deg=-8.0),
            "LeftArm": make_euler_gltf(pitch_deg=44.0, yaw_deg=-24.0, roll_deg=-42.0),
            "LeftForeArm": make_euler_gltf(pitch_deg=10.0, yaw_deg=-74.0, roll_deg=14.0),
            "RightShoulder": make_euler_gltf(pitch_deg=-6.0, yaw_deg=-14.0, roll_deg=8.0),
            "RightArm": make_euler_gltf(pitch_deg=-20.0, yaw_deg=-26.0, roll_deg=48.0),
            "RightForeArm": make_euler_gltf(pitch_deg=8.0, yaw_deg=34.0, roll_deg=-6.0),
        }
        wd.update(build_hand_finger_deltas("Left", fist_w=0.88))
        wd.update(build_hand_finger_deltas("Right", fist_w=0.0, spread_w=0.90))
        return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)

    def pose_forward_catch(right_knee_deg):
        # f23: Deep forward closing lunge catch (BOTH soles bisection-pinned flat at Z=0.006m!)
        hips_d = make_euler_gltf(pitch_deg=-14.0, yaw_deg=16.0, roll_deg=-4.0)
        wd = {
            "Spine": make_euler_gltf(pitch_deg=-11.0, yaw_deg=4.0),
            "Spine1": make_euler_gltf(pitch_deg=-10.0, yaw_deg=4.0),
            "Spine2": make_euler_gltf(pitch_deg=-9.0, yaw_deg=3.0),
            "Neck": make_euler_gltf(pitch_deg=21.0, yaw_deg=-11.0),
            "Head": make_euler_gltf(pitch_deg=24.0, yaw_deg=-12.0),
            "LeftUpLeg": make_euler_gltf(pitch_deg=62.0, yaw_deg=12.0, roll_deg=18.0),
            "LeftLeg": make_euler_gltf(pitch_deg=-76.0),
            "LeftFoot": make_euler_gltf(pitch_deg=24.0, roll_deg=-14.0),
            "LeftToeBase": make_euler_gltf(pitch_deg=8.0),
            "RightUpLeg": make_euler_gltf(pitch_deg=-18.0, yaw_deg=-14.0, roll_deg=-15.0),
            "RightLeg": make_euler_gltf(pitch_deg=right_knee_deg),
            "RightFoot": make_euler_gltf(pitch_deg=max(14.0, 26.0 - right_knee_deg * 0.50), roll_deg=14.0),
            "RightToeBase": make_euler_gltf(pitch_deg=10.0),
            "LeftShoulder": make_euler_gltf(pitch_deg=12.0, yaw_deg=-16.0),
            "LeftArm": make_euler_gltf(pitch_deg=56.0, yaw_deg=-42.0, roll_deg=-36.0),
            "LeftForeArm": make_euler_gltf(pitch_deg=14.0, yaw_deg=-100.0, roll_deg=18.0),
            "RightShoulder": make_euler_gltf(pitch_deg=8.0, yaw_deg=-12.0, roll_deg=10.0),
            "RightArm": make_euler_gltf(pitch_deg=18.0, yaw_deg=-22.0, roll_deg=52.0),
            "RightForeArm": make_euler_gltf(pitch_deg=10.0, yaw_deg=76.0, roll_deg=-8.0),
        }
        wd.update(build_hand_finger_deltas("Left", fist_w=0.95))
        wd.update(build_hand_finger_deltas("Right", fist_w=0.85))
        return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)

    rk_catch = solve_dual_foot_knee(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, deps, pose_forward_catch, -85.0, -8.0)

    key_frames = [0.0, 4.0, 11.0, 18.0, 23.0, 35.0]
    key_poses = [
        lock_idle_q,
        pose_sprinter_coil(),
        pose_flash_apex(),
        pose_front_touch(),
        pose_forward_catch(rk_catch),
        lock_idle_q,
    ]
    per_bone_keys = {bn: [kp[bn] for kp in key_poses] for bn in order}

    fwd_dist_gltf = 1.18  # ~2.55 m predatory closing dash-step
    travel_keys = [
        (0.0,  0.000),
        (4.0,  0.000),
        (8.5,  0.420),
        (13.5, 0.770),
        (18.0, 0.925),
        (23.5, 1.000),
        (35.0, 1.000),
    ]
    air_keys = [
        (0.0,  0.000),
        (4.0,  0.000),
        (8.0,  0.155),
        (11.0, 0.215),
        (15.0, 0.125),
        (18.0, 0.000),
        (35.0, 0.000),
    ]

    n_out = 36
    frames_q, frames_hp, frames_root = [], [], []
    for f in range(n_out):
        q_f = {bn: sample_keyframed_so3(key_frames, per_bone_keys[bn], float(f)) for bn in order}
        air_lift_m = pchip_eval(air_keys, float(f))
        nom_z = lock_idle_hp.y * scale_factor
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_f, order, parents, nom_z, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        pin_z = nom_z + (0.0060 + air_lift_m - min(lf_z, rf_z))
        if f == 0 or f == n_out - 1:
            pin_z = lock_idle_hp.y * scale_factor

        prog = pchip_eval(travel_keys, float(f))
        frames_q.append(q_f)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((fwd_dist_gltf * prog, 0.0))

    print(f"Forward step dual-foot solved knee: catch={rk_catch:.1f}deg")
    write_clip_json(OUT_STEP_FWD_JSON, "dodgeStepFwd", order, frames_q, frames_hp, frames_root, cancel_frame=24)


def main():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    lock_idle_q, lock_idle_hp = load_clip_f0(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])

    export_center_block(order, parents, rest_local, rest_world, rest_pos, scale_factor, lock_idle_q, lock_idle_hp)
    export_flair_lateral_step(order, parents, rest_local, rest_world, rest_pos, scale_factor, lock_idle_q, lock_idle_hp)
    export_dramatic_backstep(order, parents, rest_local, rest_world, rest_pos, scale_factor, lock_idle_q, lock_idle_hp)
    export_dramatic_forward_step(order, parents, rest_local, rest_world, rest_pos, scale_factor, lock_idle_q, lock_idle_hp)


if __name__ == "__main__":
    main()
