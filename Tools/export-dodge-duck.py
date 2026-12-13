"""
Authors Niko's two stylized anime Lock-On Perfect Dodge clips on the refined all-quad
65-bone `Niko_Body.fbx` rig (60 fps, 42 samples / lastFrame=41 / 0.6833s each):

  1. `dodge-duck.json` (Ultra-Low Forward Split-Lunge Duck):
     - Pushed ultra-low: HipsZ ~ 0.52 m, HeadTopZ ~ 1.22 m (84 cm vertical drop!),
       wide grounded split-lunge (~1.45 m stance width, both soles flat at Z=0.006m),
       Right arm trailing back-right with splayed OPEN fingers, Left arm horizontal chest-guard
       CLENCHED fist, eyes locked straight onto target.

  2. `dodge-limbo.json` (Matrix / Sakuga Back-Arch Limbo Duck):
     - Dramatic backward torso arch (+84 deg backward sweep!) hovering beneath a horizontal
       blade/claw sweep (HeadTopZ ~ 1.33 m!), wide deeply-bent brake stance (both soles flat at
       Z=0.006m), sweeping diagonal open-palm counterbalance arms safely below the sweep plane,
       and intense forward-tucked eyes locked on the blade/enemy.

  NikoJsonClipImporter automatically generates exact sagittal mirrors:
    - `Niko_DodgeDuck.anim` + `Niko_DodgeDuckMirror.anim`
    - `Niko_DodgeLimbo.anim` + `Niko_DodgeLimboMirror.anim`

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-dodge-duck.py
"""
import json
import math
import os
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
RF_DIR = os.path.normpath(os.path.join(REPO, "..", "RigelFrix.github.io", "assets", "niko"))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")

REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
SRC_IDLE_JSON = os.path.join(RF_DIR, "idle.json")
OUT_DUCK_JSON = os.path.join(LOCAL_DATA, "dodge-duck.json")
OUT_LIMBO_JSON = os.path.join(LOCAL_DATA, "dodge-limbo.json")

FPS = 60.0
LAST_FRAME = 41
NUM_SAMPLES = LAST_FRAME + 1
DURATION = LAST_FRAME / FPS

AX_PITCH = Vector((0.0, 0.0, 1.0))  # glTF +Z (right): -pitch torso = fwd lean, +pitch torso = back arch; +pitch thigh = fwd lift; -pitch knee = bend back
AX_YAW = Vector((0.0, 1.0, 0.0))    # glTF +Y (up):    +yaw = turn Left (CCW from top)
AX_ROLL = Vector((1.0, 0.0, 0.0))   # glTF +X (fwd):   +roll = torso right / L-thigh out-left / R-arm down


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def eval_pchip(keys, t):
    n = len(keys)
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
    h00 = 2.0 * s3 - 3.0 * s2 + 1.0
    h10 = s3 - 2.0 * s2 + s
    h01 = -2.0 * s3 + 3.0 * s2
    h11 = s3 - s2
    return h00 * ys[i] + h10 * h[i] * m[i] + h01 * ys[i + 1] + h11 * h[i] * m[i + 1]


def gltf_arr_to_q(arr):
    return Quaternion((arr[3], arr[0], arr[1], arr[2])).normalized()


def q_to_gltf_arr(q):
    qn = q.normalized()
    return [round(qn.x, 5), round(qn.y, 5), round(qn.z, 5), round(qn.w, 5)]


def gltf_q_to_bl(q):
    qn = q.normalized()
    return Quaternion((qn.w, -qn.z, -qn.x, qn.y)).normalized()


def make_euler_gltf(pitch_deg=0.0, yaw_deg=0.0, roll_deg=0.0):
    qp = Quaternion(AX_PITCH, math.radians(pitch_deg))
    qr = Quaternion(AX_ROLL, math.radians(roll_deg))
    qy = Quaternion(AX_YAW, math.radians(yaw_deg))
    return (qy @ qr @ qp).normalized()


def slerp_extrapolate(q0, q1, t):
    qa = q0.normalized()
    qb = q1.normalized()
    if qa.dot(qb) < 0.0:
        qb = -qb
    dq = (qa.inverted() @ qb).normalized()
    axis, angle = dq.to_axis_angle()
    if angle < 1e-6 or axis.length < 1e-6:
        return qa.copy()
    return (qa @ Quaternion(axis, angle * t)).normalized()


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


