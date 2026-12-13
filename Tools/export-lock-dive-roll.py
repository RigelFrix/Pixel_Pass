"""
Authors Niko's **Lock-On Directional Dive-In Roll (`lock-dive-roll.json`)** for Spacebar during
Lock-On targeting:
  1. Snappy 3-frame push-off coil (`f00..f03`)
  2. Dramatic airborne forward Dive-In (`f04..f13`): body launches horizontally off both feet
     with legs trailing long behind, lead arm reaching down toward the floor, shoulder pre-tucked
  3. Seamless C1 SO(3) entry (`f10..f15`) straight into Niko's refined parkour shoulder-roll
     (`flip-kick-recovery.json[f07..f45]`), rolling cleanly across the shoulder (`f15..f31`),
     pushing up athletically (`f32..f40`), and settling cleanly into `lock-idle.json[f00]` (`f42..f48`).

Output:
  - Assets/Characters/Niko/Data/lock-dive-roll.json (49f / 0.8000s @ 60fps, cancelFrame=36)

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-lock-dive-roll.py
"""
import json
import math
import os
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")
FKR_JSON = os.path.join(LOCAL_DATA, "flip-kick-recovery.json")
OUT_JSON = os.path.join(LOCAL_DATA, "lock-dive-roll.json")

FPS = 60.0
LAST_FRAME = 63
N_OUT = LAST_FRAME + 1  # 64 frames / 1.0500s @ 60fps (readable dive + silky roll!)
CANCEL_FRAME = 50       # 0.833s — right as feet plant solidly and torso rises

