"""
Splices the original `backflip-360.json` animation into a 3-phase high-launch acrobatic
Chest-Wrap Corkscrew Drill sequence for Unity (`MoveRollController` + `ProbeFloor`):

1. `lock-air-corkscrew-start.json` (Ball Pose -> Corkscrew Pose, 17 frames / 0.2667s @ 60fps):
   - Spliced from `backflip-360.json` f24.5 (tight tucked acrobatic ball) -> f31.0 (corkscrew layout).
   - Plays during the explosive upward launch, unfolding cleanly out of the ball into the exact
     frame-0 pose & `+Y` spin momentum of the looping corkscrew.

2. `lock-air-corkscrew.json` (Fast Acrobatic Corkscrew Spin Loop, 22 frames / 0.3500s @ 60fps, loop=true):
   - Anchored directly on `backflip-360.json` f31.0's diagonal acrobatic corkscrew silhouette
     (arrow-straight pointed legs, taut hollow-body line, arms tightly X-wrapped across chest).
   - Spins fast and dynamically (`360 deg` in `0.3500s` = `2.86 rev/s`, ~17.1 deg/frame @ 60fps,
     exact `+Y` spin direction of `backflip-360.json`, exact f00 == f21 seamless loop).
   - Loops indefinitely while airborne until kinematic time-to-impact triggers Phase 3.

3. `lock-air-corkscrew-land.json` (Corkscrew -> Open-Out -> Landing Pose -> Recovery, 35 frames / 0.5667s @ 60fps):
   - Spliced from `backflip-360.json` f31.0 -> f52.5:
     * f00..f14 (0.000s..0.2333s, src f31.0..f43.0): Mid-air open-out (arms fling open from chest
       wrap, legs drop underneath to spot floor; neutral Hips.y eases 1.12m -> 1.024m as real
       ballistic root.y reaches the floor right on f14).
     * f14..f20 (0.2333s..0.3333s, src f43.0..f46.0): Grounded touchdown & deep acrobatic landing
       crouch using exact authored grounded Hips.y (1.024m -> 0.623m, feet planted flat on floor).
     * f20..f34 (0.3333s..0.5667s, src f46.0..f52.5): Athletic rebound recovery (cancelFrame=23).

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-lock-air-corkscrew.py
"""
import json
import math
import os
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
SRC_JSON = os.path.join(LOCAL_DATA, "backflip-360.json")
REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")

OUT_START_JSON = os.path.join(LOCAL_DATA, "lock-air-corkscrew-start.json")
OUT_LOOP_JSON = os.path.join(LOCAL_DATA, "lock-air-corkscrew.json")
OUT_LAND_JSON = os.path.join(LOCAL_DATA, "lock-air-corkscrew-land.json")

FPS = 60.0
HIPS_AIR_WORLD_Y = 1.12  # Neutral airborne Hips Y inside Start/Loop/Land-f0; real root.y drives arc!

# Clip frame counts (intervals = frames - 1)
START_INTERVALS = 13     # 14 frames (0..13) -> 0.2167s snappy Ball -> Corkscrew
LOOP_INTERVALS = 12      # 13 frames (0..12) -> 0.2000s per full 360-deg fast acrobatic twist (5.0 rev/s, 30 deg/frame!)
LAND_AIR_INTERVALS = 14  # f00..f14 (0.2333s) -> Corkscrew open-out to foot touchdown (src f31.0 -> f43.0)
LAND_GND_INTERVALS = 20  # f14..f34 (0.3333s) -> Deep landing crouch & rebound (src f43.0 -> f52.5)
LAND_INTERVALS = LAND_AIR_INTERVALS + LAND_GND_INTERVALS  # 34 intervals = 35 frames (0.5667s)
LAND_CANCEL_FRAME = 23   # Opens early cancel right as Niko rises out of the deep crouch

SRC_BALL_F = 24.5
SRC_CORK_F = 31.0
SRC_TOUCHDOWN_F = 43.0
SRC_END_F = 52.5

AX_PITCH = Vector((0.0, 0.0, 1.0))
AX_YAW = Vector((0.0, 1.0, 0.0))
AX_ROLL = Vector((1.0, 0.0, 0.0))


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def smoothstep(t):
    u = clamp(t, 0.0, 1.0)
    return u * u * (3.0 - 2.0 * u)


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