def load_idle_f0(order, rest_local, rest_hips_pos):
    with open(SRC_IDLE_JSON, "r", encoding="utf-8") as f:
        idle = json.load(f)
    q_map = {b: rest_local[b].copy() for b in order}
    hips_pos = rest_hips_pos.copy()
    for bt in idle.get("bones", []):
        name = bt["name"]
        q_flat = bt.get("q")
        if name in q_map and q_flat and len(q_flat) >= 4:
            q_map[name] = gltf_arr_to_q(q_flat[:4])
        if name == "Hips" and bt.get("pos") and len(bt["pos"]) >= 3:
            hips_pos = Vector((bt["pos"][0], bt["pos"][1], bt["pos"][2]))
    return q_map, hips_pos


def build_pose_from_deltas(base_local, order, parents, world_deltas, hips_world_delta):
    base_world = {}
    for name in order:
        p = parents[name]
        base_world[name] = (base_world[p] @ base_local[name]).normalized() if (p and p in base_world) else base_local[name].copy()

    body_world = {}
    accum_delta = {}
    for name in order:
        p = parents[name]
        parent_acc = accum_delta[p] if (p and p in accum_delta) else Quaternion((1.0, 0.0, 0.0, 0.0))
        local_d = world_deltas.get(name, Quaternion((1.0, 0.0, 0.0, 0.0)))
        acc = (parent_acc @ local_d).normalized()
        accum_delta[name] = acc
        body_world[name] = (hips_world_delta @ acc @ base_world[name]).normalized()

    out_local = {}
    for name in order:
        p = parents[name]
        if p and p in body_world:
            out_local[name] = (body_world[p].inverted() @ body_world[name]).normalized()
        else:
            out_local[name] = body_world[name].copy()
    return out_local


def build_hand_finger_deltas(side, fist_w, spread_w=0.0, claw_curl=0.0):
    s = 1.0 if side == "Right" else -1.0
    f = clamp(fist_w, 0.0, 1.0)
    sp = clamp(spread_w, 0.0, 1.0) * (1.0 - f)
    cl = clamp(claw_curl, 0.0, 1.0) * (1.0 - f)
    d = {}

    finger_specs = [
        ("Index",  86.0, 102.0, 72.0,   8.0 + 18.0 * cl, 12.0 + 28.0 * cl,  8.0 + 20.0 * cl,  18.0),
        ("Middle", 90.0, 106.0, 74.0,  10.0 + 20.0 * cl, 14.0 + 30.0 * cl, 10.0 + 22.0 * cl,   5.0),
        ("Ring",   94.0, 108.0, 76.0,  12.0 + 22.0 * cl, 16.0 + 32.0 * cl, 12.0 + 24.0 * cl,  -7.0),
        ("Pinky",  98.0, 110.0, 78.0,  14.0 + 24.0 * cl, 18.0 + 34.0 * cl, 14.0 + 26.0 * cl, -18.0),
    ]
    for fname, c1, c2, c3, o1, o2, o3, splay_yaw in finger_specs:
        r1 = o1 * (1.0 - f) + c1 * f
        r2 = o2 * (1.0 - f) + c2 * f
        r3 = o3 * (1.0 - f) + c3 * f
        yw = splay_yaw * sp
        d[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * yw, roll_deg=s * r1)
        d[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * r2)
        d[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * r3)

    t1_pitch = -6.0 * (1.0 - f)
    t1_yaw = s * (-24.0 * sp + (-38.0) * f)
    t1_roll = s * ((8.0 + 14.0 * cl) * (1.0 - f))
    t2_yaw = s * (-36.0 * f)
    t2_roll = s * ((5.0 + 16.0 * cl) * (1.0 - f))
    t3_yaw = s * (-24.0 * f)
    t3_roll = s * ((4.0 + 14.0 * cl) * (1.0 - f))

    d[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=t1_pitch, yaw_deg=t1_yaw, roll_deg=t1_roll)
    d[f"{side}HandThumb2"] = make_euler_gltf(yaw_deg=t2_yaw, roll_deg=t2_roll)
    d[f"{side}HandThumb3"] = make_euler_gltf(yaw_deg=t3_yaw, roll_deg=t3_roll)
    return d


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