AX_PITCH = Vector((0.0, 0.0, 1.0))  # +Z right: -pitch dives forward
AX_YAW = Vector((0.0, 1.0, 0.0))    # +Y up
AX_ROLL = Vector((1.0, 0.0, 0.0))   # +X forward


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def smoothstep(e0, e1, x):
    t = clamp((x - e0) / max(1e-6, e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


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
    return (
        (2.0 * s3 - 3.0 * s2 + 1.0) * ys[i]
        + (s3 - 2.0 * s2 + s) * h[i] * m[i]
        + (-2.0 * s3 + 3.0 * s2) * ys[i + 1]
        + (s3 - s2) * h[i] * m[i + 1]
    )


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
        ("Index",  86.0, 102.0, 72.0,   6.0,  8.0,  6.0,  14.0),
        ("Middle", 90.0, 106.0, 74.0,   6.0,  8.0,  6.0,   3.0),
        ("Ring",   94.0, 108.0, 76.0,   8.0, 10.0,  8.0,  -6.0),
        ("Pinky",  98.0, 110.0, 78.0,  10.0, 12.0, 10.0, -14.0),
    ]
    for fname, c1, c2, c3, o1, o2, o3, splay_yaw in finger_specs:
        wd[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * splay_yaw * sp, roll_deg=s * (o1 * (1.0 - f) + c1 * f))
        wd[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * (o2 * (1.0 - f) + c2 * f))
        wd[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * (o3 * (1.0 - f) + c3 * f))
    wd[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=-4.0 * (1.0 - f), yaw_deg=s * (-18.0 * sp - 38.0 * f), roll_deg=s * 6.0 * (1.0 - f))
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


def load_clip_frames(path, order, rest_local, rest_hips_pos):
    with open(path, "r", encoding="utf-8") as f:
        clip = json.load(f)
    n = len(clip["times"])
    frames_q = [{b: rest_local[b].copy() for b in order} for _ in range(n)]
    frames_hp = [rest_hips_pos.copy() for _ in range(n)]
    for bt in clip.get("bones", []):
        name = bt["name"]
        qf = bt.get("q")
        if name in rest_local and qf:
            for i in range(n):
                idx = i * 4
                if idx + 3 < len(qf):
                    frames_q[i][name] = gltf_arr_to_q(qf[idx:idx + 4])
        if name == "Hips" and bt.get("pos"):
            pf = bt["pos"]
            for i in range(n):
                idx = i * 3
                if idx + 2 < len(pf):
                    frames_hp[i] = Vector((pf[idx], pf[idx + 1], pf[idx + 2]))
    return frames_q, frames_hp


def sample_clip_frame(frames_q, frames_hp, order, f_float):
    n = len(frames_q)
    tf = clamp(f_float, 0.0, float(n - 1))
    i0 = int(math.floor(tf))
    i1 = min(n - 1, i0 + 1)
    a = tf - i0
    q = {bn: slerp_q(frames_q[i0][bn], frames_q[i1][bn], a) for bn in order}
    hp = frames_hp[i0].lerp(frames_hp[i1], a)
    return q, hp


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


def measure_lowest_body(arm, bmap):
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
    lock_idle_frames_q, lock_idle_frames_hp = load_clip_frames(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])
    lock_idle_q = lock_idle_frames_q[0]
    lock_idle_hp = lock_idle_frames_hp[0]

    fkr_q, fkr_hp = load_clip_frames(FKR_JSON, order, rest_local, rest_pos["Hips"])
    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    open_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.0, spread_w=0.90)
    open_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.0, spread_w=0.90)

    # Readable, Stylized Dive-In Wind-Up keyframes (f00..f26 @ 60fps = 0.433s!):
    #   f00..f06: clean 6-frame athletic push-off coil (readable anticipation!)
    #   f06..f18: readable airborne horizontal dive-in arc (legs trailing long & staggered behind,
    #             arms reaching forward-down, clear horizontal silhouette under 45.7-deg gameplay camera!)
    #   f18..f26: silky 8-frame progressive shoulder-tuck & chin-tuck C1 blend straight into
    #             flip-kick-recovery.json[f07..f45] with ZERO seam pop!
    hips_pitch_keys = [
        (0.0,   -8.0),
        (5.0,  -30.0),   # Readable coiled push-off lean
        (10.0, -58.0),   # Launching off both feet into horizontal dive
        (15.0, -72.0),   # Readable airborne horizontal dive hang-peak!
        (20.0, -84.0),   # Descending smoothly toward floor for shoulder roll entry
        (26.0, -92.0),
    ]
    hips_roll_keys = [
        (0.0,   0.0),
        (6.0,   4.0),
        (14.0, 12.0),    # Subtle shoulder pre-tuck roll during airborne dive
        (22.0, 18.0),
        (26.0, 20.0),
    ]
    spine_pitch_keys = [
        (0.0,   -8.0),
        (5.0,  -18.0),   # Coiled torso load
        (12.0,  12.0),   # Heroic airborne dive arch (super readable chest/head line!)
        (17.0,   6.0),   # Holding sleek dive line across mid-air hang
        (22.0, -20.0),   # Rounding spine progressively into shoulder roll tuck
        (26.0, -34.0),
    ]
    head_pitch_keys = [
        (0.0,    8.0),
        (5.0,   16.0),
        (13.0,  26.0),   # Eyes spotting straight ahead along dive trajectory!
        (19.0,  -6.0),   # Beginning chin tuck before shoulder contact
        (24.0, -28.0),   # Chin tucked safely into chest for shoulder roll!
        (26.0, -32.0),
    ]
    l_hip_pitch_keys = [
        (0.0,   24.0),
        (5.0,   60.0),   # Front launch leg loaded deep to spring!
        (11.0, -18.0),   # Legs whipping straight behind in airborne dive!
        (16.0, -26.0),   # Readable long trailing dive silhouette
        (21.0,  -6.0),   # Drawing knees forward toward shoulder roll tuck
        (26.0,  24.0),
    ]
    r_hip_pitch_keys = [
        (0.0,   14.0),
        (5.0,   36.0),
        (11.0, -32.0),   # Staggered trailing leg kicked higher for crisp 3/4 silhouette!
        (16.0, -38.0),
        (21.0, -14.0),
        (26.0,  16.0),
    ]
    l_knee_keys = [
        (0.0,  -36.0),
        (5.0,  -82.0),   # Deep readable push-off knee load
        (12.0, -16.0),   # Sleek extended diving leg!
        (17.0, -20.0),
        (22.0, -40.0),   # Folding smoothly into roll tuck
        (26.0, -60.0),
    ]
    r_knee_keys = [
        (0.0,  -28.0),
        (5.0,  -58.0),
        (12.0, -26.0),   # Natural staggered knee bend
        (17.0, -28.0),
        (22.0, -48.0),
        (26.0, -68.0),
    ]
    l_foot_keys = [
        (0.0,   10.0),
        (5.0,   24.0),
        (12.0, -30.0),   # Pointed diving toes!
        (18.0, -28.0),
        (26.0, -10.0),
    ]
    r_foot_keys = [
        (0.0,    8.0),
        (5.0,   18.0),
        (12.0, -34.0),
        (18.0, -30.0),
        (26.0, -10.0),
    ]
    # Arms: clean back-swing coil on f04 -> sweeping straight forward-ahead through airborne dive (f09..f19) -> tucking into roll
    l_arm_roll_keys = [
        (0.0,  -56.0),
        (5.0,  -44.0),   # Coiled anticipation
        (11.0,  52.0),   # Reaching forward-ahead in classic combat dive!
        (17.0,  64.0),   # Holding readable forward dive reach
        (22.0,  66.0),   # Catching toward floor for shoulder roll
        (26.0,  56.0),
    ]
    r_arm_roll_keys = [
        (0.0,   56.0),
        (5.0,   44.0),
        (11.0, -48.0),
        (17.0, -60.0),
        (22.0, -62.0),
        (26.0, -52.0),
    ]
    l_arm_yaw_keys = [
        (0.0,  -20.0),
        (5.0,   28.0),   # Readable anticipation draw-back
        (11.0, -58.0),   # Reaching forward along dive vector!
        (17.0, -54.0),
        (22.0, -44.0),
        (26.0, -34.0),
    ]
    r_arm_yaw_keys = [
        (0.0,   20.0),
        (5.0,  -28.0),
        (11.0,  62.0),
        (17.0,  58.0),
        (22.0,  48.0),
        (26.0,  36.0),
    ]
    l_elb_keys = [
        (0.0,   42.0),
        (5.0,   56.0),
        (12.0,  16.0),   # Extended readable dive reach!
        (18.0,  22.0),
        (23.0,  42.0),   # Smooth progressive roll-tuck bend
        (26.0,  58.0),
    ]
    r_elb_keys = [
        (0.0,  -42.0),
        (5.0,  -56.0),
        (12.0, -16.0),
        (18.0, -22.0),
        (23.0, -42.0),
        (26.0, -58.0),
    ]

    # Root travel curve along +X (total 2.02 glTF units ≈ 4.35 m at scale 2.155):
    #   f00..f05: push-off coil (~0.24 m)
    #   f05..f22: readable airborne dive glide (~1.92 m)
    #   f22..f48: smooth shoulder roll carry (~2.00 m)
    #   f48..f63: planted braking & stand-up (~0.19 m -> 0 velocity)
    root_x_keys = [
        (0.0,  0.00),
        (5.0,  0.11),
        (12.0, 0.56),
        (18.0, 0.88),
        (25.0, 1.18),
        (35.0, 1.62),
        (44.0, 1.88),
        (50.0, 1.99),
        (56.0, 2.02),
        (63.0, 2.02),
    ]

    # Airborne combat dive height arc (readable low horizontal hang -> smooth drop into shoulder roll!)
    dive_hips_z_keys = [
        (0.0,  1.06),
        (5.0,  0.70),    # Deep coiled launch crouch
        (12.0, 0.84),    # Readable airborne horizontal dive peak!
        (17.0, 0.78),    # Sustained dive hang
        (22.0, 0.64),    # Smooth descent into hand/shoulder catch
        (26.0, 0.50),    # Entering shoulder roll cleanly
    ]

    frames_q = []
    frames_hp = []
    frames_root = []

    for f in range(N_OUT):
        ff = float(f)

        # Map f18..f63 smoothly onto flip-kick-recovery.json[f07..f45] (8-frame silky C1 blend across f18..f26!)
        fkr_idx = 7.0 + (ff - 25.0) * (38.0 / 38.0)
        q_roll, hp_roll = sample_clip_frame(fkr_q, fkr_hp, order, clamp(fkr_idx, 7.0, 45.0))

        if f <= 26:
            sp = eval_pchip(spine_pitch_keys, ff)
            hd = eval_pchip(head_pitch_keys, ff)
            ov = {
                "Hips": make_euler_gltf(
                    pitch_deg=eval_pchip(hips_pitch_keys, ff),
                    roll_deg=eval_pchip(hips_roll_keys, ff),
                ),
                "Spine": make_euler_gltf(pitch_deg=sp * 0.35),
                "Spine1": make_euler_gltf(pitch_deg=sp * 0.35),
                "Spine2": make_euler_gltf(pitch_deg=sp * 0.30),
                "Neck": make_euler_gltf(pitch_deg=hd * 0.45),
                "Head": make_euler_gltf(pitch_deg=hd * 0.55),
                "LeftUpLeg": make_euler_gltf(pitch_deg=eval_pchip(l_hip_pitch_keys, ff), roll_deg=5.0),
                "LeftLeg": make_euler_gltf(pitch_deg=eval_pchip(l_knee_keys, ff)),
                "LeftFoot": make_euler_gltf(pitch_deg=eval_pchip(l_foot_keys, ff)),
                "RightUpLeg": make_euler_gltf(pitch_deg=eval_pchip(r_hip_pitch_keys, ff), roll_deg=-5.0),
                "RightLeg": make_euler_gltf(pitch_deg=eval_pchip(r_knee_keys, ff)),
                "RightFoot": make_euler_gltf(pitch_deg=eval_pchip(r_foot_keys, ff)),
                "LeftShoulder": make_euler_gltf(roll_deg=eval_pchip(l_arm_roll_keys, ff) * 0.12),
                "LeftArm": make_euler_gltf(
                    yaw_deg=eval_pchip(l_arm_yaw_keys, ff),
                    roll_deg=eval_pchip(l_arm_roll_keys, ff),
                ),
                "LeftForeArm": make_euler_gltf(yaw_deg=eval_pchip(l_elb_keys, ff)),
                "RightShoulder": make_euler_gltf(roll_deg=eval_pchip(r_arm_roll_keys, ff) * 0.12),
                "RightArm": make_euler_gltf(
                    yaw_deg=eval_pchip(r_arm_yaw_keys, ff),
                    roll_deg=eval_pchip(r_arm_roll_keys, ff),
                ),
                "RightForeArm": make_euler_gltf(yaw_deg=eval_pchip(r_elb_keys, ff)),
            }
            q_dive = apply_world_overlays(rest_local, order, parents, ov)
            open_w = smoothstep(3.0, 9.0, ff)
            for k, fq in open_l.items():
                q_dive[k] = slerp_q(q_dive[k], fq, 0.90 * open_w)
            for k, fq in open_r.items():
                q_dive[k] = slerp_q(q_dive[k], fq, 0.90 * open_w)

            # Feather f00..f03 smoothly out of LockIdle[f00] for a silky zero-snap dive entry!
            w_from_idle = 1.0 - smoothstep(0.0, 3.0, ff)
            q_dive_in = {bn: slerp_q(q_dive[bn], lock_idle_q[bn], w_from_idle) for bn in order}

            # Silky 8-frame C1 transition from Dive-In into Shoulder Roll across f18..f26
            w_to_roll = smoothstep(18.0, 26.0, ff)
            q_body = {bn: slerp_q(q_dive_in[bn], q_roll[bn], w_to_roll) for bn in order}
        else:
            q_body = q_roll

        # Silky 10-frame feather into LockIdle[f00] on the final frames (f53..f63)
        w_end = smoothstep(53.0, float(LAST_FRAME), ff)
        q_final = {bn: slerp_q(q_body[bn], lock_idle_q[bn], w_end) for bn in order}

        # Compute exact Hips height:
        #   - f00..f05: grounded push-off coil (feet pinned Z=0.007m)
        #   - f06..f25: readable airborne dive arc -> silky 8-frame blend into roll height (clamped above floor!)
        #   - f26..f63: flip-kick-recovery's exact verified shoulder-roll & grounded stand-up height
        if f <= 26:
            nom_z = eval_pchip(dive_hips_z_keys, ff)
            apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_final, order, parents, nom_z, deps)
            lf_z, rf_z, lh_z, rh_z = measure_lowest_body(arm, bmap)
            z_floor_safe = nom_z + (0.012 - min(lf_z, rf_z, lh_z, rh_z))
            if f <= 5:
                pin_z = nom_z + (0.007 - min(lf_z, rf_z))
            else:
                w_roll_hp = smoothstep(18.0, 26.0, ff)
                target_z = nom_z * (1.0 - w_roll_hp) + (hp_roll.y * scale_factor) * w_roll_hp
                pin_z = max(target_z, z_floor_safe)
            if f == 0:
                pin_z = lock_idle_hp.y * scale_factor
        else:
            roll_z = hp_roll.y * scale_factor
            idle_z = lock_idle_hp.y * scale_factor
            nom_z = roll_z * (1.0 - w_end) + idle_z * w_end
            if f >= 48:
                apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_final, order, parents, nom_z, deps)
                lf_z, rf_z, _, _ = measure_lowest_body(arm, bmap)
                pin_z = nom_z + (0.007 - min(lf_z, rf_z))
            else:
                pin_z = nom_z
            if f == LAST_FRAME:
                pin_z = idle_z

        frames_q.append(q_final)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((eval_pchip(root_x_keys, ff), 0.0))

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
        "name": "lockDiveRoll",
        "fps": FPS,
        "duration": round(LAST_FRAME / FPS, 5),
        "lastFrame": LAST_FRAME,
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
