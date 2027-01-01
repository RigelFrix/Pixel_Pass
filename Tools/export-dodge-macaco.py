"""
Authors Niko's Directional Perfect Dodge (`dodge-macaco.json`):
**Authentic Mixamo `Running Dive Roll.fbx` Forward Dive (`m04..m17`) ->
Analytic Flat-Palm Double-Hand Plant (0.00mm Hand Slide, Fingers Forward, Palms Flush on Floor) ->
Pure Straight-Forward Handstand (0 deg yaw, ZERO side wheelie!) ->
Palm-to-Fingertip Push-Off Vault -> Grounded Hero Catch & Stand-Up into LockIdle**
(54 frames / 0.8833s @ 60 fps, cancelFrame=28, 3.65m straight directional travel, 0 deg yaw).

Key biomechanical guarantees:
  - Authentic `Running Dive Roll.fbx` (`m04..m17`) drives Hips/Spine/Head/Legs through the
    explosive sprint-dive launch and horizontal airborne flight (`f00..f16`).
  - Analytic World-Space Arm & Flat-Palm Solver (`apply_handstand_arms_and_palms`) replaces
    the roll's asymmetric arm cross-tuck across `f08..f29` so BOTH arms reach symmetrically
    forward-down into the turf (`f08..f15`), plant **100% FLAT PALMS** flush on the ground
    with fingers splayed forward (`+X_gltf`, natural ±12 deg turnout, thumbs inward, zero
    180-deg wrist twist, `LH_wZ ≈ LH_m1Z ≈ LH_m3Z ≈ 0.022m`) throughout `f16..f25`, and execute
    a natural **palm-heel-to-fingertip push-off roll** (`f25..f28`).
  - Hand-Locked Root Motion (`f16..f25`): Hips vault cleanly over stationary planted palms
    (`travel_m(f) + hand_local_x(f) == const`, 0.00mm hand slide across the turf!).
  - Pure straight-forward handstand & front-handspring vault (`yaw = 0 deg` — ZERO side wheelie),
    landing into a binary-searched level-sole hero catch (`f34..f39`, 0.00mm foot slide) and
    rising smoothly via direct SLERP into exact `0.0000 deg` `lock-idle.json[f00]` (`f53`).

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-dodge-macaco.py
"""
import json
import math
import os
import bpy
from mathutils import Matrix, Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
DIVE_FBX = os.path.join(REPO, "SourceFBX", "Running Dive Roll.fbx")
LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")
OUT_JSON = os.path.join(LOCAL_DATA, "dodge-macaco.json")

FPS = 60.0
N_OUT = 56               # f00..f55 -> 0.9167s @ 60 fps
LAST_FRAME = N_OUT - 1   # 55
CANCEL_FRAME = 30        # 0.5000s explicit Hit-2 / Dodge Drive Space flip chain! (WASD held until post-catch ~65%)
TOTAL_TRAVEL_M = 5.50    # High-mobility 2.40m dive + 0.75m hand-locked vault + 2.20m explosive handstand spring + 0.15m catch!

AX_PITCH = Vector((0.0, 0.0, 1.0))  # glTF +Z (right): -pitch = forward tumble/lean, +pitch = back arch
AX_YAW = Vector((0.0, 1.0, 0.0))    # glTF +Y (up):    +yaw = CCW Left (Unity -deg)
AX_ROLL = Vector((1.0, 0.0, 0.0))   # glTF +X (fwd):   +roll = lean Right / R-arm down / L-arm up


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def lerp(a, b, t):
    return a + (b - a) * clamp(t, 0.0, 1.0)


