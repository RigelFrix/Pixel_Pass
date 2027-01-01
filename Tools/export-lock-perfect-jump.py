"""
Retargets frames 9..65 of `SourceFBX/perfect-jump-backflip.fbx` (Backflip.fbx) onto Niko's 65-bone
refined rig (`Niko_Body.fbx`) at 60 fps for the Lock-On Neutral Perfect Dodge Jump (`lock-perfect-jump.json`).

Stylizes the standing backflip into an explosive, exaggerated, dramatic anime neutral evade:
- Snappy deep spring-coil anticipation (f00..f06) -> instant explosive vault off the floor
- Dramatic wide-chest backward arch takeoff with flared aerodynamic wing-arms (f06..f14)
- High heroic backflip apex (~2.35m hips / >1.25m lowest limb clearance over cube bullets & giant sweeps)
  with generous sakuga hang-time, staggered split-whip legs + pointed toes, wide swept open-hand arms,
  and slight 3/4 camera-facing depth twist so the inverted silhouette pops on Pixel_Pass's 45-deg camera
- Fast whip-down touchdown -> deep wide-stance martial-arts crouch catch (flat soles Z=0.007m)
- Smooth athletic recovery into LockIdle[f00] with early cancel right after landing catch (cancelFrame=37)

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-lock-perfect-jump.py
"""
import json
import math
import os
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
SRC_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX", "perfect-jump-backflip.fbx")
REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")
OUT_JSON = os.path.join(LOCAL_DATA, "lock-perfect-jump.json")

SRC_START_FRAME = 9
SRC_END_FRAME = 65
FPS = 60.0
N_OUT = 52              # 52 frames (0..51) -> 0.8500s @ 60fps
CANCEL_FRAME = 37       # 0.6167s (right after grounded crouch catch absorbs landing impact)
VAULT_BOOST_M = 0.90    # Dramatic anime vertical backflip height clearing bullets & giant sweeps!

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


def apply_hips_frame_overlays(q_local, order, parents, rest_world, body_overlays):
    """
    Applies overlays authored in Niko's upright glTF body frame (+X fwd, +Y up, +Z right)
    conjugated by Hips' current world orientation delta so +roll/+pitch/+yaw stay 100%
    anatomically consistent even when Niko is completely upside-down mid-backflip!
    """
    w = {}
    for bn in order:
        p = parents[bn]
        w[bn] = (w[p] @ q_local[bn]).normalized() if (p and p in w) else q_local[bn].copy()
    q_hips_delta = (w["Hips"] @ rest_world["Hips"].inverted()).normalized()
    q_hips_inv = q_hips_delta.inverted()
    world_overlays = {}
    for bn, d_body in body_overlays.items():
        world_overlays[bn] = (q_hips_delta @ d_body @ q_hips_inv).normalized()
    return apply_world_overlays(q_local, order, parents, world_overlays)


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
        ("Index",  86.0, 102.0, 72.0,   6.0,  8.0,  6.0,  18.0),
        ("Middle", 90.0, 106.0, 74.0,   6.0,  8.0,  6.0,   3.0),
        ("Ring",   94.0, 108.0, 76.0,   8.0, 10.0,  8.0,  -8.0),
        ("Pinky",  98.0, 110.0, 78.0,  10.0, 12.0, 10.0, -20.0),
    ]
    for fn, c1, c2, c3, o1, o2, o3, splay in finger_specs:
        k1 = f"{side}Hand{fn}1"
        k2 = f"{side}Hand{fn}2"
        k3 = f"{side}Hand{fn}3"
        wd[k1] = make_euler_gltf(pitch_deg=s * (c1 * f + o1 * (1.0 - f)), yaw_deg=s * splay * sp)
        wd[k2] = make_euler_gltf(pitch_deg=s * (c2 * f + o2 * (1.0 - f)))
        wd[k3] = make_euler_gltf(pitch_deg=s * (c3 * f + o3 * (1.0 - f)))
    wd[f"{side}HandThumb1"] = make_euler_gltf(
        pitch_deg=s * (36.0 * f - 8.0 * sp),
        yaw_deg=s * (-42.0 * f + 20.0 * sp),
        roll_deg=s * (22.0 * f),
    )
    wd[f"{side}HandThumb2"] = make_euler_gltf(pitch_deg=s * (46.0 * f + 6.0 * (1.0 - f)))
    wd[f"{side}HandThumb3"] = make_euler_gltf(pitch_deg=s * (52.0 * f + 4.0 * (1.0 - f)))
    posed = apply_world_overlays(rest_local, order, parents, wd)
    return {k: posed[k] for k in wd if k in posed}