def measure_rig_points(arm, bmap):
    def head_ws(bn):
        return arm.matrix_world @ arm.pose.bones[bmap[bn]].head

    def tail_ws(bn):
        return arm.matrix_world @ arm.pose.bones[bmap[bn]].tail

    lf_sole = min(head_ws("LeftFoot").z, head_ws("LeftToeBase").z, tail_ws("LeftToeBase").z)
    rf_sole = min(head_ws("RightFoot").z, head_ws("RightToeBase").z, tail_ws("RightToeBase").z)
    return {
        "hips": head_ws("Hips"),
        "head_top": tail_ws("Head"),
        "chest": head_ws("Spine2"),
        "lfoot": head_ws("LeftFoot"),
        "rfoot": head_ws("RightFoot"),
        "lhand": head_ws("LeftHand"),
        "rhand": head_ws("RightHand"),
        "lf_sole": lf_sole,
        "rf_sole": rf_sole,
    }


def build_target_duck_pose(order, parents, rest_local, right_abduct_deg=60.0, l_lift=0.0, r_lift=0.0, hold_flex=0.0):
    hips_d = make_euler_gltf(pitch_deg=-28.0, yaw_deg=15.0, roll_deg=-6.0)
    wd = {}

    wd["Spine"] = make_euler_gltf(pitch_deg=-18.0, yaw_deg=5.0, roll_deg=-2.0)
    wd["Spine1"] = make_euler_gltf(pitch_deg=-17.0, yaw_deg=6.0, roll_deg=-2.0)
    wd["Spine2"] = make_euler_gltf(pitch_deg=-15.0, yaw_deg=6.0, roll_deg=-1.5)

    wd["Neck"] = make_euler_gltf(pitch_deg=31.0, yaw_deg=-13.0, roll_deg=4.5)
    wd["Head"] = make_euler_gltf(pitch_deg=37.0, yaw_deg=-17.0, roll_deg=5.5)

    wd["LeftUpLeg"] = make_euler_gltf(pitch_deg=82.0 + 14.0 * l_lift, yaw_deg=19.0, roll_deg=52.0)
    wd["LeftLeg"] = make_euler_gltf(pitch_deg=-108.0 - 18.0 * l_lift, yaw_deg=0.0, roll_deg=0.0)
    wd["LeftFoot"] = make_euler_gltf(pitch_deg=48.0 - 10.0 * l_lift, yaw_deg=-8.0, roll_deg=-42.0)
    wd["LeftToeBase"] = make_euler_gltf(pitch_deg=10.0)

    wd["RightUpLeg"] = make_euler_gltf(pitch_deg=22.0 + 28.0 * r_lift, yaw_deg=-14.0, roll_deg=-right_abduct_deg)
    wd["RightLeg"] = make_euler_gltf(pitch_deg=-14.0 - 48.0 * r_lift, yaw_deg=0.0, roll_deg=0.0)
    wd["RightFoot"] = make_euler_gltf(pitch_deg=16.0 - 14.0 * r_lift, yaw_deg=6.0, roll_deg=right_abduct_deg - 4.0)
    wd["RightToeBase"] = make_euler_gltf(pitch_deg=10.0)

    wd["RightShoulder"] = make_euler_gltf(pitch_deg=18.0, yaw_deg=-14.0, roll_deg=12.0)
    wd["RightArm"] = make_euler_gltf(pitch_deg=38.0, yaw_deg=-28.0, roll_deg=48.0)
    wd["RightForeArm"] = make_euler_gltf(pitch_deg=12.0, yaw_deg=34.0 + 5.0 * hold_flex, roll_deg=6.0)
    wd["RightHand"] = make_euler_gltf(pitch_deg=-16.0, yaw_deg=-10.0, roll_deg=-12.0)

    wd["LeftShoulder"] = make_euler_gltf(pitch_deg=10.0, yaw_deg=-18.0, roll_deg=-6.0)
    wd["LeftArm"] = make_euler_gltf(pitch_deg=54.0, yaw_deg=-54.0, roll_deg=-34.0)
    wd["LeftForeArm"] = make_euler_gltf(pitch_deg=16.0, yaw_deg=-106.0 - 5.0 * hold_flex, roll_deg=18.0)
    wd["LeftHand"] = make_euler_gltf(pitch_deg=-6.0, yaw_deg=12.0, roll_deg=12.0)

    for k, v in build_hand_finger_deltas("Right", fist_w=0.0, spread_w=0.92).items():
        wd[k] = v
    for k, v in build_hand_finger_deltas("Left", fist_w=0.96, spread_w=0.0).items():
        wd[k] = v

    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def solve_duck_right_abduction(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, deps):
    lo, hi = 46.0, 74.0
    for _ in range(16):
        mid = 0.5 * (lo + hi)
        q = build_target_duck_pose(order, parents, rest_local, right_abduct_deg=mid)
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q, order, parents, 0.70, deps)
        pts = measure_rig_points(arm, bmap)
        if pts["rf_sole"] < pts["lf_sole"]:
            lo = mid
        else:
            hi = mid
    return 0.5 * (lo + hi)