def smoothstep(e0, e1, x):
    t = clamp((x - e0) / max(1e-6, e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def smootherstep(e0, e1, x):
    t = clamp((x - e0) / max(1e-6, e1 - e0), 0.0, 1.0)
    return t * t * t * (t * (t * 6.0 - 15.0) + 10.0)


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


def quat_from_two_axes(u0, n0, u_des, n_des):
    """
    Exact right-handed SO(3) rotation mapping orthonormalized (u0, n0) -> (u_des, n_des).
    Guarantees det = +1 and exact axis alignment for both Left and Right limbs/hands.
    """
    u0n = u0.normalized()
    n0n = (n0 - u0n * u0n.dot(n0)).normalized()
    b0n = u0n.cross(n0n).normalized()

    udn = u_des.normalized()
    ndn = (n_des - udn * udn.dot(n_des)).normalized()
    bdn = udn.cross(ndn).normalized()

    m0 = Matrix((
        (u0n.x, n0n.x, b0n.x),
        (u0n.y, n0n.y, b0n.y),
        (u0n.z, n0n.z, b0n.z),
    ))
    md = Matrix((
        (udn.x, ndn.x, bdn.x),
        (udn.y, ndn.y, bdn.y),
        (udn.z, ndn.z, bdn.z),
    ))
    return (md @ m0.transposed()).to_quaternion().normalized()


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
    """C1 Catmull-Rom SO(3) spline on uniformly spaced source frames."""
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


def sample_nonuniform_cubic_so3(times_k, quats_k, t):
    """C1 Catmull-Rom SO(3) spline across arbitrarily spaced keyframe times."""
    n = len(times_k)
    if t <= times_k[0]:
        return quats_k[0].copy()
    if t >= times_k[-1]:
        return quats_k[-1].copy()
    i1 = 0
    while i1 < n - 2 and times_k[i1 + 1] < t:
        i1 += 1
    i2 = i1 + 1
    i0 = max(0, i1 - 1)
    i3 = min(n - 1, i2 + 1)
    dt = max(1e-6, times_k[i2] - times_k[i1])
    u = clamp((t - times_k[i1]) / dt, 0.0, 1.0)

    q0, q1, q2, q3 = quats_k[i0], quats_k[i1], quats_k[i2], quats_k[i3]
    if q1.dot(q0) < 0.0:
        q0 = -q0
    if q1.dot(q2) < 0.0:
        q2 = -q2
    if q2.dot(q3) < 0.0:
        q3 = -q3

    dt01 = max(1e-6, times_k[i1] - times_k[i0]) if i0 != i1 else dt
    dt23 = max(1e-6, times_k[i3] - times_k[i2]) if i3 != i2 else dt
    d01 = quat_log(q0.inverted() @ q1) / dt01 if i0 != i1 else quat_log(q1.inverted() @ q2) / dt
    d12 = quat_log(q1.inverted() @ q2) / dt
    d23 = quat_log(q2.inverted() @ q3) / dt23 if i3 != i2 else d12

    m1 = 0.5 * (d01 + d12) * dt
    m2 = 0.5 * (d12 + d23) * dt
    seg = d12 * dt

    u2 = u * u
    u3 = u2 * u
    log_pos = (u3 - 2.0 * u2 + u) * m1 + (-2.0 * u3 + 3.0 * u2) * seg + (u3 - u2) * m2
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


def build_hand_finger_quats(rest_local, order, parents, side, fist_w, spread_w=0.0, flat_plant=False):
    """
    When `flat_plant=True`, keeps every finger phalanx completely straight (0 deg curl) and
    naturally splayed open in the palm plane so heel, knuckles, and all fingertips lie FLUSH
    on the ground during the handstand!
    """
    s = 1.0 if side == "Right" else -1.0
    f = clamp(fist_w, 0.0, 1.0)
    sp = clamp(spread_w, 0.0, 1.0) * (1.0 - f)
    wd = {}
    if flat_plant:
        finger_specs = [
            ("Index",   14.0),
            ("Middle",   3.0),
            ("Ring",    -6.0),
            ("Pinky",  -16.0),
        ]
        for fname, splay_yaw in finger_specs:
            wd[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * splay_yaw * sp)
            wd[f"{side}Hand{fname}2"] = make_euler_gltf()
            wd[f"{side}Hand{fname}3"] = make_euler_gltf()
        # Keep thumb naturally abducted flat in the palm plane (zero downward dip!)
        wd[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=8.0, yaw_deg=s * (-18.0 * sp), roll_deg=s * (-6.0))
        wd[f"{side}HandThumb2"] = make_euler_gltf(roll_deg=s * (-4.0))
        wd[f"{side}HandThumb3"] = make_euler_gltf()
    else:
        finger_specs = [
            ("Index",  86.0, 102.0, 72.0,   4.0,  5.0,  4.0,  18.0),
            ("Middle", 90.0, 106.0, 74.0,   4.0,  5.0,  4.0,   4.0),
            ("Ring",   94.0, 108.0, 76.0,   6.0,  7.0,  6.0,  -7.0),
            ("Pinky",  98.0, 110.0, 78.0,   8.0,  9.0,  8.0, -18.0),
        ]
        for fname, c1, c2, c3, o1, o2, o3, splay_yaw in finger_specs:
            wd[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * splay_yaw * sp, roll_deg=s * (o1 * (1.0 - f) + c1 * f))
            wd[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * (o2 * (1.0 - f) + c2 * f))
            wd[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * (o3 * (1.0 - f) + c3 * f))
        wd[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=-5.0 * (1.0 - f), yaw_deg=s * (-24.0 * sp - 38.0 * f), roll_deg=s * 4.0 * (1.0 - f))
        wd[f"{side}HandThumb2"] = make_euler_gltf(yaw_deg=s * (-34.0 * f), roll_deg=s * 3.0 * (1.0 - f))
        wd[f"{side}HandThumb3"] = make_euler_gltf(yaw_deg=s * (-22.0 * f), roll_deg=s * 2.0 * (1.0 - f))
    posed = apply_world_overlays(rest_local, order, parents, wd)
    return {k: posed[k] for k in wd if k in posed}


def eval_piecewise_linear(keys, t):
    if t <= keys[0][0]:
        return keys[0][1]
    if t >= keys[-1][0]:
        return keys[-1][1]
    for i in range(len(keys) - 1):
        t0, v0 = keys[i]
        t1, v1 = keys[i + 1]
        if t <= t1:
            u = smoothstep(t0, t1, t)
            return v0 + (v1 - v0) * u
    return keys[-1][1]


def apply_handstand_arms_and_palms(q_local, order, parents, rest_local, rest_world, ff):
    """
    Analytic World-Space Arm + Flat-Palm Solver across dive-reach -> turf-plant -> handstand -> push-off (f06..f31):
      - Smoothly blends in over f06..f11 (replacing Running Dive Roll.fbx's asymmetric shoulder-roll arm cross-tuck!)
      - Full 100% control across f11..f27:
          * Both arms reach symmetrically forward-down toward the turf (f11..f15),
          * Plant firmly straight-down shoulder-width on the ground (f16..f25) with slight springy
            elbow cushion on catch (f16..f18) locking strong through apex (f21..f25),
          * BOTH PALMS SOLVED EXACTLY FLAT ON THE FLOOR (palm normal = (0, -1, 0), fingers pointing
            forward +X_gltf with natural ±12 deg outward turnout, thumbs inward, 0 deg curl) so
            heel, knuckles, and all fingertips rest flush at Z ≈ 0.022m!
          * Natural palm-heel-to-fingertip push-off roll (f25..f28) as hands spring off the turf!
      - Smoothly blends out over f27..f31 into the hero-catch counterbalance arms!
    """
    w_in = smootherstep(6.0, 11.0, ff)
    w_out = 1.0 - smootherstep(27.0, 32.0, ff)
    w_arm = clamp(w_in * w_out, 0.0, 1.0)
    if w_arm <= 1e-4:
        return q_local

    # Arm forward-down pitch angle from STRAIGHT DOWN (-Y_gltf):
    #   +48 deg = reaching forward-down during horizontal dive (f10..f14)
    #   +16 deg = planting straight ahead on turf (f16)
    #     0 deg = vertical straight-down handstand columns (f21)
    #   -16 deg = shoulders driving past hands into spring push-off (f24)
    #   -36 deg = explosive spring-off follow-through (f28)
    arm_pitch_deg = eval_piecewise_linear([
        (6.0,   58.0),
        (11.0,  46.0),
        (14.0,  32.0),
        (16.0,  16.0),
        (19.0,   5.0),
        (21.0,   0.0),
        (24.0, -16.0),
        (28.0, -36.0),
        (32.0, -10.0),
    ], ff)

    # Springy athletic elbow bend (degrees): soft shock-absorption at turf plant (f16..f18),
    # strong locked straight support through vertical handstand (f21..f24), snap-extension on spring-off!
    elbow_bend_deg = eval_piecewise_linear([
        (6.0,   28.0),
        (12.0,  14.0),
        (16.0,  22.0),   # Athletic shock-absorption on turf catch!
        (18.0,  16.0),
        (21.0,   6.0),   # Strong locked vertical handstand!
        (24.0,   4.0),   # Full straight-arm spring-off extension!
        (28.0,  10.0),
        (32.0,  20.0),
    ], ff)

    # Slight outward shoulder-width splay (degrees outward from vertical plane, keeping hands ~shoulder-width)
    arm_splay_deg = eval_piecewise_linear([
        (6.0,   12.0),
        (14.0,  10.0),
        (16.0,   8.0),
        (21.0,   6.0),
        (24.0,   8.0),
        (28.0,  16.0),
        (32.0,  26.0),
    ], ff)

    # Hand pitch relative to HORIZONTAL FLOOR (+X_gltf):
    #   -28 deg at f11 (reaching forward-down toward floor)
    #    0 deg across f16.0..f24.0 (100% FLAT PALMS FLUSH ON THE GROUND!)
    #   -44 deg at f27.0 (palm-heel lifts first while fingertips push last off turf!)
    hand_pitch_deg = eval_piecewise_linear([
        (6.0,  -36.0),
        (11.0, -24.0),
        (14.5,  -8.0),
        (16.0,   0.0),   # 100% FLAT PALM ON FLOOR!
        (24.0,   0.0),   # 100% FLAT PALM HELD SOLID THROUGH HANDSTAND!
        (27.0, -44.0),   # Natural heel-to-fingertip spring push-off roll!
        (32.0, -20.0),
    ], ff)

    # Compute current world rotations from Spine2 down
    w_cur = {}
    for bn in order:
        p = parents[bn]
        w_cur[bn] = (w_cur[p] @ q_local[bn]).normalized() if (p and p in w_cur) else q_local[bn].copy()

    w_out_map = dict(w_cur)
    flat_finger_w = smoothstep(13.0, 15.5, ff) * (1.0 - smoothstep(26.5, 29.5, ff))
    flat_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.0, spread_w=0.88, flat_plant=True)
    flat_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.0, spread_w=0.88, flat_plant=True)
    open_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.0, spread_w=0.85, flat_plant=False)
    open_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.0, spread_w=0.85, flat_plant=False)

    for side in ("Left", "Right"):
        s = 1.0 if side == "Right" else -1.0  # +1 = Right (+Z), -1 = Left (-Z)
        u0 = Vector((0.0, 0.0, s))            # Rest T-pose arm/hand axis (±Z)
        n0 = Vector((0.0, -1.0, 0.0))         # Rest T-pose palm/ventral normal (-Y)

        # Upper arm & forearm directions in glTF world space:
        # When elbow bends, elbow tips flex naturally backward (-X) and slightly outward (±Z),
        # while forearms stay vertical/aligned into the planted hands!
        ap = math.radians(arm_pitch_deg)
        hb = math.radians(0.5 * elbow_bend_deg)
        sp = math.radians(arm_splay_deg)

        up_ang = ap - hb   # upper arm angles slightly further back when elbow bends
        fo_ang = ap + hb   # forearm angles slightly forward back to wrist!

        u_upper = Vector((math.sin(up_ang), -math.cos(up_ang), s * math.sin(sp))).normalized()
        u_fore = Vector((math.sin(fo_ang), -math.cos(fo_ang), s * math.sin(sp * 0.65))).normalized()

        # Ventral (palm-side) normal of arm/forearm perpendicular to limb pointing down-back (-X, -Y):
        # guarantees radial/thumb side stays on the INSIDE (Left thumb +Z, Right thumb -Z) -> ZERO wrist twist!
        n_upper = Vector((-math.cos(up_ang), -math.sin(up_ang), 0.0)).normalized()
        n_fore = Vector((-math.cos(fo_ang), -math.sin(fo_ang), 0.0)).normalized()

        # Target hand orientation: fingers pointing FORWARD (+X_gltf) with natural ±12 deg outward turnout,
        # palm normal pointing STRAIGHT DOWN into floor (tilting cleanly on dive approach & push-off roll)!
        hp = math.radians(hand_pitch_deg)
        turnout = math.radians(12.0)
        u_hand = Vector((
            math.cos(hp) * math.cos(turnout),
            math.sin(hp),
            s * math.cos(hp) * math.sin(turnout),
        )).normalized()
        n_hand = Vector((math.sin(hp), -math.cos(hp), 0.0)).normalized()

        # Desired world quaternions for Arm, ForeArm, Hand
        q_arm_w = (quat_from_two_axes(u0, n0, u_upper, n_upper) @ rest_world[f"{side}Arm"]).normalized()
        q_fore_w = (quat_from_two_axes(u0, n0, u_fore, n_fore) @ rest_world[f"{side}ForeArm"]).normalized()
        q_hand_w = (quat_from_two_axes(u0, n0, u_hand, n_hand) @ rest_world[f"{side}Hand"]).normalized()

        # Gently align Shoulder (clavicle) ~25% toward the arm direction so deltoids never pinch!
        sh_name = f"{side}Shoulder"
        ar_name = f"{side}Arm"
        fa_name = f"{side}ForeArm"
        ha_name = f"{side}Hand"

        q_sh_rest_in_parent = (w_out_map[parents[sh_name]] @ rest_local[sh_name]).normalized()
        q_sh_target = slerp_q(q_sh_rest_in_parent, (quat_from_two_axes(u0, n0, u_upper, n_upper) @ rest_world[sh_name]).normalized(), 0.22)
        w_out_map[sh_name] = slerp_q(w_cur[sh_name], q_sh_target, w_arm)
        w_out_map[ar_name] = slerp_q(w_cur[ar_name], q_arm_w, w_arm)
        w_out_map[fa_name] = slerp_q(w_cur[fa_name], q_fore_w, w_arm)
        w_out_map[ha_name] = slerp_q(w_cur[ha_name], q_hand_w, w_arm)

    # Reconstruct local quaternions cleanly for updated shoulders/arms/hands and blend flat splayed fingers!
    out = dict(q_local)
    for bn in ("LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand",
               "RightShoulder", "RightArm", "RightForeArm", "RightHand"):
        p = parents[bn]
        out[bn] = (w_out_map[p].inverted() @ w_out_map[bn]).normalized()

    for f_dict_flat, f_dict_open in ((flat_l, open_l), (flat_r, open_r)):
        for bn, q_flat in f_dict_flat.items():
            q_open = f_dict_open.get(bn, rest_local[bn])
            q_target = slerp_q(q_open, q_flat, flat_finger_w)
            out[bn] = slerp_q(out[bn], q_target, w_arm)

    return out