def sample_linear_vec(vecs, t_float):
    n = len(vecs)
    tf = clamp(t_float, 0.0, float(n - 1))
    i0 = int(math.floor(tf))
    if i0 >= n - 1:
        return vecs[-1].copy()
    u = tf - i0
    return vecs[i0].lerp(vecs[i0 + 1], u)


def slerp_q(qa, qb, t):
    q0 = qa.normalized()
    q1 = qb.normalized()
    if q0.dot(q1) < 0.0:
        q1 = -q1
    return q0.slerp(q1, clamp(t, 0.0, 1.0)).normalized()


def slerp_pose(pose_a, pose_b, order, t):
    return {bn: slerp_q(pose_a[bn], pose_b[bn], t) for bn in order}


def apply_local_overlays(q_local, local_overlays):
    out = dict(q_local)
    for bn, dq in local_overlays.items():
        if bn in out:
            out[bn] = (out[bn] @ dq).normalized()
    return out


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
        ("Index",  86.0, 102.0, 72.0,   4.0,  6.0,  4.0,  8.0),
        ("Middle", 90.0, 106.0, 74.0,   4.0,  6.0,  4.0,  2.0),
        ("Ring",   94.0, 108.0, 76.0,   6.0,  8.0,  6.0, -4.0),
        ("Pinky",  98.0, 110.0, 78.0,   8.0, 10.0,  8.0, -8.0),
    ]
    for fn, c1, c2, c3, o1, o2, o3, splay in finger_specs:
        k1 = f"{side}Hand{fn}1"
        k2 = f"{side}Hand{fn}2"
        k3 = f"{side}Hand{fn}3"
        wd[k1] = make_euler_gltf(pitch_deg=s * (c1 * f + o1 * (1.0 - f)), yaw_deg=s * splay * sp)
        wd[k2] = make_euler_gltf(pitch_deg=s * (c2 * f + o2 * (1.0 - f)))
        wd[k3] = make_euler_gltf(pitch_deg=s * (c3 * f + o3 * (1.0 - f)))
    wd[f"{side}HandThumb1"] = make_euler_gltf(
        pitch_deg=s * (36.0 * f - 4.0 * sp),
        yaw_deg=s * (-42.0 * f + 10.0 * sp),
        roll_deg=s * (22.0 * f),
    )
    wd[f"{side}HandThumb2"] = make_euler_gltf(pitch_deg=s * (46.0 * f + 4.0 * (1.0 - f)))
    wd[f"{side}HandThumb3"] = make_euler_gltf(pitch_deg=s * (52.0 * f + 3.0 * (1.0 - f)))
    posed = apply_world_overlays(rest_local, order, parents, wd)
    return {k: posed[k] for k in wd if k in posed}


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
    return order, parents, rest_local, rest_pos, float(data["scaleFactor"])


def load_backflip_tracks(path, order, rest_local):
    with open(path, "r", encoding="utf-8") as f:
        clip = json.load(f)
    bone_map = {bt["name"]: bt for bt in clip["bones"]}
    n_src = len(bone_map["Hips"]["times"])
    per_bone = {}
    for bn in order:
        bt = bone_map.get(bn)
        if bt and bt.get("q"):
            qf = bt["q"]
            per_bone[bn] = [gltf_arr_to_q(qf[i * 4:i * 4 + 4]) for i in range(n_src)]
        else:
            per_bone[bn] = [rest_local[bn].copy() for _ in range(n_src)]
    hp_flat = bone_map["Hips"]["pos"]
    hips_pos = [Vector(hp_flat[i * 3:i * 3 + 3]) for i in range(n_src)]
    return n_src, per_bone, hips_pos


