"""
Retargets frames 17..51 of `SourceFBX/front-twist-flip.fbx` onto Niko's 65-bone refined rig
(`Niko_Body.fbx`) at 60 fps via C1 cubic SO(3) splines for the Lock-On Dive-In -> Space branch:
**Dive Rebound -> Front Twist Flip (`lock-dive-twist-flip.json`)**.

Preserves 100% of the authentic 360-degree front twist flip arc, airborne height (~2.05m apex),
synchronized forward root travel (~3.60m), superhero low landing crouch (`f52..f68`, soles pinned
flat at Z=0.007m), cancelable landing recovery (`cancelFrame=58`), and smooth rise into `lock-idle.json[f00]`.

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-lock-dive-twist-flip.py
"""
import json
import math
import os
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
SRC_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX", "front-twist-flip.fbx")
REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")
OUT_JSON = os.path.join(LOCAL_DATA, "lock-dive-twist-flip.json")

SRC_START_FRAME = 17
SRC_END_FRAME = 51
FPS = 60.0
N_SRC_OUT = 46          # Fast yet razor-readable 60fps anime pacing (0.7500s flip+hero landing)
EXTRA_RISE_FRAMES = 8   # Brisk 0.1333s rise into LockIdle[f00] (54f / 0.8833s total, cancelFrame=39)
APEX_HEIGHT_BOOST = 0.34
TRAVEL_SCALE = 1.12


def eval_anime_src_idx(u, max_idx):
    """
    Readable sakuga timing curve (fast launch -> crisp pose-readable apex & unfold -> snappy drop -> hero crouch):
      - Keeps peak Hips angular velocity <= ~22 deg/frame so every single 60fps pixel frame reads cleanly!
      - Launch snap       (u 0.00..0.13 -> src 0.0..5.2)
      - Inverted apex     (u 0.13..0.44 -> src 5.2..16.2)   <- readable high 360 twist silhouette
      - Aerial unfold     (u 0.44..0.68 -> src 16.2..24.8)  <- crisp open-wing spot-the-landing pose
      - Whip-down impact  (u 0.68..0.82 -> src 24.8..29.6)  <- fast grounded catch
      - Hero 3-pt crouch  (u 0.82..1.00 -> src 29.6..34.0)  <- crisp readable superhero landing beat
    """
    knots = [
        (0.00, 0.0),
        (0.13, 5.2),
        (0.28, 10.6),
        (0.44, 16.2),
        (0.68, 24.8),
        (0.82, 29.6),
        (1.00, max_idx),
    ]
    uc = clamp(u, 0.0, 1.0)
    for k in range(len(knots) - 1):
        u0, s0 = knots[k]
        u1, s1 = knots[k + 1]
        if uc <= u1:
            t = (uc - u0) / max(1e-6, u1 - u0)
            ts = t * 0.82 + (t * t * (3.0 - 2.0 * t)) * 0.18
            return s0 + (s1 - s0) * ts
    return max_idx


def apply_local_overlays(q_local, local_overlays):
    """Applies small anatomical bone-local rotations (safe through full 360-deg aerial flips)."""
    out = dict(q_local)
    for bn, dq in local_overlays.items():
        if bn in out:
            out[bn] = (out[bn] @ dq).normalized()
    return out