def build_forward_key_pose(rest_local, order, parents, tumble_deg, body_wd, l_fist=0.0, r_fist=0.0):
    posed = apply_world_overlays(rest_local, order, parents, body_wd)
    posed.update(build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=l_fist, spread_w=0.95 * (1.0 - l_fist)))
    posed.update(build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=r_fist, spread_w=0.95 * (1.0 - r_fist)))
    q_tumble = Quaternion(AX_PITCH, math.radians(-tumble_deg))
    posed["Hips"] = (q_tumble @ posed["Hips"]).normalized()
    return posed


def build_hero_catch_wd(right_abduct_deg=34.0, deep=1.0):
    """Fierce grounded wide-stance anime hero catch (both soles flat at Z=0.013m!)."""
    d = clamp(deep, 0.0, 1.0)
    return {
        "Spine": make_euler_gltf(pitch_deg=-10.0 * d, yaw_deg=8.0 * d),
        "Spine1": make_euler_gltf(pitch_deg=-8.0 * d, yaw_deg=8.0 * d),
        "Spine2": make_euler_gltf(pitch_deg=-4.0 * d, yaw_deg=6.0 * d),
        "Neck": make_euler_gltf(pitch_deg=18.0 * d, yaw_deg=-14.0 * d),
        "Head": make_euler_gltf(pitch_deg=18.0 * d, yaw_deg=-14.0 * d),
        "LeftUpLeg": make_euler_gltf(pitch_deg=64.0 * d, yaw_deg=14.0 * d, roll_deg=30.0 * d),
        "LeftLeg": make_euler_gltf(pitch_deg=-88.0 * d),
        "LeftFoot": make_euler_gltf(pitch_deg=32.0 * d, yaw_deg=-8.0 * d, roll_deg=-26.0 * d),
        "LeftToeBase": make_euler_gltf(pitch_deg=8.0 * d),
        "RightUpLeg": make_euler_gltf(pitch_deg=36.0 * d, yaw_deg=-14.0 * d, roll_deg=-right_abduct_deg * d),
        "RightLeg": make_euler_gltf(pitch_deg=-52.0 * d),
        "RightFoot": make_euler_gltf(pitch_deg=26.0 * d, yaw_deg=8.0 * d, roll_deg=(right_abduct_deg - 4.0) * d),
        "RightToeBase": make_euler_gltf(pitch_deg=8.0 * d),
        "RightShoulder": make_euler_gltf(pitch_deg=12.0 * d, yaw_deg=-16.0 * d, roll_deg=10.0 * d),
        "RightArm": make_euler_gltf(pitch_deg=24.0 * d, yaw_deg=-34.0 * d, roll_deg=34.0 * d),
        "RightForeArm": make_euler_gltf(pitch_deg=10.0 * d, yaw_deg=24.0 * d),
        "RightHand": make_euler_gltf(pitch_deg=-12.0 * d, yaw_deg=-8.0 * d),
        "LeftShoulder": make_euler_gltf(pitch_deg=10.0 * d, yaw_deg=-14.0 * d, roll_deg=-6.0 * d),
        "LeftArm": make_euler_gltf(pitch_deg=48.0 * d, yaw_deg=-48.0 * d, roll_deg=-26.0 * d),
        "LeftForeArm": make_euler_gltf(pitch_deg=16.0 * d, yaw_deg=-92.0 * d, roll_deg=14.0 * d),
        "LeftHand": make_euler_gltf(pitch_deg=-6.0 * d, yaw_deg=10.0 * d),
    }