def build_target_limbo_pose(order, parents, rest_local, left_knee_deg=68.0, r_lift=0.0, l_lift=0.0, hold_flex=0.0):
    hips_d = make_euler_gltf(pitch_deg=24.0, yaw_deg=-18.0, roll_deg=-6.0)
    wd = {}

    wd["Spine"] = make_euler_gltf(pitch_deg=22.0, yaw_deg=-4.0, roll_deg=-3.0)
    wd["Spine1"] = make_euler_gltf(pitch_deg=20.0, yaw_deg=-4.0, roll_deg=-3.0)
    wd["Spine2"] = make_euler_gltf(pitch_deg=18.0, yaw_deg=-4.0, roll_deg=-2.0)

    wd["Neck"] = make_euler_gltf(pitch_deg=-26.0, yaw_deg=12.0, roll_deg=5.0)
    wd["Head"] = make_euler_gltf(pitch_deg=-32.0, yaw_deg=16.0, roll_deg=5.0)

    wd["RightUpLeg"] = make_euler_gltf(pitch_deg=36.0 + 14.0 * r_lift, yaw_deg=-22.0, roll_deg=-34.0)
    wd["RightLeg"] = make_euler_gltf(pitch_deg=-76.0 - 20.0 * r_lift, yaw_deg=0.0, roll_deg=0.0)
    wd["RightFoot"] = make_euler_gltf(pitch_deg=18.0 - 10.0 * r_lift, yaw_deg=10.0, roll_deg=28.0)
    wd["RightToeBase"] = make_euler_gltf(pitch_deg=8.0)

    wd["LeftUpLeg"] = make_euler_gltf(pitch_deg=12.0 + 20.0 * l_lift, yaw_deg=24.0, roll_deg=50.0)
    wd["LeftLeg"] = make_euler_gltf(pitch_deg=-left_knee_deg - 28.0 * l_lift, yaw_deg=0.0, roll_deg=0.0)
    wd["LeftFoot"] = make_euler_gltf(pitch_deg=max(10.0, left_knee_deg - 32.0) - 10.0 * l_lift, yaw_deg=-12.0, roll_deg=-42.0)
    wd["LeftToeBase"] = make_euler_gltf(pitch_deg=8.0)

    wd["RightShoulder"] = make_euler_gltf(pitch_deg=-6.0, yaw_deg=10.0, roll_deg=4.0)
    wd["RightArm"] = make_euler_gltf(pitch_deg=-10.0, yaw_deg=14.0, roll_deg=16.0)
    wd["RightForeArm"] = make_euler_gltf(pitch_deg=6.0, yaw_deg=22.0 + 5.0 * hold_flex, roll_deg=-6.0)
    wd["RightHand"] = make_euler_gltf(pitch_deg=18.0, yaw_deg=-12.0, roll_deg=-14.0)

    wd["LeftShoulder"] = make_euler_gltf(pitch_deg=8.0, yaw_deg=14.0, roll_deg=-8.0)
    wd["LeftArm"] = make_euler_gltf(pitch_deg=14.0, yaw_deg=26.0, roll_deg=-36.0)
    wd["LeftForeArm"] = make_euler_gltf(pitch_deg=8.0, yaw_deg=-18.0 - 5.0 * hold_flex, roll_deg=8.0)
    wd["LeftHand"] = make_euler_gltf(pitch_deg=-16.0, yaw_deg=14.0, roll_deg=16.0)

    for k, v in build_hand_finger_deltas("Right", fist_w=0.0, spread_w=1.0, claw_curl=0.38).items():
        wd[k] = v
    for k, v in build_hand_finger_deltas("Left", fist_w=0.0, spread_w=1.0, claw_curl=0.36).items():
        wd[k] = v

    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def solve_limbo_left_knee(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, deps):
    lo, hi = 24.0, 108.0
    for _ in range(16):
        mid = 0.5 * (lo + hi)
        q = build_target_limbo_pose(order, parents, rest_local, left_knee_deg=mid)
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q, order, parents, 0.68, deps)
        pts = measure_rig_points(arm, bmap)
        if pts["lf_sole"] < pts["rf_sole"]:
            lo = mid
        else:
            hi = mid
    return 0.5 * (lo + hi)