def write_clip_json(out_path, name, source_clip, order, frames_q, frames_hp, cancel_frame=0, extra=None):
    n_out = len(frames_q)
    times = [round(f / FPS, 5) for f in range(n_out)]
    bones_out = []
    for bn in order:
        q_flat = []
        prev = None
        for f in range(n_out):
            q = frames_q[f][bn].normalized()
            if prev is not None and q.dot(prev) < 0.0:
                q = -q
            prev = q
            q_flat.extend(q_to_gltf_arr(q))
        entry = {"name": bn, "times": times, "q": q_flat}
        if bn == "Hips":
            p_flat = []
            for f in range(n_out):
                p = frames_hp[f]
                p_flat.extend([round(p.x, 5), round(p.y, 5), round(p.z, 5)])
            entry["pos"] = p_flat
        bones_out.append(entry)

    out = {
        "name": name,
        "duration": round((n_out - 1) / FPS, 5),
        "source": "Niko Backflip360 3-Phase Splice",
        "sourceClip": source_clip,
        "inplace": True,
        "fps": int(FPS),
        "lastFrame": n_out - 1,
        "cancelFrame": cancel_frame,
        "root": [[0.0, 0.0] for _ in range(n_out)],
        "bones": bones_out,
    }
    if extra:
        out.update(extra)

    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(out, f, separators=(",", ":"))
    print(f"Exported {out_path} ({n_out} frames, {out['duration']:.4f}s @ {int(FPS)}fps, cancelFrame={cancel_frame})")


def build_corkscrew_anchor(per_bone, order, rest_local, flat_l, flat_r):
    """
    Samples the exact acrobatic corkscrew pose at `backflip-360.json` f31.0 (Hips/Spine/straight legs)
    and pairs it with the tight, symmetric X-wrap chest-arm tuck from f29.8 (before the right arm
    begins uncrossing at f31+) so BOTH arms stay locked tight across the chest during fast spins!
    """
    q_cork = {bn: sample_cubic_so3(per_bone[bn], SRC_CORK_F) for bn in order}
    arm_bones = (
        "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand",
        "RightShoulder", "RightArm", "RightForeArm", "RightHand",
    )
    for bn in arm_bones:
        q_cork[bn] = sample_cubic_so3(per_bone[bn], 29.8)

    # Keep f31.0's authentic diagonal corkscrew Hips orientation verbatim so Start->Loop->Land splice seamlessly!
    # Polish limbs for crisp acrobatic form ("drawing an actual acrobatic pose"):
    for shin_bn in ("LeftLeg", "RightLeg"):
        q_cork[shin_bn] = slerp_q(q_cork[shin_bn], rest_local[shin_bn], 0.78)

    q_cork = apply_local_overlays(q_cork, {
        # Crisp hollow-body athletic torso line + dynamic head spot
        "Spine": make_euler_gltf(pitch_deg=5.0),
        "Spine1": make_euler_gltf(pitch_deg=6.0),
        "Spine2": make_euler_gltf(pitch_deg=5.0),
        "Neck": make_euler_gltf(pitch_deg=-10.0),
        "Head": make_euler_gltf(pitch_deg=-10.0),
        # Pointed acrobatic toes & subtle athletic scissors tension
        "LeftFoot": make_euler_gltf(pitch_deg=28.0),
        "RightFoot": make_euler_gltf(pitch_deg=28.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=-3.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=3.0),
        # Tight, crisp symmetric X-wrap across the chest (real tricking/gymnastics twist pull)
        "LeftArm": make_euler_gltf(pitch_deg=10.0, yaw_deg=14.0),
        "RightArm": make_euler_gltf(pitch_deg=10.0, yaw_deg=-14.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=18.0),
        "RightForeArm": make_euler_gltf(pitch_deg=18.0),
    })
    for k, fq in flat_l.items():
        q_cork[k] = slerp_q(q_cork[k], fq, 0.90)
    for k, fq in flat_r.items():
        q_cork[k] = slerp_q(q_cork[k], fq, 0.90)
    return q_cork