def eval_sakuga_src_idx(u, max_idx):
    """
    Sakuga timing curve mapping 0..1 across Backflip.fbx f09..f65 (indices 0..56):
      - f00..f07 (u 0.00..0.14 -> src 0.0..10.5):  Snappy smooth spring coil -> lift-off (zero arm pop!)
      - f07..f14 (u 0.14..0.28 -> src 10.5..18.5): Explosive wide-arch launch!
      - f14..f28 (u 0.28..0.55 -> src 18.5..29.0): Dramatic readable inverted backflip hang-time!
      - f28..f35 (u 0.55..0.69 -> src 29.0..36.5): Snappy whip-down into heroic landing crouch (f33 touchdown)!
      - f35..f51 (u 0.69..1.00 -> src 36.5..56.0): Smooth athletic rebound recovery into LockIdle!
    """
    knots = [
        (0.00, 0.0),
        (0.07, 4.8),
        (0.14, 10.5),
        (0.28, 18.5),
        (0.42, 24.0),
        (0.55, 29.0),
        (0.69, 36.5),
        (0.84, 46.5),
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


def load_rest_pose():
    with open(REST_JSON, "r", encoding="utf-8") as f:
        data = json.load(f)
    order, parents, rest_local, rest_pos = [], {}, {}, {}
    for b in data["bones"]:
        n = b["name"]
        order.append(n)
        parents[n] = b["parent"]
        rest_local[n] = gltf_arr_to_q(b["q"])
        rest_pos[n] = Vector(b["pos"])
    rest_world = {}
    for n in order:
        p = parents[n]
        rest_world[n] = (rest_world[p] @ rest_local[n]).normalized() if p else rest_local[n].copy()
    return order, parents, rest_local, rest_world, rest_pos, float(data["scaleFactor"])


def load_clip_f0(path, order, rest_local, rest_hips_pos):
    with open(path, "r", encoding="utf-8") as f:
        clip = json.load(f)
    q0 = dict(rest_local)
    hp0 = rest_hips_pos.copy()
    for bt in clip["bones"]:
        n = bt["name"]
        if n in q0 and bt.get("q"):
            q0[n] = gltf_arr_to_q(bt["q"][0:4])
        if n == "Hips" and bt.get("pos"):
            hp0 = Vector(bt["pos"][0:3])
    return q0, hp0


def extract_source_fbx(fbx_path, f_start, f_end, order, parents, rest_world):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    bmap = {}
    for pb in arm.pose.bones:
        clean = pb.name.replace("mixamorig:", "").replace("mixamorig", "")
        bmap[clean] = pb.name

    deps = bpy.context.evaluated_depsgraph_get()
    bpy.context.scene.frame_set(f_end)
    deps.update()
    rest_hips_z = (arm.matrix_world @ arm.data.bones[bmap["Hips"]].head_local).z
    niko_hips_z = 1.07
    ref_to_niko = niko_hips_z / max(0.2, rest_hips_z)

    rest_w_bl = {}
    for cn, full in bmap.items():
        bone = arm.data.bones[full]
        rest_w_bl[cn] = (arm.matrix_world @ bone.matrix_local).to_3x3().to_quaternion().normalized()

    frames_q = []
    frames_hips_bl = []
    frames_min_foot_bl = []
    for f in range(f_start, f_end + 1):
        bpy.context.scene.frame_set(f)
        deps.update()
        gltf_w = {}
        for cn in order:
            if cn in bmap:
                pb = arm.pose.bones[bmap[cn]]
                pw_bl = (arm.matrix_world @ pb.matrix).to_3x3().to_quaternion().normalized()
                d_bl = (pw_bl @ rest_w_bl[cn].inverted()).normalized()
                d_gltf = bl_q_to_gltf(d_bl)
                gltf_w[cn] = (d_gltf @ rest_world[cn]).normalized()
            else:
                p = parents[cn]
                gltf_w[cn] = gltf_w[p].copy() if (p and p in gltf_w) else rest_world[cn].copy()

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

    return frames_q, frames_hips_bl, frames_min_foot_bl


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
    return lf, rf


def main():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    lock_idle_q, lock_idle_hp = load_clip_f0(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])

    raw_q, raw_hips_bl, raw_min_foot_bl = extract_source_fbx(
        SRC_FBX, SRC_START_FRAME, SRC_END_FRAME, order, parents, rest_world
    )
    last_frame = N_OUT - 1

    per_bone = {bn: [fq[bn] for fq in raw_q] for bn in order}
    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    open_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.0, spread_w=0.95)
    open_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.0, spread_w=0.95)
    fist_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.92)

    land_foot_baseline = min(raw_min_foot_bl[34:])
    max_src = float(len(raw_q) - 1)

    frames_q = []
    frames_hp = []
    frames_root = []

    for f in range(N_OUT):
        ff = float(f)
        u = ff / float(last_frame)
        src_idx = eval_sakuga_src_idx(u, max_src)
        q_sample = {bn: sample_cubic_so3(per_bone[bn], src_idx) for bn in order}

        # Phase envelopes (in Backflip.fbx src_idx 0..56 = f09..f65):
        # 1. Deep spring coil anticipation (src 0..10)
        coil_w = 1.0 - smoothstep(2.0, 10.5, src_idx)
        # 2. Explosive backward-arch launch (src 9..20)
        arch_w = smoothstep(8.0, 13.5, src_idx) * (1.0 - smoothstep(17.5, 23.0, src_idx))
        # 3. Dramatic inverted backflip apex (src 16..31)
        apex_w = smoothstep(15.0, 21.0, src_idx) * (1.0 - smoothstep(26.5, 32.0, src_idx))
        # 4. Crisp heroic landing crouch catch (src 31..46)
        land_w = smoothstep(30.5, 34.5, src_idx) * (1.0 - smoothstep(42.0, 52.0, src_idx))
        # 5. Airborne finger splay (src 9..32)
        air_hand_w = smoothstep(8.0, 12.0, src_idx) * (1.0 - smoothstep(30.0, 34.0, src_idx))

        # Stylized hands: wide aerodynamic splayed fingers throughout the backflip, clenched Left guard fist on landing
        if air_hand_w > 1e-4:
            for k, fq in open_l.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.95 * air_hand_w)
            for k, fq in open_r.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.95 * air_hand_w)
        if land_w > 1e-4:
            for k, fq in fist_l.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.90 * land_w)
            for k, fq in open_r.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.88 * land_w)

        # Uncurl the tight tuck during the inverted apex into a bold, wide, stylized anime split-backflip!
        # Left leg extends long & sweeping; Right leg keeps a stylish athletic bent hook; both arms sweep wide open!
        if apex_w > 1e-4:
            q_sample["LeftLeg"] = slerp_q(q_sample["LeftLeg"], rest_local["LeftLeg"], 0.68 * apex_w)
            q_sample["RightLeg"] = slerp_q(q_sample["RightLeg"], rest_local["RightLeg"], 0.28 * apex_w)
            q_sample["LeftForeArm"] = slerp_q(q_sample["LeftForeArm"], rest_local["LeftForeArm"], 0.58 * apex_w)
            q_sample["RightForeArm"] = slerp_q(q_sample["RightForeArm"], rest_local["RightForeArm"], 0.58 * apex_w)

        # Pelvis-frame stylized exaggerations (100% anatomically consistent even upside-down!)
        # Reminder: +pitch arches backward, -pitch pitches forward; +roll swings downward limb OUTWARD to Left (-Z),
        # -roll swings downward limb OUTWARD to Right (+Z)!
        body_ov = {}
        if coil_w > 1e-4:
            body_ov["Spine1"] = make_euler_gltf(pitch_deg=6.0 * coil_w)
            body_ov["Head"] = make_euler_gltf(pitch_deg=10.0 * coil_w)
            body_ov["LeftUpLeg"] = make_euler_gltf(roll_deg=10.0 * coil_w)
            body_ov["RightUpLeg"] = make_euler_gltf(roll_deg=-10.0 * coil_w)

        if arch_w > 1e-4:
            # Dramatic anime sky-arch launch: proud backward bow, sweeping wide wing-arms, pointed toes
            body_ov["Spine"] = make_euler_gltf(pitch_deg=10.0 * arch_w)
            body_ov["Spine1"] = make_euler_gltf(pitch_deg=14.0 * arch_w)
            body_ov["Spine2"] = make_euler_gltf(pitch_deg=12.0 * arch_w)
            body_ov["LeftArm"] = make_euler_gltf(pitch_deg=16.0 * arch_w, yaw_deg=24.0 * arch_w, roll_deg=-26.0 * arch_w)
            body_ov["RightArm"] = make_euler_gltf(pitch_deg=16.0 * arch_w, yaw_deg=-24.0 * arch_w, roll_deg=26.0 * arch_w)
            body_ov["LeftFoot"] = make_euler_gltf(pitch_deg=28.0 * arch_w)
            body_ov["RightFoot"] = make_euler_gltf(pitch_deg=28.0 * arch_w)

        if apex_w > 1e-4:
            # EXAGGERATED DRAMATIC INVERTED BACKFLIP APEX:
            # - Asymmetric V-scissors split legs: Left leg flares high & long (+roll outward + forward whip),
            #   Right leg flares opposite (-roll outward + stylish trailing knee hook) for bold silhouette!
            # - Wide sweeping aerodynamic wing-arms clear of the head & chest
            # - Subtle 3/4 depth twist so Pixel_Pass's 45-deg camera reads the full dramatic arch
            body_ov["Hips"] = make_euler_gltf(yaw_deg=-14.0 * apex_w)
            body_ov["Spine"] = make_euler_gltf(pitch_deg=10.0 * apex_w, yaw_deg=6.0 * apex_w)
            body_ov["Spine1"] = make_euler_gltf(pitch_deg=14.0 * apex_w, yaw_deg=8.0 * apex_w)
            body_ov["Spine2"] = make_euler_gltf(pitch_deg=12.0 * apex_w, yaw_deg=6.0 * apex_w)
            body_ov["LeftShoulder"] = make_euler_gltf(yaw_deg=14.0 * apex_w)
            body_ov["RightShoulder"] = make_euler_gltf(yaw_deg=-14.0 * apex_w)
            body_ov["LeftArm"] = make_euler_gltf(pitch_deg=26.0 * apex_w, yaw_deg=38.0 * apex_w, roll_deg=-34.0 * apex_w)
            body_ov["RightArm"] = make_euler_gltf(pitch_deg=26.0 * apex_w, yaw_deg=-38.0 * apex_w, roll_deg=34.0 * apex_w)
            body_ov["LeftUpLeg"] = make_euler_gltf(pitch_deg=-28.0 * apex_w, yaw_deg=16.0 * apex_w, roll_deg=38.0 * apex_w)
            body_ov["LeftFoot"] = make_euler_gltf(pitch_deg=32.0 * apex_w)
            body_ov["RightUpLeg"] = make_euler_gltf(pitch_deg=22.0 * apex_w, yaw_deg=-16.0 * apex_w, roll_deg=-34.0 * apex_w)
            body_ov["RightFoot"] = make_euler_gltf(pitch_deg=32.0 * apex_w)

        if body_ov:
            q_sample = apply_hips_frame_overlays(q_sample, order, parents, rest_world, body_ov)

        # World-space heroic grounded landing catch exaggeration (PROUD chest UP with +pitch, wide martial stance!)
        if land_w > 1e-4:
            world_ov = {
                "Spine": make_euler_gltf(pitch_deg=12.0 * land_w),
                "Spine1": make_euler_gltf(pitch_deg=18.0 * land_w, yaw_deg=10.0 * land_w),
                "Spine2": make_euler_gltf(pitch_deg=12.0 * land_w, yaw_deg=6.0 * land_w),
                "Neck": make_euler_gltf(pitch_deg=-12.0 * land_w, yaw_deg=-8.0 * land_w),
                "Head": make_euler_gltf(pitch_deg=-8.0 * land_w, yaw_deg=-6.0 * land_w),
                "LeftArm": make_euler_gltf(pitch_deg=-18.0 * land_w, yaw_deg=-14.0 * land_w, roll_deg=24.0 * land_w),
                "RightArm": make_euler_gltf(pitch_deg=24.0 * land_w, yaw_deg=22.0 * land_w, roll_deg=-34.0 * land_w),
                "LeftUpLeg": make_euler_gltf(roll_deg=16.0 * land_w, yaw_deg=10.0 * land_w),
                "RightUpLeg": make_euler_gltf(roll_deg=-16.0 * land_w, yaw_deg=-10.0 * land_w),
            }
            q_sample = apply_world_overlays(q_sample, order, parents, world_ov)

        # Smooth blend into LockIdle[f00] across final 9 frames (f42..f51)
        w_end = smoothstep(42.0, float(last_frame), ff)
        q_final = {bn: slerp_q(q_sample[bn], lock_idle_q[bn], w_end) for bn in order}

        i0 = int(math.floor(src_idx))
        i1 = min(len(raw_hips_bl) - 1, i0 + 1)
        a = src_idx - i0
        hp_bl = raw_hips_bl[i0].lerp(raw_hips_bl[i1], a)

        # High heroic vertical backflip arc clearing bullets/sweeps underneath (src 10..33)
        air_arc = clamp((src_idx - 10.0) / 22.5, 0.0, 1.0)
        vault_boost = (math.sin(math.pi * air_arc) ** 1.12) * VAULT_BOOST_M if (0.0 < air_arc < 1.0) else 0.0
        src_hips_z = hp_bl.z - land_foot_baseline + 0.07 + vault_boost - 0.055 * land_w
        idle_z = lock_idle_hp.y * scale_factor
        nom_z = src_hips_z * (1.0 - w_end) + idle_z * w_end

        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_final, order, parents, nom_z, deps)
        lf_z, rf_z = measure_soles(arm, bmap)

        # Ground pin during anticipation coil (src < 10.5) and landing catch/recovery (src >= 32.5)
        air_w = smoothstep(9.5, 12.0, src_idx) * (1.0 - smoothstep(30.5, 33.0, src_idx))
        z_by_feet = nom_z + (0.0070 - min(lf_z, rf_z))
        pin_z = z_by_feet * (1.0 - air_w) + max(nom_z, z_by_feet) * air_w
        if f == last_frame:
            pin_z = idle_z

        frames_q.append(q_final)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((0.0, 0.0))  # Pure in-place neutral Perfect Jump Dodge

    times = [round(f / FPS, 5) for f in range(N_OUT)]
    bones_out = []
    for bn in order:
        q_flat = []
        prev = None
        for f in range(N_OUT):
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
        "name": "lockPerfectJump",
        "fps": FPS,
        "duration": round(last_frame / FPS, 5),
        "lastFrame": last_frame,
        "cancelFrame": CANCEL_FRAME,
        "times": times,
        "root": flat_root,
        "bones": bones_out,
    }
    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump(payload, f, separators=(",", ":"))
    print(f"Exported {OUT_JSON} ({N_OUT}f / {payload['duration']:.4f}s @ {FPS:.0f}fps, cancelFrame={CANCEL_FRAME})")


if __name__ == "__main__":
    main()