def bone_chain_group(bn):
    if bn == "Hips" or bn.startswith("LeftUpLeg") or bn.startswith("LeftLeg") or bn.startswith("LeftFoot") or bn.startswith("LeftToe") or \
       bn.startswith("RightUpLeg") or bn.startswith("RightLeg") or bn.startswith("RightFoot") or bn.startswith("RightToe"):
        return "hips"
    if bn in ("Spine", "Spine1", "Spine2", "Neck", "Head"):
        return "torso"
    return "arm"


def export_dodge_variant(
    name,
    out_path,
    arm,
    bmap,
    rest_w_bl,
    rest_world,
    order,
    parents,
    idle_q,
    idle_hips_pos,
    scale_factor,
    deps,
    build_target_fn,
    root_fwd_keys,
    root_lat_keys,
):
    hips_keys = [
        (0.0, 0.00),
        (2.0, 0.58),
        (4.5, 0.96),
        (7.5, 1.04),
        (11.5, 1.00),
        (16.0, 1.03),
        (20.0, 0.95),
        (25.5, 0.54),
        (31.5, 0.14),
        (36.5, 0.02),
        (41.0, 0.00),
    ]
    torso_keys = [
        (0.0, 0.00),
        (2.5, 0.48),
        (5.5, 0.94),
        (8.5, 1.06),
        (13.0, 1.00),
        (17.5, 1.02),
        (21.5, 0.91),
        (27.0, 0.48),
        (33.0, 0.12),
        (37.5, 0.02),
        (41.0, 0.00),
    ]
    arm_keys = [
        (0.0, 0.00),
        (3.0, 0.40),
        (6.5, 0.92),
        (9.5, 1.07),
        (14.0, 1.00),
        (18.5, 0.99),
        (22.5, 0.87),
        (28.5, 0.42),
        (34.5, 0.10),
        (38.5, 0.01),
        (41.0, 0.00),
    ]

    idle_hip_y = idle_hips_pos.y
    target_sole_z = 0.0060
    frames_q = []
    frames_hips_pos = []
    frames_root = []

    for f in range(NUM_SAMPLES):
        ff = float(f)
        w_hips = eval_pchip(hips_keys, ff)
        w_torso = eval_pchip(torso_keys, ff)
        w_arm = eval_pchip(arm_keys, ff)

        lift_in = math.sin(math.pi * clamp((ff - 0.5) / 5.5, 0.0, 1.0)) if (0.5 <= ff <= 6.0) else 0.0
        lift_in *= lift_in
        lift_out = math.sin(math.pi * clamp((ff - 21.5) / 11.5, 0.0, 1.0)) if (21.5 <= ff <= 33.0) else 0.0
        lift_out *= lift_out
        hold_flex = math.sin(math.pi * clamp((ff - 9.0) / 10.0, 0.0, 1.0)) if (9.0 <= ff <= 19.0) else 0.0

        target_q = build_target_fn(lift_in, lift_out, hold_flex)

        q_loc = {}
        for bn in order:
            grp = bone_chain_group(bn)
            w = w_hips if grp == "hips" else (w_torso if grp == "torso" else w_arm)
            if "Hand" in bn and len(bn) > 9:
                w = clamp(w, 0.0, 1.0)
            q_loc[bn] = slerp_extrapolate(idle_q[bn], target_q[bn], w)

        nom_hips_z = idle_hip_y * scale_factor
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_loc, order, parents, nom_hips_z, deps)
        pts = measure_rig_points(arm, bmap)

        min_sole = min(pts["lf_sole"], pts["rf_sole"])
        pin_hips_z = nom_hips_z + (target_sole_z - min_sole)
        if f == 0 or f == LAST_FRAME:
            pin_hips_z = idle_hip_y * scale_factor

        frames_q.append(q_loc)
        frames_hips_pos.append(Vector((idle_hips_pos.x, pin_hips_z / scale_factor, idle_hips_pos.z)))
        frames_root.append((eval_pchip(root_fwd_keys, ff), eval_pchip(root_lat_keys, ff)))

    times = [round(f / FPS, 5) for f in range(NUM_SAMPLES)]
    bones_out = []
    for bn in order:
        q_flat = []
        prev = None
        for f in range(NUM_SAMPLES):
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

    flat_root = []
    for fx, fy in frames_root:
        flat_root.append(round(fx, 5))
        flat_root.append(round(fy, 5))

    payload = {
        "name": name,
        "fps": FPS,
        "duration": round(DURATION, 5),
        "lastFrame": LAST_FRAME,
        "cancelFrame": 25,
        "times": times,
        "root": flat_root,
        "bones": bones_out,
    }

    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(payload, f, separators=(",", ":"))
    print(f"Exported {out_path} ({NUM_SAMPLES}f / {DURATION:.4f}s @ {FPS:.0f}fps)")