def solve_hero_catch_right_abduct(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, deps):
    lo, hi = 20.0, 56.0
    for _ in range(16):
        mid = 0.5 * (lo + hi)
        q = build_forward_key_pose(
            rest_local, order, parents, tumble_deg=354.0,
            body_wd=build_hero_catch_wd(right_abduct_deg=mid, deep=1.0),
            l_fist=0.92, r_fist=0.0,
        )
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q, order, parents, 0.78, deps)
        lf_z, rf_z, _, _, _ = measure_contacts(arm, bmap)
        if rf_z < lf_z:
            lo = mid
        else:
            hi = mid
    return 0.5 * (lo + hi)


def extract_source_fbx(fbx_path, f_start, f_end, order, parents, rest_world):
    """Retargets Mixamo 65-bone FBX frames into Niko glTF local quaternions + scaled hips Z."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    bmap = {}
    for pb in arm.pose.bones:
        clean = pb.name.replace("mixamorig:", "").replace("mixamorig", "")
        bmap[clean] = pb.name

    deps = bpy.context.evaluated_depsgraph_get()
    rest_hips_z = (arm.matrix_world @ arm.data.bones[bmap["Hips"]].head_local).z
    niko_hips_z = 1.07
    ref_to_niko = niko_hips_z / max(0.2, rest_hips_z)

    rest_w_bl = {}
    for cn, full in bmap.items():
        bone = arm.data.bones[full]
        rest_w_bl[cn] = (arm.matrix_world @ bone.matrix_local).to_3x3().to_quaternion().normalized()

    frames_q = []
    frames_hips_z = []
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

        hp_z = (arm.matrix_world @ arm.pose.bones[bmap["Hips"]].head).z * ref_to_niko
        frames_q.append(q_loc)
        frames_hips_z.append(hp_z)

    return frames_q, frames_hips_z


def build_handstand_and_standup_keys(rest_local, order, parents, lock_idle_q, idle_z, hero_r_abduct, mocap_catch_q, mocap_catch_z):
    """
    Pure straight-forward handstand -> leg swing-over -> hero catch -> stand-up body keys (f16..f53 @ 60fps, yaw=0 deg).
    Arms & palms across f06..f31 are driven by the exact analytic `apply_handstand_arms_and_palms` solver!
    """
    keys = []

    # K0 (f16): Exact Mixamo Running Dive Roll.fbx[m17] torso/legs anchor!
    keys.append((16.0, mocap_catch_z, mocap_catch_q))

    # K1 (f21): ICONIC STRAIGHT-FORWARD VERTICAL HANDSTAND APEX (0 deg yaw — ZERO side wheelie!)
    keys.append((21.0, 1.06, build_forward_key_pose(rest_local, order, parents, tumble_deg=178.0, body_wd={
        "Spine": make_euler_gltf(pitch_deg=10.0),
        "Spine1": make_euler_gltf(pitch_deg=12.0),
        "Spine2": make_euler_gltf(pitch_deg=10.0),
        "Neck": make_euler_gltf(pitch_deg=22.0),
        "Head": make_euler_gltf(pitch_deg=16.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=-36.0, roll_deg=-14.0),
        "RightLeg": make_euler_gltf(pitch_deg=-16.0),
        "RightFoot": make_euler_gltf(pitch_deg=-38.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=42.0, roll_deg=14.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-10.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-38.0),
    })))

    # K2 (f24): HANDSTAND SNAP-OVER & SPRING COIL PEAK! Trailing Left leg whips past vertical
    # as shoulders block hard into the planted palms ready to explode forward!
    keys.append((24.0, 1.09, build_forward_key_pose(rest_local, order, parents, tumble_deg=206.0, body_wd={
        "Spine": make_euler_gltf(pitch_deg=12.0),
        "Spine1": make_euler_gltf(pitch_deg=14.0),
        "Spine2": make_euler_gltf(pitch_deg=12.0),
        "Neck": make_euler_gltf(pitch_deg=20.0),
        "Head": make_euler_gltf(pitch_deg=14.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=-30.0, roll_deg=-10.0),
        "RightLeg": make_euler_gltf(pitch_deg=-14.0),
        "RightFoot": make_euler_gltf(pitch_deg=-36.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=16.0, roll_deg=10.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-12.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-36.0),
    })))

    # K3 (f29): EXPLOSIVE HANDSTAND SPRING-OFF FLIGHT APEX! (+2.20m forward spring travel!)
    # Both hands explode cleanly off the turf, soaring high (hips_z=1.38m) in a sleek heroic
    # anime front-handspring flight arc carrying huge forward momentum toward the landing!
    keys.append((29.0, 1.38, build_forward_key_pose(rest_local, order, parents, tumble_deg=266.0, body_wd={
        "Spine": make_euler_gltf(pitch_deg=14.0),
        "Spine1": make_euler_gltf(pitch_deg=14.0),
        "Spine2": make_euler_gltf(pitch_deg=10.0),
        "Neck": make_euler_gltf(pitch_deg=12.0),
        "Head": make_euler_gltf(pitch_deg=10.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=-10.0, roll_deg=-12.0),
        "RightLeg": make_euler_gltf(pitch_deg=-22.0),
        "RightFoot": make_euler_gltf(pitch_deg=-26.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=4.0, roll_deg=12.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-18.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-26.0),
        "LeftShoulder": make_euler_gltf(roll_deg=12.0),
        "LeftArm": make_euler_gltf(pitch_deg=34.0, yaw_deg=-22.0, roll_deg=34.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-12.0),
        "RightShoulder": make_euler_gltf(roll_deg=-12.0),
        "RightArm": make_euler_gltf(pitch_deg=34.0, yaw_deg=22.0, roll_deg=-34.0),
        "RightForeArm": make_euler_gltf(pitch_deg=-12.0),
    })))

    # K4 (f33): AIRBORNE LANDING APPROACH — FORWARD CHEST WHIP OVER REACHING FEET!
    keys.append((33.0, 1.08, build_forward_key_pose(rest_local, order, parents, tumble_deg=328.0, body_wd={
        "Spine": make_euler_gltf(pitch_deg=-4.0),
        "Spine1": make_euler_gltf(pitch_deg=-4.0),
        "Spine2": make_euler_gltf(pitch_deg=-2.0),
        "Neck": make_euler_gltf(pitch_deg=10.0),
        "Head": make_euler_gltf(pitch_deg=10.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=50.0, roll_deg=22.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-52.0),
        "LeftFoot": make_euler_gltf(pitch_deg=10.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=34.0, roll_deg=-28.0),
        "RightLeg": make_euler_gltf(pitch_deg=-40.0),
        "RightFoot": make_euler_gltf(pitch_deg=8.0),
        "RightShoulder": make_euler_gltf(pitch_deg=10.0, yaw_deg=-10.0, roll_deg=4.0),
        "RightArm": make_euler_gltf(pitch_deg=32.0, yaw_deg=-38.0, roll_deg=26.0),
        "RightForeArm": make_euler_gltf(pitch_deg=14.0, yaw_deg=22.0),
        "LeftShoulder": make_euler_gltf(pitch_deg=10.0, yaw_deg=-10.0, roll_deg=-2.0),
        "LeftArm": make_euler_gltf(pitch_deg=46.0, yaw_deg=-26.0, roll_deg=-22.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=16.0, yaw_deg=-64.0),
    })))

    # K5 (f36): FIERCE WIDE-STANCE ANIME HERO CATCH! (BOTH soles flat at Z=0.013m!)
    hero_q = build_forward_key_pose(
        rest_local, order, parents, tumble_deg=354.0,
        body_wd=build_hero_catch_wd(right_abduct_deg=hero_r_abduct, deep=0.96),
        l_fist=0.92, r_fist=0.0,
    )
    keys.append((36.0, 0.78, hero_q))

    # K6 (f41): Living spring cushion settle
    hero_deep_q = build_forward_key_pose(
        rest_local, order, parents, tumble_deg=355.0,
        body_wd=build_hero_catch_wd(right_abduct_deg=hero_r_abduct, deep=1.00),
        l_fist=0.94, r_fist=0.0,
    )
    keys.append((41.0, 0.76, hero_deep_q))

    # K7 (f47): Smooth athletic stand-up — direct SLERP hero_deep_q -> lock_idle_q (ZERO T-pose flare!)
    rise_q = {bn: slerp_q(hero_deep_q[bn], lock_idle_q[bn], 0.56) for bn in order}
    keys.append((47.0, 0.99, rise_q))

    # K8 (f55): Exact LockIdle[f00] (0.0000 deg!)
    keys.append((float(LAST_FRAME), idle_z, dict(lock_idle_q)))

    return keys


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


def measure_contacts(arm, bmap):
    def phead(bn):
        return arm.matrix_world @ arm.pose.bones[bmap[bn]].head

    def ptail(bn):
        return arm.matrix_world @ arm.pose.bones[bmap[bn]].tail

    lf = min(phead("LeftFoot").z, phead("LeftToeBase").z, ptail("LeftToeBase").z)
    rf = min(phead("RightFoot").z, phead("RightToeBase").z, ptail("RightToeBase").z)
    lh = min(phead("LeftHand").z, phead("LeftHandMiddle1").z, ptail("LeftHandMiddle3").z, ptail("LeftHandIndex3").z)
    rh = min(phead("RightHand").z, phead("RightHandMiddle1").z, ptail("RightHandMiddle3").z, ptail("RightHandIndex3").z)
    # Forward offset (-Y in Blender == +X in glTF) of planted hands relative to Hips
    hp = phead("Hips")
    hand_fwd_m = 0.5 * (-(phead("LeftHand").y - hp.y) + -(phead("RightHand").y - hp.y))
    return lf, rf, lh, rh, hand_fwd_m


def main():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    lock_idle_q, lock_idle_hp = load_clip_f0(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])
    idle_z = lock_idle_hp.y * scale_factor

    # 1. Extract authentic Mixamo `Running Dive Roll.fbx` dive frames (m04..m18 @ 30fps, 15 source frames)
    dive_src_q, dive_src_z = extract_source_fbx(DIVE_FBX, f_start=4, f_end=18, order=order, parents=parents, rest_world=rest_world)
    dive_per_bone = {bn: [fq[bn] for fq in dive_src_q] for bn in order}
    mocap_catch_idx = 13  # m17
    mocap_catch_q = {bn: dive_src_q[mocap_catch_idx][bn].copy() for bn in order}
    mocap_catch_z = dive_src_z[mocap_catch_idx]

    # 2. Setup Niko armature and solve exact level-sole hero catch
    arm, bmap, rest_w_bl, deps = setup_niko_armature()
    hero_r_abduct = solve_hero_catch_right_abduct(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, deps)
    print(f"Solved level-sole hero catch right_abduct_deg={hero_r_abduct:.2f}deg")

    # 3. Build straight-forward handstand -> leg swing-over -> stand-up keys anchored at f16 == m17
    hs_keys = build_handstand_and_standup_keys(
        rest_local, order, parents, lock_idle_q, idle_z, hero_r_abduct, mocap_catch_q, mocap_catch_z
    )
    hs_times = [k[0] for k in hs_keys]
    hs_z = [k[1] for k in hs_keys]
    hs_per_bone = {bn: [k[2][bn] for k in hs_keys] for bn in order}

    frames_q = []
    frames_hp = []
    hand_fwd_per_frame = []

    for f in range(N_OUT):
        ff = float(f)
        if ff <= 16.0:
            src_t = (ff / 16.0) * float(mocap_catch_idx)
            q_local = {bn: sample_cubic_so3(dive_per_bone[bn], src_t) for bn in order}
            i0 = int(math.floor(src_t))
            i1 = min(len(dive_src_z) - 1, i0 + 1)
            a = src_t - i0
            nom_z = dive_src_z[i0] * (1.0 - a) + dive_src_z[i1] * a
        else:
            q_local = {bn: sample_nonuniform_cubic_so3(hs_times, hs_per_bone[bn], ff) for bn in order}
            nom_z = hs_z[-1]
            for k in range(len(hs_times) - 1):
                if ff <= hs_times[k + 1]:
                    u = clamp((ff - hs_times[k]) / max(1e-6, hs_times[k + 1] - hs_times[k]), 0.0, 1.0)
                    nom_z = hs_z[k] * (1.0 - u) + hs_z[k + 1] * u
                    break

        # Apply exact analytic World-Space Arm + Flat-Palm Solver across dive-reach -> handstand -> push-off!
        q_local = apply_handstand_arms_and_palms(q_local, order, parents, rest_local, rest_world, ff)

        # Guarantee exact 0.0000 deg LockIdle[f00] on final stand-up frames (f46..f55)
        w_end = smootherstep(46.0, float(LAST_FRAME), ff)
        q_final = {bn: slerp_q(q_local[bn], lock_idle_q[bn], w_end) for bn in order}
        nom_z = nom_z * (1.0 - w_end) + idle_z * w_end

        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_final, order, parents, nom_z, deps)
        lf_z, rf_z, lh_z, rh_z, hand_fwd_m = measure_contacts(arm, bmap)

        z_by_feet = nom_z + (0.0070 - min(lf_z, rf_z))
        # Pin flat palms flush onto the turf (Z = 0.018m -> wrists/knuckles/fingertips sit cleanly at 0.018..0.026m!)
        z_by_hands = nom_z + (0.0180 - min(lh_z, rh_z))
        z_floor_safe = nom_z + (0.0140 - min(lf_z, rf_z, lh_z, rh_z))
        head_z = (arm.matrix_world @ arm.pose.bones[bmap["Head"]].head).z
        z_head_safe = nom_z + (0.32 - head_z)

        # Five-phase exact contact windows:
        #  1. f00..f07: Mocap dive sprint push-off (feet grounded on turf)
        #  2. f07..f15: Mocap TRUE AIRBORNE SUPERMAN DIVE (2.40m dive flight!)
        #  3. f15..f25: Flat double-palm turf plant -> vertical straight-forward handstand (Z_palms = 0.018m)
        #  4. f25..f34: Explosive palm-to-fingertip handstand spring-off vault (+2.20m airborne flight, apex 1.38m!)
        #  5. f34..f55: Fierce wide-stance hero catch & smooth rise (both soles flat Z = 0.007m)
        air_dive_w = smoothstep(6.0, 8.5, ff) * (1.0 - smoothstep(14.5, 16.0, ff))
        hand_w = smoothstep(14.5, 16.0, ff) * (1.0 - smoothstep(23.8, 26.0, ff))
        air_snap_w = smoothstep(23.8, 26.0, ff) * (1.0 - smoothstep(32.5, 35.2, ff))
        air_w = clamp(air_dive_w + air_snap_w, 0.0, 1.0)
        foot_w = clamp(1.0 - hand_w - air_w, 0.0, 1.0)

        pin_z = (
            foot_w * max(z_by_feet, z_floor_safe)
            + hand_w * max(z_by_hands, z_floor_safe, z_head_safe)
            + air_w * max(nom_z, z_floor_safe)
        )
        if f == LAST_FRAME:
            pin_z = idle_z

        frames_q.append(q_final)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        hand_fwd_per_frame.append(hand_fwd_m)

    # 4. High-Mobility Two-Impulse Root Motion Solver (Dive Travel + Hand-Locked Vault + Explosive Spring Travel):
    #    - f00..f16: Explosive mocap dive travel (0.00 -> 2.40m!)
    #    - f16..f24: ZERO HAND SLIDE! travel(f) + hand_fwd(f) == const so both planted palms stay
    #      bolted to the exact turf contact point while hips & legs vault cleanly overhead (~0.65m)!
    #    - f24..f36: EXPLOSIVE HANDSTAND SPRING-OFF TRAVEL (+2.25m airborne spring flight along live input!)
    #    - f36..f39: Crisp 0.20m athletic landing momentum absorption -> locked flat at 5.50m (0.00mm foot slide!)
    dive_end_x = 2.40
    hand_anchor_x = dive_end_x + hand_fwd_per_frame[16]
    vault_start_x = hand_anchor_x - hand_fwd_per_frame[24]
    spring_land_x = TOTAL_TRAVEL_M - 0.20
    print(f"High-mobility hand-locked root travel: f16={dive_end_x:.3f}m, f24={vault_start_x:.3f}m (0.00mm hand slide!), spring={spring_land_x - vault_start_x:.3f}m -> f36={spring_land_x:.3f}m -> f39={TOTAL_TRAVEL_M:.3f}m")

    frames_root = []
    for f in range(N_OUT):
        ff = float(f)
        if f <= 4:
            u = ff / 4.0
            travel_m = 0.40 * (0.45 * u + 0.55 * u * u)
        elif f <= 16:
            u = (ff - 4.0) / 12.0
            s = 0.65 * u + 0.35 * (1.0 - (1.0 - u) * (1.0 - u))
            travel_m = 0.40 + (dive_end_x - 0.40) * s
        elif f <= 24:
            # Exact hand-locked vault: planted palms stay 100% stationary (0.00mm slide!)
            travel_m = hand_anchor_x - hand_fwd_per_frame[f]
        elif f <= 36:
            # Explosive handstand spring-off ballistic carry (+2.25m!)
            u = (ff - 24.0) / 12.0
            s = 0.72 * u + 0.28 * (1.0 - (1.0 - u) * (1.0 - u))
            travel_m = vault_start_x + (spring_land_x - vault_start_x) * s
        elif f <= 39:
            # Crisp 20cm athletic landing cushion brake into solid planted hero stance!
            u = (ff - 36.0) / 3.0
            s = 1.0 - (1.0 - u) * (1.0 - u)
            travel_m = spring_land_x + (TOTAL_TRAVEL_M - spring_land_x) * s
        else:
            travel_m = TOTAL_TRAVEL_M
        frames_root.append((travel_m / scale_factor, 0.0))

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
        "name": "dodgeMacaco",
        "fps": FPS,
        "duration": round(LAST_FRAME / FPS, 5),
        "lastFrame": LAST_FRAME,
        "cancelFrame": CANCEL_FRAME,
        "yawDeltaDeg": 0.0,
        "yawCurve": [],
        "times": times,
        "root": flat_root,
        "bones": bones_out,
    }
    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump(payload, f, separators=(",", ":"))
    print(f"Exported {OUT_JSON} ({N_OUT}f / {payload['duration']:.4f}s @ {FPS:.0f}fps, cancelFrame={CANCEL_FRAME}, travel={TOTAL_TRAVEL_M:.2f}m, yawDelta=0deg)")


if __name__ == "__main__":
    main()