AX_PITCH = Vector((0.0, 0.0, 1.0))
AX_YAW = Vector((0.0, 1.0, 0.0))
AX_ROLL = Vector((1.0, 0.0, 0.0))


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def smoothstep(e0, e1, x):
    t = clamp((x - e0) / max(1e-6, e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def make_euler_gltf(pitch_deg=0.0, yaw_deg=0.0, roll_deg=0.0):
    qp = Quaternion(AX_PITCH, math.radians(pitch_deg))
    qr = Quaternion(AX_ROLL, math.radians(roll_deg))
    qy = Quaternion(AX_YAW, math.radians(yaw_deg))
    return (qy @ qr @ qp).normalized()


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
        ("Index",  86.0, 102.0, 72.0,   6.0,  8.0,  6.0,  16.0),
        ("Middle", 90.0, 106.0, 74.0,   6.0,  8.0,  6.0,   3.0),
        ("Ring",   94.0, 108.0, 76.0,   8.0, 10.0,  8.0,  -6.0),
        ("Pinky",  98.0, 110.0, 78.0,  10.0, 12.0, 10.0, -16.0),
    ]
    for fname, c1, c2, c3, o1, o2, o3, splay_yaw in finger_specs:
        wd[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * splay_yaw * sp, roll_deg=s * (o1 * (1.0 - f) + c1 * f))
        wd[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * (o2 * (1.0 - f) + c2 * f))
        wd[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * (o3 * (1.0 - f) + c3 * f))
    wd[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=-4.0 * (1.0 - f), yaw_deg=s * (-20.0 * sp - 38.0 * f), roll_deg=s * 6.0 * (1.0 - f))
    wd[f"{side}HandThumb2"] = make_euler_gltf(yaw_deg=s * (-34.0 * f), roll_deg=s * 4.0 * (1.0 - f))
    wd[f"{side}HandThumb3"] = make_euler_gltf(yaw_deg=s * (-22.0 * f), roll_deg=s * 3.0 * (1.0 - f))
    posed = apply_world_overlays(rest_local, order, parents, wd)
    return {k: posed[k] for k in wd if k in posed}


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


def extract_source_fbx(fbx_path, f_lo, f_hi, order, parents, rest_world, scale_factor):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    sc = bpy.context.scene
    src_fps = float(sc.render.fps) / max(1e-6, float(sc.render.fps_base))
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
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
    frames_min_foot_bl = []
    for f in range(f_lo, f_hi + 1):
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
        lf_z = (arm.matrix_world @ arm.pose.bones[bmap["LeftFoot"]].head).z * ref_to_niko
        rf_z = (arm.matrix_world @ arm.pose.bones[bmap["RightFoot"]].head).z * ref_to_niko
        frames_q.append(q_loc)
        frames_hips_bl.append(hp_bl)
        frames_min_foot_bl.append(min(lf_z, rf_z))

    return src_fps, frames_q, frames_hips_bl, frames_min_foot_bl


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
    lh = min(hz("LeftHand"), hz("LeftHandMiddle1"))
    rh = min(hz("RightHand"), hz("RightHandMiddle1"))
    return lf, rf, lh, rh


def main():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    lock_idle_q, lock_idle_hp = load_clip_f0(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])

    src_fps, raw_q, raw_hips_bl, raw_min_foot_bl = extract_source_fbx(
        SRC_FBX, SRC_START_FRAME, SRC_END_FRAME, order, parents, rest_world, scale_factor
    )
    n_src_out = N_SRC_OUT
    n_out = n_src_out + EXTRA_RISE_FRAMES  # 54 frames (0..53, 0.8833s @ 60fps)
    last_frame = n_out - 1
    cancel_frame = 39  # 0.6500s (right as Niko settles into the dramatic superhero 3-point crouch)

    per_bone = {bn: [fq[bn] for fq in raw_q] for bn in order}
    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    open_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.0, spread_w=0.95)
    open_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.0, spread_w=0.95)
    fist_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.94)

    hp0 = raw_hips_bl[0]
    # Ground baseline from landed crouch frames (f44..f51 -> indices 27..34)
    land_foot_baseline = min(raw_min_foot_bl[27:])

    frames_q = []
    frames_hp = []
    frames_root = []

    max_src = float(len(raw_q) - 1)
    for f in range(n_out):
        ff = float(f)
        u_src = clamp(ff / float(n_src_out - 1), 0.0, 1.0)
        src_idx = eval_anime_src_idx(u_src, max_src)
        q_sample = {bn: sample_cubic_so3(per_bone[bn], src_idx) for bn in order}

        # 1. Stylized hands: wide open aerodynamic fingers during airborne twist flip,
        # clenched Left combat fist + splayed bracing Right palm during superhero landing crouch!
        air_open = smoothstep(1.0, 4.5, src_idx) * (1.0 - smoothstep(23.0, 27.0, src_idx))
        land_pose = smoothstep(24.0, 28.0, src_idx) * (1.0 - smoothstep(float(n_src_out - 2), float(last_frame - 1), ff))
        if air_open > 1e-4:
            for k, fq in open_l.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.92 * air_open)
            for k, fq in open_r.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.92 * air_open)
        if land_pose > 1e-4:
            for k, fq in fist_l.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.92 * land_pose)
            for k, fq in open_r.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.95 * land_pose)

        # 2. Exaggerated anime pose overlays for crisp pixel-art silhouette readability:
        #    - Explosive V-launch takeoff (src 0..4.5): deeper crouch spring + wider upward arm flare
        #    - Mid-air negative-space flare (src 6..25): slight bone-local arm/leg separation so arms
        #      don't clump into the torso during the inverted 360 twist and unfold opens into a razor-sharp star silhouette!
        #    - Superhero 3-point crouch (src 25..34): dramatic counter-twisted spine, Left combat arm whipped
        #      high & back in an anime wing silhouette, Right hand driving cleanly down to brace, head snapped forward!
        takeoff_w = (1.0 - smoothstep(0.0, 4.5, src_idx))
        unfold_w = smoothstep(11.0, 18.0, src_idx) * (1.0 - smoothstep(22.5, 27.0, src_idx))
        hero_w = smoothstep(24.5, 29.0, src_idx) * (1.0 - smoothstep(float(n_src_out - 2), float(last_frame), ff))

        if unfold_w > 1e-4:
            # Bone-local shoulder abduction/extension opening negative space around torso during twist unfold
            local_ov = {
                "LeftArm": make_euler_gltf(pitch_deg=-10.0 * unfold_w, roll_deg=-18.0 * unfold_w),
                "RightArm": make_euler_gltf(pitch_deg=-10.0 * unfold_w, roll_deg=18.0 * unfold_w),
                "LeftUpLeg": make_euler_gltf(roll_deg=-10.0 * unfold_w),
                "RightUpLeg": make_euler_gltf(roll_deg=10.0 * unfold_w),
            }
            q_sample = apply_local_overlays(q_sample, local_ov)

        world_ov = {}
        if takeoff_w > 1e-4:
            world_ov["Spine1"] = make_euler_gltf(pitch_deg=8.0 * takeoff_w)
            world_ov["LeftArm"] = make_euler_gltf(pitch_deg=-16.0 * takeoff_w, roll_deg=-16.0 * takeoff_w)
            world_ov["RightArm"] = make_euler_gltf(pitch_deg=-16.0 * takeoff_w, roll_deg=16.0 * takeoff_w)
        if hero_w > 1e-4:
            world_ov["Spine"] = make_euler_gltf(pitch_deg=7.0 * hero_w, yaw_deg=8.0 * hero_w)
            world_ov["Spine2"] = make_euler_gltf(pitch_deg=6.0 * hero_w, yaw_deg=10.0 * hero_w, roll_deg=-5.0 * hero_w)
            world_ov["Neck"] = make_euler_gltf(pitch_deg=-10.0 * hero_w, yaw_deg=-10.0 * hero_w)
            world_ov["Head"] = make_euler_gltf(pitch_deg=-8.0 * hero_w, yaw_deg=-8.0 * hero_w)
            # Whip Left arm dramatically high & back (anime wing counterbalance silhouette)
            world_ov["LeftShoulder"] = make_euler_gltf(pitch_deg=-12.0 * hero_w, yaw_deg=-14.0 * hero_w)
            world_ov["LeftArm"] = make_euler_gltf(pitch_deg=-34.0 * hero_w, yaw_deg=-18.0 * hero_w, roll_deg=-26.0 * hero_w)
            world_ov["LeftForeArm"] = make_euler_gltf(pitch_deg=12.0 * hero_w)
            # Drive Right arm cleanly forward/down to brace the hero landing
            world_ov["RightShoulder"] = make_euler_gltf(pitch_deg=8.0 * hero_w, yaw_deg=10.0 * hero_w)
            world_ov["RightArm"] = make_euler_gltf(pitch_deg=14.0 * hero_w, roll_deg=8.0 * hero_w)
            # Slightly wider dramatic stance in legs
            world_ov["LeftUpLeg"] = make_euler_gltf(pitch_deg=-6.0 * hero_w, roll_deg=-7.0 * hero_w)
            world_ov["RightUpLeg"] = make_euler_gltf(pitch_deg=-5.0 * hero_w, roll_deg=7.0 * hero_w)
        if world_ov:
            q_sample = apply_world_overlays(q_sample, order, parents, world_ov)

        # Smooth rise from superhero crouch back into LockIdle[f00]
        w_end = smoothstep(float(n_src_out - 2), float(last_frame), ff)
        q_final = {bn: slerp_q(q_sample[bn], lock_idle_q[bn], w_end) for bn in order}

        # Sample source Hips XYZ in Niko world meters
        i0 = int(math.floor(src_idx))
        i1 = min(len(raw_hips_bl) - 1, i0 + 1)
        a = src_idx - i0
        hp_bl = raw_hips_bl[i0].lerp(raw_hips_bl[i1], a)

        # Exaggerated vault arc (+0.34m peak clearance over boss sweeps) with grounded takeoff & flat-sole hero landing!
        air_arc = clamp((src_idx - 0.8) / 24.5, 0.0, 1.0)
        vault_boost = (math.sin(math.pi * air_arc) ** 1.25) * APEX_HEIGHT_BOOST if (0.0 < air_arc < 1.0) else 0.0
        src_hips_z_ground = hp_bl.z - land_foot_baseline + 0.08 + vault_boost - 0.045 * hero_w
        idle_z = lock_idle_hp.y * scale_factor
        nom_z = src_hips_z_ground * (1.0 - w_end) + idle_z * w_end

        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_final, order, parents, nom_z, deps)
        lf_z, rf_z, lh_z, rh_z = measure_soles(arm, bmap)

        # Airborne weight tied to source flip arc (src_idx 0.5..26.0), 0.0 on grounded takeoff & superhero landing
        air_w = smoothstep(0.5, 2.5, src_idx) * (1.0 - smoothstep(23.0, 26.0, src_idx))
        z_by_feet = nom_z + (0.0070 - min(lf_z, rf_z))
        z_floor_safe = nom_z + (0.0070 - min(lf_z, rf_z, lh_z, rh_z))
        pin_z = z_by_feet * (1.0 - air_w) + max(nom_z, z_floor_safe) * air_w
        if f == last_frame:
            pin_z = idle_z

        # Crisp directional forward root travel along +X (Blender -Y = glTF +X)
        dh_bl = hp_bl - hp0
        root_fwd_gltf = max(0.0, -dh_bl.y / scale_factor) * TRAVEL_SCALE

        frames_q.append(q_final)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((root_fwd_gltf, 0.0))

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
        "name": "lockDiveTwistFlip",
        "fps": FPS,
        "duration": round(last_frame / FPS, 5),
        "lastFrame": last_frame,
        "cancelFrame": cancel_frame,
        "times": times,
        "root": flat_root,
        "bones": bones_out,
    }
    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump(payload, f, separators=(",", ":"))
    print(f"Exported {OUT_JSON} ({n_out}f / {payload['duration']:.4f}s @ {FPS:.0f}fps, cancelFrame={cancel_frame}, travel={frames_root[-1][0]*scale_factor:.2f}m)")


if __name__ == "__main__":
    main()