def main():
    order, parents, rest_local, rest_pos, scale_factor = load_rest_pose()
    _, per_bone, src_hips_pos = load_backflip_tracks(SRC_JSON, order, rest_local)

    flat_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.0, spread_w=0.14)
    flat_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.0, spread_w=0.14)
    open_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.0, spread_w=0.55)
    open_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.0, spread_w=0.55)

    # Exact shared anchor pose at the Start->Loop and Loop->Land splice seam (src f31.0)
    q_cork_anchor = build_corkscrew_anchor(per_bone, order, rest_local, flat_l, flat_r)
    q_src_cork = {bn: sample_cubic_so3(per_bone[bn], SRC_CORK_F) for bn in order}
    # Per-bone polish delta between raw backflip-360 f31.0 and our crisp acrobatic anchor
    cork_delta = {bn: (q_src_cork[bn].inverted() @ q_cork_anchor[bn]).normalized() for bn in order}

    hips_rest = rest_pos["Hips"]
    hips_air_y_model = HIPS_AIR_WORLD_Y / scale_factor

    # =========================================================================
    # CLIP 1: BALL POSE -> CORKSCREW POSE (lock-air-corkscrew-start.json)
    # Spliced directly from backflip-360.json f24.5 (tight tucked ball) -> f31.0 (corkscrew)
    # =========================================================================
    start_q = []
    start_hp = []
    for f in range(START_INTERVALS + 1):
        u = f / float(START_INTERVALS)
        # Mild snappy ease-in-out so the ball pose clearly registers for ~5 frames before snapping open
        u_src = u * u * (2.2 - 1.2 * u) if u < 1.0 else 1.0
        src_f = SRC_BALL_F + (SRC_CORK_F - SRC_BALL_F) * clamp(u_src, 0.0, 1.0)
        q_f = {bn: sample_cubic_so3(per_bone[bn], src_f) for bn in order}

        # Smoothly blend in the acrobatic corkscrew polish delta across the unfold (0 at ball -> 1 at f16)
        polish_w = smoothstep((u - 0.35) / 0.65)
        if polish_w > 1e-4:
            for bn in order:
                if bn == "Hips":
                    continue  # Hips matches f31.0 verbatim
                dq = Quaternion((1.0, 0.0, 0.0, 0.0)).slerp(cork_delta[bn], polish_w)
                q_f[bn] = (q_f[bn] @ dq).normalized()

        # Accent the tight tucked ball pose slightly during the first third (f0..f5)
        ball_w = math.sin(clamp(u / 0.45, 0.0, 1.0) * math.pi) if u < 0.45 else 0.0
        if ball_w > 1e-4:
            q_f = apply_local_overlays(q_f, {
                "Spine": make_euler_gltf(pitch_deg=-5.0 * ball_w),
                "Spine1": make_euler_gltf(pitch_deg=-6.0 * ball_w),
                "LeftForeArm": make_euler_gltf(pitch_deg=10.0 * ball_w),
                "RightForeArm": make_euler_gltf(pitch_deg=10.0 * ball_w),
            })

        # Guarantee exact frame-end seam match with Loop frame 0!
        if f == START_INTERVALS:
            q_f = {bn: q_cork_anchor[bn].copy() for bn in order}

        start_q.append(q_f)
        start_hp.append(Vector((hips_rest.x, hips_air_y_model, hips_rest.z)))

    write_clip_json(
        OUT_START_JSON,
        "Niko_LockAirCorkscrewStart",
        "Backflip360 f24.5..31.0 (Ball -> Corkscrew Entry)",
        order,
        start_q,
        start_hp,
        cancel_frame=0,
    )

    # =========================================================================
    # CLIP 2: FAST ACROBATIC CORKSCREW SPIN LOOP (lock-air-corkscrew.json)
    # 22 frames (0.3500s) per full 360-deg +Y longitudinal barrel-roll (~2.86 rev/s)
    # =========================================================================
    loop_q = []
    loop_hp = []
    q_hips_anchor = q_cork_anchor["Hips"].copy()
    for f in range(LOOP_INTERVALS + 1):
        u = f / float(LOOP_INTERVALS)  # 0.0 -> 1.0 exact seamless 360-deg loop
        angle = 2.0 * math.pi * u      # +Y spin direction matches backflip-360 f28->f35!

        q_f = {bn: q_cork_anchor[bn].copy() for bn in order}
        q_spin = Quaternion(AX_YAW, angle)
        # Subtle dynamic acrobatic precession (~4 deg) so the spinning body draws a sculpted arc in space
        q_arc = make_euler_gltf(pitch_deg=3.5 * math.sin(angle), roll_deg=3.0 * math.cos(angle))
        q_f["Hips"] = (q_arc @ q_hips_anchor @ q_spin).normalized()

        # Subtle periodic acrobatic breath/spot across the 360-deg spin (0 at u=0 and u=1!)
        s_a = math.sin(angle)
        q_f = apply_local_overlays(q_f, {
            "Spine2": make_euler_gltf(yaw_deg=5.0 * s_a),
            "Head": make_euler_gltf(yaw_deg=10.0 * s_a),
            "LeftUpLeg": make_euler_gltf(pitch_deg=3.5 * s_a),
            "RightUpLeg": make_euler_gltf(pitch_deg=-3.5 * s_a),
        })

        # Exact loop closure f00 == f21 == q_cork_anchor!
        if f == 0 or f == LOOP_INTERVALS:
            q_f = {bn: q_cork_anchor[bn].copy() for bn in order}

        loop_q.append(q_f)
        loop_hp.append(Vector((hips_rest.x, hips_air_y_model, hips_rest.z)))

    write_clip_json(
        OUT_LOOP_JSON,
        "Niko_LockAirCorkscrew",
        "Backflip360 f31.0 Fast Acrobatic 360 Loop (0.20s/rev)",
        order,
        loop_q,
        loop_hp,
        cancel_frame=0,
    )

    # =========================================================================
    # CLIP 3: CORKSCREW -> OPEN-OUT -> LANDING POSE -> RECOVERY (lock-air-corkscrew-land.json)
    # f00..f14 (0.2333s): src f31.0..f43.0 Mid-air arm open-out & leg drop to spot floor
    # f14..f34 (0.3333s): src f43.0..f52.5 Grounded touchdown crouch & athletic spring-up
    # =========================================================================
    land_q = []
    land_hp = []
    touchdown_hips_y_model = sample_linear_vec(src_hips_pos, SRC_TOUCHDOWN_F).y

    for f in range(LAND_INTERVALS + 1):
        if f <= LAND_AIR_INTERVALS:
            u_air = f / float(LAND_AIR_INTERVALS)
            src_f = SRC_CORK_F + (SRC_TOUCHDOWN_F - SRC_CORK_F) * u_air
            # Ease Hips.y from neutral airborne 1.12m (f00) to exact authored touchdown height (f14)
            hy_model = hips_air_y_model + (touchdown_hips_y_model - hips_air_y_model) * smoothstep(u_air)
            # Smoothly unwind the chest-wrap anchor across f00..f08 into the dramatic star open-out
            polish_w = 1.0 - smoothstep(u_air / 0.58)
        else:
            u_gnd = (f - LAND_AIR_INTERVALS) / float(LAND_GND_INTERVALS)
            src_f = SRC_TOUCHDOWN_F + (SRC_END_F - SRC_TOUCHDOWN_F) * u_gnd
            # Exact authored grounded Hips.y so feet remain planted flat on the floor during crouch & rise
            hy_model = sample_linear_vec(src_hips_pos, src_f).y
            polish_w = 0.0

        q_f = {bn: sample_cubic_so3(per_bone[bn], src_f) for bn in order}

        if polish_w > 1e-4:
            for bn in order:
                if bn == "Hips":
                    continue
                dq = Quaternion((1.0, 0.0, 0.0, 0.0)).slerp(cork_delta[bn], polish_w)
                q_f[bn] = (q_f[bn] @ dq).normalized()

        # Dramatic open-finger flare during the mid-air arm spread (around src f35..f39)
        if 34.0 <= src_f <= 41.0:
            flare_w = math.sin(clamp((src_f - 34.0) / 7.0, 0.0, 1.0) * math.pi)
            for k, fq in open_l.items():
                q_f[k] = slerp_q(q_f[k], fq, 0.70 * flare_w)
            for k, fq in open_r.items():
                q_f[k] = slerp_q(q_f[k], fq, 0.70 * flare_w)

        # Exact frame-0 match to Loop seam!
        if f == 0:
            q_f = {bn: q_cork_anchor[bn].copy() for bn in order}

        land_q.append(q_f)
        land_hp.append(Vector((hips_rest.x, hy_model, hips_rest.z)))

    write_clip_json(
        OUT_LAND_JSON,
        "Niko_LockAirCorkscrewLand",
        "Backflip360 f31.0..52.5 (Corkscrew Open-Out -> Land Crouch -> Recovery)",
        order,
        land_q,
        land_hp,
        cancel_frame=LAND_CANCEL_FRAME,
        extra={"touchdownFrame": LAND_AIR_INTERVALS},
    )


if __name__ == "__main__":
    main()