def main():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    idle_q, idle_hips_pos = load_idle_f0(order, rest_local, rest_pos["Hips"])
    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    solved_duck_r_abduct = solve_duck_right_abduction(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, deps)
    export_dodge_variant(
        name="dodgeDuck",
        out_path=OUT_DUCK_JSON,
        arm=arm,
        bmap=bmap,
        rest_w_bl=rest_w_bl,
        rest_world=rest_world,
        order=order,
        parents=parents,
        idle_q=idle_q,
        idle_hips_pos=idle_hips_pos,
        scale_factor=scale_factor,
        deps=deps,
        build_target_fn=lambda l_in, l_out, h_flx: build_target_duck_pose(
            order, parents, rest_local,
            right_abduct_deg=solved_duck_r_abduct,
            l_lift=l_in,
            r_lift=l_out,
            hold_flex=h_flx,
        ),
        root_fwd_keys=[(0.0, 0.000), (4.0, 0.036), (8.0, 0.062), (19.5, 0.062), (32.5, 0.075), (41.0, 0.075)],
        root_lat_keys=[(0.0, 0.000), (3.5, -0.150), (7.5, -0.225), (19.5, -0.225), (32.5, -0.260), (41.0, -0.260)],
    )

    solved_limbo_l_knee = solve_limbo_left_knee(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, deps)
    export_dodge_variant(
        name="dodgeLimbo",
        out_path=OUT_LIMBO_JSON,
        arm=arm,
        bmap=bmap,
        rest_w_bl=rest_w_bl,
        rest_world=rest_world,
        order=order,
        parents=parents,
        idle_q=idle_q,
        idle_hips_pos=idle_hips_pos,
        scale_factor=scale_factor,
        deps=deps,
        build_target_fn=lambda l_in, l_out, h_flx: build_target_limbo_pose(
            order, parents, rest_local,
            left_knee_deg=solved_limbo_l_knee,
            r_lift=l_in,
            l_lift=l_out,
            hold_flex=h_flx,
        ),
        root_fwd_keys=[(0.0, 0.000), (3.5, -0.115), (7.5, -0.185), (19.5, -0.185), (32.5, -0.145), (41.0, -0.145)],
        root_lat_keys=[(0.0, 0.000), (3.5, -0.055), (7.5, -0.085), (19.5, -0.085), (32.5, -0.095), (41.0, -0.095)],
    )


if __name__ == "__main__":
    main()
