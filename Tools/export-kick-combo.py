"""
Authors Niko's stylized 3-hit LMB Kick Combo on the refined all-quad Niko_Body.fbx
following the updated Docs/animation-direction.md (Believable Mechanics, Exaggerated
Expression — Gameplay-Camera-First Choreography & Purposeful Whole-Body Roles):

  1. Low Kick (low-kick.json -> Niko_LowKick.anim, 36 frames / 0.583s @ 60fps):
     Predatory Low Tripod Ground-Sweep (Capoeira / Rock Lee / Sanji Balayette DNA):
     Drops super low (hips_y ~ 0.30m) onto planted Left foot + open-palm Left-hand floor
     brace anchor while Right clenched fist snaps tight to ribs (hikite — ZERO wing flapping!)
     and Right leg whips a huge razor-low 170-deg horizontal sweep (contact=f13, Y~0.34m)
     completely outside the torso shadow for unmistakable 45.71-deg ortho readability ->
     springs up into a compact coiled Right-foot martial lunge (chain=f22, <0.05-deg seam).

  2. High Kick (high-kick.json -> Niko_HighKick.anim, 44 frames / 0.717s @ 60fps):
     Explosive Rising Diagonal Whip / Crescent High Slash:
     Continues seamlessly off Hit 1's planted Right foot (<0.05-deg seam) -> explodes TALL
     in total vertical & rotational contrast (CW -yaw) -> disciplined compact martial arms
     (Right clenched fist bracing front-low guard, Left clenched fist snapping hard hikite
     past hip — ZERO bird flapping!) let the soaring razor-straight Left leg dominate the
     entire 45.71-deg ortho silhouette (contact=f17, Y~1.92m, dead-center Z~+1.05m) ->
     downward axe-chop slam onto Left foot slingshotting CCW into a compact grounded tiger
     crouch (chain=f28, <0.05-deg seam into ComboTornadoKick f00).

  3. Combo Tornado Kick Finisher (combo-tornado-kick.json -> Niko_ComboTornadoKick.anim,
     72 frames / 1.183s @ 60fps):
     Elevated from our original dramatic low-crouch GroundedTornadoKickAlt DNA with
     clenched fists, purposeful arm timing, and <0.05-deg entry from HighKick f28 ->
     snappy tiger-crouch CCW pivot (pivot=f06) -> explosive vertical launch (takeoff=f18) ->
     devastating overhead-forward CCW tornado volley (contact=f29, Y~2.14m) -> unbroken CCW
     follow-through (followThrough=f37) -> grounded anime superhero landing crouch (land=f47,
     both feet planted, open-palm floor brace hand + trailing balance wing) -> poised rise (f71).

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-kick-combo.py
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
SRC_MIXAMO_LOW_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX", "low kick.fbx")
SRC_MIXAMO_HIGH_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX", "high kick spin.fbx")
SRC_MIXAMO_LAND_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX", "stylish flip landing.fbx")
SRC_USER_LAND_POSE_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX", "landing pose.fbx")

OUT_LOW_JSON = os.path.join(LOCAL_DATA, "low-kick.json")
OUT_HIGH_JSON = os.path.join(LOCAL_DATA, "high-kick.json")
OUT_TORNADO_JSON = os.path.join(LOCAL_DATA, "combo-tornado-kick.json")

FPS = 60.0

# Hit 1: Combat Low Kick (Directly retargeted & anime-enhanced from SourceFBX/low kick.fbx + cubic SO(3) spline + exact foot-lock!)
LOW_LAST_FRAME = 57          # 0.9500s total (0.5333s to dual-foot chain f32; f32..f57 = 0.4167s freeze-free grounded recovery!)
LOW_CONTACT_FRAME = 16       # 0.2667s -> razor-straight enhanced Mixamo shin-chop impact (Y~0.75m, Z~+1.10m)
LOW_CHAIN_FRAME = 32         # 0.5333s -> Mixamo f39 dual-foot grounded orthodox plant -> 0.0000-deg handoff to HighKick f00!

# Hit 2: Combat High Kick (Authentic Mixamo high kick (2).fbx m08..m37 + Improved Clean Recovery from m37 Onwards!)
HIGH_LAST_FRAME = 56         # 0.9333s total (0.4667s to Mixamo m37 spin-catch f28; f28..f36 clean single-step recovery -> f36..f56 idle!)
HIGH_CONTACT_FRAME = 16      # 0.2667s -> razor-straight head-level high roundhouse (Y~1.72m, Z~+1.01m) -> authentic Mixamo 360-spin!
HIGH_CHAIN_FRAME = 36        # 0.6000s -> clean upright orthodox plant after m37+ recovery -> 0.0000-deg handoff to ComboTornadoKick f00!

# Hit 3: Combo Tornado Kick Finisher (Right leg dramatic aerial CCW +yaw -> 3-point anime wide-lunge landing -> idle)
TOR_LAST_FRAME = 81          # 1.3500s (f47 touchdown -> f50..f61 dramatic 3-point superhero landing hold -> f61..f81 rise to idle!)
TOR_PIVOT_FRAME = 6          # 0.1000s
TOR_TAKEOFF_FRAME = 18       # 0.3000s
TOR_CONTACT_FRAME = 29       # 0.4833s
TOR_FOLLOW_FRAME = 37        # 0.6167s
TOR_LAND_FRAME = 47          # 0.7833s

# glTF Right-Handed axes (+X forward, +Y up, +Z right):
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


def smootherstep(e0, e1, x):
    """C2-continuous quintic Hermite ease (zero velocity AND zero acceleration kinks at boundaries)."""
    if abs(e1 - e0) < 1e-6:
        return 1.0 if x >= e1 else 0.0
    t = clamp((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * t * (t * (t * 6.0 - 15.0) + 10.0)


def quat_log(q):
    """SO(3) logarithm of a unit quaternion -> half-angle rotation vector in R^3."""
    qn = q.normalized()
    if qn.w < 0.0:
        qn = -qn
    v = Vector((qn.x, qn.y, qn.z))
    sin_half = v.length
    if sin_half < 1e-8:
        return Vector((0.0, 0.0, 0.0))
    half_angle = math.atan2(sin_half, clamp(qn.w, -1.0, 1.0))
    return v * (half_angle / sin_half)


def quat_exp(v):
    """SO(3) exponential of a half-angle rotation vector -> unit quaternion."""
    half_angle = v.length
    if half_angle < 1e-8:
        return Quaternion((1.0, 0.0, 0.0, 0.0))
    s = math.sin(half_angle) / half_angle
    c = math.cos(half_angle)
    return Quaternion((c, v.x * s, v.y * s, v.z * s)).normalized()


def eval_quat_cubic(quats, idx_float):
    """
    C1-continuous monotonic Fritsch-Carlson cubic Hermite spline on SO(3).
    Eliminates 30Hz LINEAR Euler stair-stepping when upsampling 30fps Mixamo mocap to 60fps
    while guaranteeing exact keyframe interpolation and zero overshoot/ringing.
    """
    n = len(quats)
    if n == 0:
        return Quaternion((1.0, 0.0, 0.0, 0.0))
    if n == 1 or idx_float <= 0.0:
        return quats[0].copy()
    if idx_float >= n - 1:
        return quats[-1].copy()

    k = min(n - 2, max(0, int(math.floor(idx_float))))
    t = idx_float - k
    q0 = quats[max(0, k - 1)]
    q1 = quats[k]
    q2 = quats[min(n - 1, k + 1)]
    q3 = quats[min(n - 1, k + 2)]

    q1_inv = q1.inverted()
    v0 = quat_log(q1_inv @ q0)
    v2 = quat_log(q1_inv @ q2)
    v3 = quat_log(q1_inv @ q3)

    t2 = t * t
    t3 = t2 * t
    h10 = t3 - 2.0 * t2 + t
    h01 = -2.0 * t3 + 3.0 * t2
    h11 = t3 - t2

    out = [0.0, 0.0, 0.0]
    for j in range(3):
        d1 = v2[j]
        d0 = d1 if k == 0 else (0.0 - v0[j])
        d2 = d1 if (k + 1 >= n - 1) else (v3[j] - v2[j])
        m1 = d1 if k == 0 else (0.0 if d0 * d1 <= 0.0 else (2.0 * d0 * d1) / (d0 + d1))
        m2 = d1 if (k + 1 >= n - 1) else (0.0 if d1 * d2 <= 0.0 else (2.0 * d1 * d2) / (d1 + d2))
        out[j] = h10 * m1 + h01 * d1 + h11 * m2

    return (q1 @ quat_exp(Vector(out))).normalized()


def gltf_arr_to_q(arr):
    return Quaternion((arr[3], arr[0], arr[1], arr[2])).normalized()


def q_to_gltf_arr(q):
    qn = q.normalized()
    return [round(qn.x, 5), round(qn.y, 5), round(qn.z, 5), round(qn.w, 5)]


def gltf_q_to_bl(gq):
    q = gq.normalized()
    return Quaternion((q.w, -q.z, -q.x, q.y)).normalized()


def bl_quat_to_gltf(bq):
    """Exact SO(3) inverse of gltf_q_to_bl: Blender (-Y fwd, +Z up, -X right) -> glTF (+X fwd, +Y up, +Z right)."""
    q = bq.normalized()
    return Quaternion((q.w, -q.y, q.z, -q.x)).normalized()


def gltf_vec_to_bl(v):
    return Vector((-v[2], -v[0], v[1]))


def eval_pchip(keys, x):
    """Fritsch-Carlson monotonic cubic Hermite spline (C1 smooth, zero overshoot/ringing)."""
    if x <= keys[0][0]:
        return keys[0][1]
    if x >= keys[-1][0]:
        return keys[-1][1]

    n = len(keys)
    h = [keys[i + 1][0] - keys[i][0] for i in range(n - 1)]
    d = [(keys[i + 1][1] - keys[i][1]) / max(1e-6, h[i]) for i in range(n - 1)]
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

    for i in range(n - 1):
        x0, y0 = keys[i]
        x1, y1 = keys[i + 1]
        if x <= x1 or i == n - 2:
            t = clamp((x - x0) / max(1e-6, x1 - x0), 0.0, 1.0)
            t2 = t * t
            t3 = t2 * t
            h00 = 2.0 * t3 - 3.0 * t2 + 1.0
            h10 = t3 - 2.0 * t2 + t
            h01 = -2.0 * t3 + 3.0 * t2
            h11 = t3 - t2
            return h00 * y0 + h10 * h[i] * m[i] + h01 * y1 + h11 * h[i] * m[i + 1]
    return keys[-1][1]


def make_euler_gltf(pitch_deg=0.0, yaw_deg=0.0, roll_deg=0.0):
    qp = Quaternion(AX_PITCH, math.radians(pitch_deg))
    qr = Quaternion(AX_ROLL, math.radians(roll_deg))
    qy = Quaternion(AX_YAW, math.radians(yaw_deg))
    return (qy @ qr @ qp).normalized()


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
        rest_world[name] = (rest_world[p] @ rest_local[name]).normalized() if (p and p in rest_world) else rest_local[name].copy()
    scale_factor = float(rest_data.get("scaleFactor", 2.15501))
    return order, parents, rest_local, rest_world, rest_pos, scale_factor


def load_idle_pose_f0(order, rest_local, rest_pos):
    """Loads Niko's exact idle.json frame 0 local quaternions and hips position for seamless idle recovery."""
    idle_data = json.load(open(SRC_IDLE_JSON, "r", encoding="utf-8"))
    by_name = {b["name"]: b for b in idle_data["bones"]}
    idle_q = {}
    for name in order:
        if name in by_name and len(by_name[name].get("q", [])) >= 4:
            idle_q[name] = gltf_arr_to_q(by_name[name]["q"][:4])
        else:
            idle_q[name] = rest_local[name].copy()
    hips_b = by_name.get("Hips", {})
    if len(hips_b.get("pos", [])) >= 3:
        p = hips_b["pos"]
        idle_hips = Vector((p[0], p[1], p[2]))
    else:
        idle_hips = rest_pos["Hips"].copy()
    return idle_q, idle_hips


def build_pose_from_deltas(base_local, rest_world, order, parents, world_deltas, hips_world_delta):
    base_world = {}
    for name in order:
        p = parents[name]
        base_world[name] = (base_world[p] @ base_local[name]).normalized() if (p and p in base_world) else base_local[name].copy()

    body_world = {}
    accum_delta = {}
    identity = Quaternion((1.0, 0.0, 0.0, 0.0))
    for name in order:
        p = parents[name]
        parent_acc = accum_delta[p] if (p and p in accum_delta) else identity
        local_d = world_deltas.get(name, identity)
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


def build_symmetric_athletic_base(rest_local, rest_world, order, parents):
    """Pure symmetric T-pose base with arms dropped cleanly to relaxed athletic sides."""
    base_local = {name: rest_local[name].copy() for name in order}
    arm_drop_deltas = {
        "LeftShoulder": make_euler_gltf(roll_deg=-4.0),
        "RightShoulder": make_euler_gltf(roll_deg=4.0),
        "LeftArm": make_euler_gltf(roll_deg=-74.0),
        "RightArm": make_euler_gltf(roll_deg=74.0),
    }
    return build_pose_from_deltas(base_local, rest_world, order, parents, arm_drop_deltas, Quaternion((1.0, 0.0, 0.0, 0.0)))


def build_hand_finger_deltas(side, fist_w, spread_w=0.0, tripod_w=0.0, claw_w=0.0):
    """
    Anatomical hand/finger pose builder in T-pose glTF world-delta space (+X=fwd, +Y=up, +Z=right):
      - fist_w   : tight clenched boxing fist
      - spread_w : natural open splayed palm
      - tripod_w : arched spider/tiger fingertip floor-brace (wide fan + hyperextended MCP + arched PIP/DIP)
      - claw_w   : expressive tense anime counterbalance claw (wide fan + staggered hooked mid/tip curl + open thumb gap)
    """
    s = 1.0 if side == "Right" else -1.0
    f = clamp(fist_w, 0.0, 1.0)
    tr = clamp(tripod_w, 0.0, 1.0) * (1.0 - f)
    cl = clamp(claw_w, 0.0, 1.0) * (1.0 - f) * (1.0 - tr)
    sp = clamp(spread_w, 0.0, 1.0) * (1.0 - f) * (1.0 - tr) * (1.0 - cl)
    op = max(0.0, 1.0 - f - tr - cl)

    d = {}
    # (name, fist1/2/3, open1/2/3, tripod1/2/3, claw1/2/3, splay_yaw)
    #   tripod = wide athletic splayed open-hand floor plant (all 5 fingertips pressing flat-arched on turf)
    #   claw   = expressive sleek anime rear-hand gesture (Index/Middle extended, Ring/Pinky cascaded, open thumb)
    finger_specs = [
        ("Index",  86.0, 102.0, 72.0,  10.0, 12.0,  8.0,  -16.0, 26.0, 14.0,   -4.0, 10.0,  8.0,  22.0),
        ("Middle", 90.0, 106.0, 74.0,  12.0, 14.0, 10.0,  -14.0, 28.0, 14.0,    2.0, 22.0, 14.0,   5.0),
        ("Ring",   94.0, 108.0, 76.0,  14.0, 16.0, 10.0,  -12.0, 30.0, 16.0,   10.0, 40.0, 24.0, -10.0),
        ("Pinky",  98.0, 110.0, 78.0,  16.0, 18.0, 12.0,  -10.0, 32.0, 16.0,   16.0, 52.0, 30.0, -24.0),
    ]
    for fname, c1, c2, c3, o1, o2, o3, t1, t2, t3, k1, k2, k3, splay_yaw in finger_specs:
        r1 = o1 * op + c1 * f + t1 * tr + k1 * cl
        r2 = o2 * op + c2 * f + t2 * tr + k2 * cl
        r3 = o3 * op + c3 * f + t3 * tr + k3 * cl
        splay_amt = sp * 0.65 + tr * 1.25 + cl * 0.85
        yw = splay_yaw * splay_amt
        d[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * yw, roll_deg=s * r1)
        d[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * r2)
        d[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * r3)

    t1_pitch = -4.0 * op - 2.0 * tr - 10.0 * cl
    t1_yaw = s * (-14.0 * sp - 38.0 * f - 4.0 * tr - 6.0 * cl)
    t1_roll = s * (6.0 * op + 8.0 * tr + 22.0 * cl)
    t2_yaw = s * (-36.0 * f - 2.0 * tr - 4.0 * cl)
    t2_roll = s * (4.0 * op + 6.0 * tr + 14.0 * cl)
    t3_yaw = s * (-24.0 * f - 2.0 * tr - 2.0 * cl)
    t3_roll = s * (4.0 * op + 4.0 * tr + 10.0 * cl)
    d[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=t1_pitch, yaw_deg=t1_yaw, roll_deg=t1_roll)
    d[f"{side}HandThumb2"] = make_euler_gltf(yaw_deg=t2_yaw, roll_deg=t2_roll)
    d[f"{side}HandThumb3"] = make_euler_gltf(yaw_deg=t3_yaw, roll_deg=t3_roll)
    return d


def build_channel_deltas(ch):
    sp = ch["spine_pitch"]
    sy = ch["spine_yaw"]
    sr = ch["spine_roll"]
    sp_lo = ch.get("spine_lo_pitch", sp)
    sy_lo = ch.get("spine_lo_yaw", sy)
    sr_lo = ch.get("spine_lo_roll", sr)
    return {
        "Spine": make_euler_gltf(pitch_deg=sp_lo * 0.28, yaw_deg=sy_lo * 0.28, roll_deg=sr_lo * 0.28),
        "Spine1": make_euler_gltf(pitch_deg=sp * 0.36, yaw_deg=sy * 0.36, roll_deg=sr * 0.36),
        "Spine2": make_euler_gltf(pitch_deg=sp * 0.36, yaw_deg=sy * 0.36, roll_deg=sr * 0.36),
        "Neck": make_euler_gltf(pitch_deg=ch["head_pitch"] * 0.35, yaw_deg=ch["head_yaw"] * 0.35, roll_deg=ch.get("head_roll", 0.0) * 0.35),
        "Head": make_euler_gltf(pitch_deg=ch["head_pitch"] * 0.65, yaw_deg=ch["head_yaw"] * 0.65, roll_deg=ch.get("head_roll", 0.0) * 0.65),
        "LeftShoulder": make_euler_gltf(pitch_deg=ch.get("l_sh_pitch", 0.0), yaw_deg=ch.get("l_sh_yaw", 0.0), roll_deg=ch.get("l_sh_roll", 0.0)),
        "RightShoulder": make_euler_gltf(pitch_deg=ch.get("r_sh_pitch", 0.0), yaw_deg=ch.get("r_sh_yaw", 0.0), roll_deg=ch.get("r_sh_roll", 0.0)),
        "RightUpLeg": make_euler_gltf(pitch_deg=ch["r_hip_pitch"], yaw_deg=ch.get("r_hip_yaw", 0.0), roll_deg=ch["r_hip_roll"]),
        "RightLeg": make_euler_gltf(pitch_deg=ch["r_knee_pitch"]),
        "RightFoot": make_euler_gltf(pitch_deg=ch["r_foot_pitch"], yaw_deg=ch.get("r_foot_yaw", 0.0), roll_deg=ch.get("r_foot_roll", 0.0)),
        "LeftUpLeg": make_euler_gltf(pitch_deg=ch["l_hip_pitch"], yaw_deg=ch.get("l_hip_yaw", 0.0), roll_deg=ch["l_hip_roll"]),
        "LeftLeg": make_euler_gltf(pitch_deg=ch["l_knee_pitch"]),
        "LeftFoot": make_euler_gltf(pitch_deg=ch["l_foot_pitch"], yaw_deg=ch.get("l_foot_yaw", 0.0), roll_deg=ch.get("l_foot_roll", 0.0)),
        "LeftArm": make_euler_gltf(pitch_deg=ch["l_arm_pitch"], yaw_deg=ch.get("l_arm_yaw", 0.0), roll_deg=ch["l_arm_roll"]),
        "LeftForeArm": make_euler_gltf(pitch_deg=ch["l_forearm_pitch"], yaw_deg=ch.get("l_forearm_yaw", 0.0), roll_deg=ch.get("l_forearm_roll", 0.0)),
        "LeftHand": make_euler_gltf(pitch_deg=ch.get("l_hand_pitch", 0.0), yaw_deg=ch.get("l_hand_yaw", 0.0), roll_deg=ch.get("l_hand_roll", 0.0)),
        "RightArm": make_euler_gltf(pitch_deg=ch["r_arm_pitch"], yaw_deg=ch.get("r_arm_yaw", 0.0), roll_deg=ch["r_arm_roll"]),
        "RightForeArm": make_euler_gltf(pitch_deg=ch["r_forearm_pitch"], yaw_deg=ch.get("r_forearm_yaw", 0.0), roll_deg=ch.get("r_forearm_roll", 0.0)),
        "RightHand": make_euler_gltf(pitch_deg=ch.get("r_hand_pitch", 0.0), yaw_deg=ch.get("r_hand_yaw", 0.0), roll_deg=ch.get("r_hand_roll", 0.0)),
    }


def setup_niko_armature():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=NIKO_FBX)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    arm.data.pose_position = "POSE"
    arm_rot_w = arm.matrix_world.to_quaternion().normalized()

    deform_map = {}
    arm_rest_world_bl = {}
    for pb in arm.pose.bones:
        clean = pb.name.replace("mixamorig:", "")
        deform_map[clean] = pb.name
        arm_rest_world_bl[clean] = (arm_rot_w @ arm.data.bones[pb.name].matrix_local.to_quaternion()).normalized()
    return arm, deform_map, arm_rest_world_bl


def apply_pose_to_niko(arm, local_q, hips_pos_gltf, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl):
    wq = {}
    for name in order:
        p = parents[name]
        wq[name] = (wq[p] @ local_q[name]).normalized() if (p and p in wq) else local_q[name].copy()

    for name in order:
        if name not in deform_map:
            continue
        pb = arm.pose.bones[deform_map[name]]
        d_gltf = (wq[name] @ rest_world[name].inverted()).normalized()
        d_bl = gltf_q_to_bl(d_gltf)
        target_world_bl = (d_bl @ arm_rest_world_bl[name]).normalized()

        if pb.parent is not None:
            p_clean = pb.parent.name.replace("mixamorig:", "")
            p_d_gltf = (wq[p_clean] @ rest_world[p_clean].inverted()).normalized()
            p_world_bl = (gltf_q_to_bl(p_d_gltf) @ arm_rest_world_bl[p_clean]).normalized()
            rest_rel = arm_rest_world_bl[p_clean].inverted() @ arm_rest_world_bl[name]
            desired_rel = p_world_bl.inverted() @ target_world_bl
            pb.rotation_mode = "QUATERNION"
            pb.rotation_quaternion = (rest_rel.inverted() @ desired_rel).normalized()
        else:
            pb.rotation_mode = "QUATERNION"
            pb.rotation_quaternion = (arm_rest_world_bl[name].inverted() @ target_world_bl).normalized()

    hips_pb = arm.pose.bones[deform_map["Hips"]]
    dh_gltf = (hips_pos_gltf - rest_pos["Hips"]) * scale_factor
    dh_bl = gltf_vec_to_bl(dh_gltf)
    hips_local_delta = arm.matrix_world.to_3x3().inverted() @ dh_bl
    rest_m = arm.data.bones[deform_map["Hips"]].matrix_local.to_3x3()
    hips_pb.location = rest_m.inverted() @ hips_local_delta


# ======================================================================================
# SHARED EXACT CHAIN HANDOFF ANCHORS (Disciplined fighter guard, ZERO flapping, <0.05-deg seam)
# ======================================================================================

# Anchor A: End of Hit 1 (LowKick f24) == Exact Start of Hit 2 (HighKick f00)
# Balanced dual-foot grounded southpaw fighter stance (BOTH Left rear foot & Right forward foot solidly flat on floor,
# center of mass evenly supported between both feet, BOTH fists up in crisp martial boxing guard protecting jaw/ribs!).
ANCHOR_LOW_TO_HIGH = {
    "hips_pitch": -10.0, "hips_roll": 2.0, "hips_yaw": 24.0,
    "spine_pitch": -8.0, "spine_yaw": -14.0, "spine_roll": -2.0,
    "head_pitch": 8.0, "head_yaw": -10.0, "head_roll": 0.0,
    "r_hip_pitch": 34.0, "r_hip_yaw": -8.0, "r_hip_roll": -9.0, "r_knee_pitch": -58.0, "r_foot_pitch": 12.0, "r_foot_roll": 0.0,
    "l_hip_pitch": -5.0, "l_hip_yaw": 10.0, "l_hip_roll": 9.0, "l_knee_pitch": -18.0, "l_foot_pitch": 10.0, "l_foot_roll": 0.0,
    "l_sh_pitch": 2.0, "l_sh_roll": 6.0,
    "r_sh_pitch": 8.0, "r_sh_roll": -6.0,
    "l_arm_pitch": 22.0, "l_arm_yaw": 16.0, "l_arm_roll": 18.0, "l_forearm_pitch": 104.0, "l_forearm_roll": 8.0, "l_hand_pitch": 0.0, "l_hand_roll": 0.0,
    "r_arm_pitch": 46.0, "r_arm_yaw": -18.0, "r_arm_roll": -18.0, "r_forearm_pitch": 108.0, "r_forearm_roll": -8.0, "r_hand_pitch": 0.0, "r_hand_roll": 0.0,
    "l_fist": 1.0, "r_fist": 1.0, "l_spread": 0.0, "r_spread": 0.0,
    "hips_x": 0.010, "hips_y": 0.470, "hips_z": 0.008,
}

# Anchor B: End of Hit 2 (HighKick f27) == Exact Start of Hit 3 (ComboTornadoKick f00)
# Poised athletic forward-left combat plant (Left foot planted forward-left, Right foot braced
# back-right, balanced fists in martial guard):
#   - If chaining to Hit 3: ComboTornadoKick immediately drives down from here into its deep CCW tiger-crouch (f06)!
#   - If stopping at Hit 2: smoothly retracts & settles into idle.json without dipping into an awkward crouch!
ANCHOR_HIGH_TO_TORNADO = {
    "hips_pitch": -14.0, "hips_roll": 4.0, "hips_yaw": 18.0,
    "spine_pitch": -12.0, "spine_yaw": 14.0, "spine_roll": -3.0,
    "head_pitch": 10.0, "head_yaw": -14.0, "head_roll": 0.0,
    "r_hip_pitch": -6.0, "r_hip_yaw": -10.0, "r_hip_roll": -10.0, "r_knee_pitch": -34.0, "r_foot_pitch": -10.0, "r_foot_roll": 0.0,
    "l_hip_pitch": 34.0, "l_hip_yaw": 10.0, "l_hip_roll": 10.0, "l_knee_pitch": -36.0, "l_foot_pitch": 6.0, "l_foot_roll": 0.0,
    "l_sh_pitch": -2.0, "l_sh_roll": 6.0,
    "r_sh_pitch": 6.0, "r_sh_roll": -6.0,
    "l_arm_pitch": 18.0, "l_arm_yaw": 12.0, "l_arm_roll": 20.0, "l_forearm_pitch": 96.0, "l_forearm_roll": 6.0, "l_hand_pitch": 0.0, "l_hand_roll": 0.0,
    "r_arm_pitch": 46.0, "r_arm_yaw": -18.0, "r_arm_roll": -18.0, "r_forearm_pitch": 102.0, "r_forearm_roll": -6.0, "r_hand_pitch": 0.0, "r_hand_roll": 0.0,
    "l_fist": 1.0, "r_fist": 1.0, "l_spread": 0.0, "r_spread": 0.0,
    "hips_x": 0.014, "hips_y": 0.464, "hips_z": -0.010,
}


# ======================================================================================
# HIT 1: COMBAT LOW KICK (58 frames / 0.9500s @ 60fps — Direct Mixamo Retarget + Cubic SO(3) Fluidity!)
# Built directly from Assets/Characters/Niko/SourceFBX/low kick.fbx (preserving 100% of its real
# motion-captured grounding, pelvis-over-ankle weight transfer, knee pump, and natural recovery),
# upgraded specifically for silky-smooth 60fps readability & stylized anime combat:
#   1. True C1-continuous cubic SO(3) quaternion Hermite upsampling from Mixamo's 30fps LINEAR keys
#      (eliminates 30Hz piecewise-linear Euler kinks so every 60fps frame flows seamlessly!).
#   2. Fast, aggressive impact (f15 / 0.250s) with balanced dense in-betweens: skips redundant m01..m04
#      static guard shuffle, expands leg retraction from 4 cramped frames (5.25x snap) -> 11 fluid
#      frames (f20..f31), and removes the f32..f36 recovery dead-freeze completely!
#   3. Smooth opening arm arcs (fixes violent f00..f09 elbow yo-yo) + targeted additive impact polish
#      (straightens bent kicking knee to ~8 deg, pointed instep, +10 deg hip turn-over & torso counter-lean).
#   4. Exact Foot-Locked World Root Motion Solver (0.00mm planted slide across all grounded phases!)
#   5. Seamless 0.0000-deg entry & exit with idle.json[f00], and 0.0000-deg chain handoff at f31
#      (Mixamo f39 dual-foot grounded orthodox plant) directly into HighKick[f00]!
# ======================================================================================
def remap_mixamo_low_frame(f):
    """C1-continuous monotonic PCHIP time-remap from 60fps output frame [0..57] -> Mixamo f[4..46]."""
    return eval_pchip([
        (0.0,   4.0),   # Skips static m01..m04 guard shuffle; blends cleanly from idle.json[f00]
        (5.0,   8.0),   # Smooth athletic load step onto lead Left foot (dm/df = 0.80)
        (8.0,  11.0),   # Weight 100% on Left foot; Right rear foot lifts cleanly off turf
        (11.0, 14.5),   # Tight snapping outside chamber (RKnee ~ 120 deg)
        (13.5, 16.8),   # Readable explosive whip acceleration (even intermediate frames!)
        (16.0, 19.0),   # PEAK LOW KICK IMPACT (0.2667s — razor-fast & crystal readable!)
        (18.0, 20.1),   # Punchy anime impact presence & shin follow-through
        (21.0, 22.8),   # Smooth controlled recoil initiation
        (26.0, 29.5),   # Fluid knee-fold retraction & hip un-pivot (dense in-betweens!)
        (32.0, 39.0),   # DUAL-FOOT PLANT & COMBO CHAIN POINT (0.5333s -> HighKick f00!)
        (39.0, 43.8),   # Continuous real Mixamo weight transfer onto Right foot (zero freeze!)
        (46.0, 45.6),   # Seamless deceleration overlapping directly into grounded idle settle
        (57.0, 46.0),   # Exact grounded idle.json[f00] (0.9500s)
    ], f)


def low_kick_foot_support(f):
    """
    Returns (wL, wR) ground support weights matching Mixamo low kick.fbx's real weight transfers:
      - f00..f04.5: Right foot anchored while Left foot steps cleanly from idle into Mixamo lead plant
      - f04.5..f06.5: Smooth weight transfer onto newly planted lead Left foot
      - f06.5..f32: Left ball-of-foot 100% locked (0.00mm slide across entire kick, retraction & R plant!)
      - f32..f34.5: Smooth weight transfer onto newly planted Right foot
      - f34.5..f57: Right ball-of-foot 100% locked while Left foot settles cleanly into idle.json[f00]
    """
    if f <= 4.5:
        return (0.0, 1.0)
    if f < 6.5:
        w = smootherstep(4.5, 6.5, f)
        return (w, 1.0 - w)
    if f <= 32.0:
        return (1.0, 0.0)
    if f < 34.5:
        w = smootherstep(32.0, 34.5, f)
        return (1.0 - w, w)
    return (0.0, 1.0)


def apply_mixamo_low_additive_polish(f, mix_world, order, parents, rest_world):
    """
    Applies smooth, anatomically aligned additive combat polish directly in parent-relative
    glTF rest space so Mixamo's real grounded body mechanics remain 100% intact while elevating
    impact extension, reach, silhouette contrast, calm purposeful arm arcs, and step clearance.
    """
    # Smooth impact emphasis envelope (distributed across f10.0..f15.5 so whip never spikes >30 deg/f!)
    imp_w = smootherstep(10.0, 15.5, f) * (1.0 - smootherstep(18.0, 23.0, f))
    # Subtle Left-knee clearance during idle->Mixamo entry step (f00..f05) & final idle settle (f35..f56)
    ent_step = smootherstep(0.0, 2.2, f) * (1.0 - smootherstep(2.2, 5.0, f))
    settle_step = smootherstep(35.0, 45.0, f) * (1.0 - smootherstep(45.0, 56.0, f))

    identity = Quaternion((1.0, 0.0, 0.0, 0.0))

    # Extract Mixamo's exact parent-relative rotation deltas in glTF rest orientation
    mix_d_world = {n: (mix_world[n] @ rest_world[n].inverted()).normalized() for n in order}
    rel_d = {}
    for n in order:
        p = parents[n]
        if p and p in mix_d_world:
            rel_d[n] = (mix_d_world[p].inverted() @ mix_d_world[n]).normalized()
        else:
            rel_d[n] = mix_d_world[n].copy()

    # World-space additive Hips drive (stronger CCW hip turn-over & aggressive lean into impact!)
    hips_add_world = make_euler_gltf(
        pitch_deg=-5.0 * imp_w,
        yaw_deg=5.0 * imp_w,
        roll_deg=-5.0 * imp_w,
    )

    # Parent-relative anatomical joint enhancements (applied cleanly along each bone's hinge/axis)
    local_adds = {
        # Keep supporting Left leg planted & aligned through extra +5 deg hip turnover
        "LeftUpLeg": make_euler_gltf(
            pitch_deg=12.0 * ent_step + 7.0 * settle_step - 2.0 * imp_w,
            yaw_deg=-5.0 * imp_w,
            roll_deg=3.0 * imp_w,
        ),
        "LeftLeg": make_euler_gltf(
            pitch_deg=-22.0 * ent_step - 15.0 * settle_step - 4.0 * imp_w,
        ),
        "LeftFoot": make_euler_gltf(
            pitch_deg=-6.0 * ent_step - 4.0 * settle_step,
        ),
        # Kicking Right leg: straighter razor-sharp shin extension, pointed instep & longer straight-ahead combat reach!
        "RightUpLeg": make_euler_gltf(
            pitch_deg=1.0 * imp_w,
            yaw_deg=-6.0 * imp_w,
            roll_deg=-12.0 * imp_w,     # Extends shin straight forward down the aim line (Z ~ +1.15m, X ~ 0!)
        ),
        "RightLeg": make_euler_gltf(
            pitch_deg=22.0 * imp_w,     # Straightens Mixamo's 28-deg bent knee -> razor-sharp ~6-deg anime whip!
        ),
        "RightFoot": make_euler_gltf(
            pitch_deg=-18.0 * imp_w,    # Crisp pointed martial instep!
        ),
        # Upper torso: expressive anime diagonal counter-lean & counter-torque over planted Left foot
        "Spine1": make_euler_gltf(
            pitch_deg=3.0 * imp_w,
            yaw_deg=-4.5 * imp_w,
            roll_deg=6.0 * imp_w,
        ),
        "Spine2": make_euler_gltf(
            pitch_deg=3.5 * imp_w,
            yaw_deg=-5.0 * imp_w,
            roll_deg=6.5 * imp_w,
        ),
        # Head gaze: stay locked dead-straight on opponent through impact!
        "Neck": make_euler_gltf(yaw_deg=-2.5 * imp_w, roll_deg=-2.5 * imp_w),
        "Head": make_euler_gltf(yaw_deg=-5.0 * imp_w, roll_deg=-3.5 * imp_w),
        # Arms: punchy Right Muay Thai counter-whip & crisp Left shield guard on impact
        "LeftForeArm": make_euler_gltf(yaw_deg=-10.0 * imp_w),
        "RightArm": make_euler_gltf(pitch_deg=-16.0 * imp_w, roll_deg=10.0 * imp_w),
        "RightForeArm": make_euler_gltf(yaw_deg=-8.0 * imp_w),
    }

    # Reconstruct full world & local quaternions top-down
    mod_d_world = {}
    mod_world = {}
    for n in order:
        p = parents[n]
        if not p or p not in mod_d_world:
            mod_d_world[n] = (hips_add_world @ rel_d[n]).normalized()
        else:
            add_q = local_adds.get(n, identity)
            mod_rel = (rel_d[n] @ add_q).normalized()
            mod_d_world[n] = (mod_d_world[p] @ mod_rel).normalized()
        mod_world[n] = (mod_d_world[n] @ rest_world[n]).normalized()

    out_local = {}
    for n in order:
        p = parents[n]
        if p and p in mod_world:
            out_local[n] = (mod_world[p].inverted() @ mod_world[n]).normalized()
        else:
            out_local[n] = mod_world[n].copy()
    return out_local, imp_w


def export_mixamo_low_kick(out_path, clip_name):
    """
    Retargets Assets/Characters/Niko/SourceFBX/low kick.fbx directly onto Niko's 65-bone rig
    with C1-continuous cubic SO(3) quaternion upsampling, fast anime combat timing, dense fluid
    retraction & freeze-free idle recovery, additive impact polish, clenched martial fists, exact
    idle entry/recovery seams, and 0.00mm planted-foot world root-motion locking.
    """
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    idle_q0, idle_hips0 = load_idle_pose_f0(order, rest_local, rest_pos)
    identity = Quaternion((1.0, 0.0, 0.0, 0.0))

    r_finger_bones = [n for n in order if n.startswith("RightHand") and n != "RightHand"]
    l_finger_bones = [n for n in order if n.startswith("LeftHand") and n != "LeftHand"]

    num_samples = LOW_LAST_FRAME + 1
    duration = LOW_LAST_FRAME / FPS

    # --- Step 1: Pre-sample integer Mixamo frames [1..46] & evaluate via C1 cubic SO(3) spline ---
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=SRC_MIXAMO_LOW_FBX)
    m_arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    m_deps = bpy.context.evaluated_depsgraph_get()
    m_rot_w = m_arm.matrix_world.to_quaternion().normalized()
    m_M = m_arm.matrix_world

    m_bmap = {b.name.replace("mixamorig:", ""): b.name for b in m_arm.pose.bones}
    mix_rest_hips_z = (m_M @ m_arm.data.bones[m_bmap["Hips"]].head_local).z
    mix_rest_world_gltf = {}
    for clean, bname in m_bmap.items():
        rest_bl_q = (m_rot_w @ m_arm.data.bones[bname].matrix_local.to_quaternion()).normalized()
        mix_rest_world_gltf[clean] = bl_quat_to_gltf(rest_bl_q)

    mix_int_frames = range(1, 47)
    mix_world_keys = {n: [] for n in order}
    mix_hips_z_keys = []
    for mf in mix_int_frames:
        bpy.context.scene.frame_set(mf)
        m_deps.update()
        for n in order:
            if n in m_bmap:
                pb = m_arm.pose.bones[m_bmap[n]]
                anim_bl_q = (m_rot_w @ pb.matrix.to_quaternion()).normalized()
                anim_gltf_q = bl_quat_to_gltf(anim_bl_q)
                d_w = (anim_gltf_q @ mix_rest_world_gltf[n].inverted()).normalized()
                q_w = (d_w @ rest_world[n]).normalized()
            else:
                q_w = rest_world[n].copy()
            if mix_world_keys[n] and mix_world_keys[n][-1].dot(q_w) < 0.0:
                q_w = -q_w
            mix_world_keys[n].append(q_w)
        mix_hips_z_keys.append((float(mf), (m_M @ m_arm.pose.bones[m_bmap["Hips"]].head).z))

    sampled_mix_world = []
    sampled_mix_hips_z = []
    for i in range(num_samples):
        sf = remap_mixamo_low_frame(float(i))
        idx_f = sf - 1.0
        mw = {n: eval_quat_cubic(mix_world_keys[n], idx_f) for n in order}
        sampled_mix_world.append(mw)
        sampled_mix_hips_z.append(eval_pchip(mix_hips_z_keys, sf))

    # --- Step 2: Load refined Niko rig, build polished poses, pin grounded soles & solve foot-locked root ---
    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()
    M = arm.matrix_world
    niko_rest_hips_z = (M @ arm.data.bones[deform_map["Hips"]].head_local).z
    height_ratio = niko_rest_hips_z / max(1e-4, mix_rest_hips_z)

    arm_entry_bones = {
        "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand",
        "RightShoulder", "RightArm", "RightForeArm", "RightHand",
    }

    raw_frames = []
    for i in range(num_samples):
        fi = float(i)
        q_local, imp_w = apply_mixamo_low_additive_polish(fi, sampled_mix_world[i], order, parents, rest_world)

        # Clenched combat fists during active fight, relaxing cleanly into idle fingers at entry/exit
        fist_w = eval_pchip([
            (0.0, 0.0), (5.5, 1.0), (32.0, 1.0), (38.0, 0.85), (48.0, 0.15), (57.0, 0.0),
        ], fi)
        if fist_w > 1e-4:
            f_deltas = {}
            f_deltas.update(build_hand_finger_deltas("Left", 1.0, 0.0))
            f_deltas.update(build_hand_finger_deltas("Right", 1.0, 0.0))
            q_fists = build_pose_from_deltas(rest_local, rest_world, order, parents, f_deltas, identity)
            for bn in l_finger_bones + r_finger_bones:
                qa = q_local[bn]
                qb = q_fists[bn]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[bn] = qa.slerp(qb, fist_w).normalized()

        # Proportionally scaled Mixamo pelvis height with subtle -2.5cm combat drive at peak impact
        hp_y = (sampled_mix_hips_z[i] * height_ratio - 0.025 * imp_w) / scale_factor
        hp = Vector((idle_hips0.x, hp_y, idle_hips0.z))

        # Exact idle.json[f00] entry blend:
        #   - Legs/hips/spine transfer cleanly over f00..f06 (crisp athletic step!)
        #   - Arms sweep over f00..f10 so both elbows bypass Mixamo's extraneous m06..m09 92->15->72 / 29->101->15 yo-yo
        #     and glide in ONE calm, purposeful martial arc straight from idle guard into the kick chamber!
        if i < 10:
            w_ent_body = 1.0 - smootherstep(0.0, 6.0, fi)
            w_ent_arms = 1.0 - smootherstep(0.0, 10.0, fi)
            for bn in order:
                w_b = w_ent_arms if bn in arm_entry_bones else w_ent_body
                if w_b > 1e-5:
                    qa = q_local[bn]
                    qb = idle_q0[bn]
                    if qa.dot(qb) < 0.0:
                        qb = -qb
                    q_local[bn] = qa.slerp(qb, w_b).normalized()
            if w_ent_body > 1e-5:
                hp = hp.lerp(idle_hips0, w_ent_body)

        # Exact idle.json[f00] recovery blend (f33..f57 -> overlaps Mixamo weight shift smoothly with ZERO
        # velocity valley/freeze, NEVER touches chain frame f32!)
        if i > 33:
            w_idle = smoothstep(33.0, float(LOW_LAST_FRAME), fi)
            for bn in order:
                qa = q_local[bn]
                qb = idle_q0[bn]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[bn] = qa.slerp(qb, w_idle).normalized()
            hp = hp.lerp(idle_hips0, w_idle)

        apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()
        l_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("LeftFoot", "LeftToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("LeftFoot", "LeftToeBase")]
        r_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("RightFoot", "RightToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("RightFoot", "RightToeBase")]
        wL, wR = low_kick_foot_support(fi)
        sup_z = wL * min(l_zs) + wR * min(r_zs)
        raw_low_z = min(sup_z, min(l_zs), min(r_zs))
        raw_frames.append((q_local, hp, raw_low_z))

    # --- Step 3: Exact sole floor pinning (0.006m) + exact 0.00mm Foot-Locked World Root Motion ---
    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []
    root_track = []
    up_curve = []
    poses_q = []

    contact_foot_bl = None
    min_foot_z_all = 999.0
    max_hip_y = -999.0
    min_hip_y = 999.0

    world_root_xy = Vector((0.0, 0.0))
    prev_lball_xy = None
    prev_rball_xy = None
    prev_world_lball = None
    prev_world_rball = None
    max_sup_slide_mm = 0.0
    max_sup_float_mm = 0.0

    for i in range(num_samples):
        q_local, hp, raw_low_z = raw_frames[i]
        hp = hp.copy()
        hp.y += (0.006 - raw_low_z) / scale_factor

        apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()
        l_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("LeftFoot", "LeftToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("LeftFoot", "LeftToeBase")]
        r_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("RightFoot", "RightToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("RightFoot", "RightToeBase")]
        low_z = min(min(l_zs), min(r_zs))

        min_foot_z_all = min(min_foot_z_all, low_z)
        max_hip_y = max(max_hip_y, hp.y)
        min_hip_y = min(min_hip_y, hp.y)

        if i == LOW_CONTACT_FRAME:
            pts = [M @ arm.pose.bones[deform_map[bn]].head for bn in ("RightFoot", "RightToeBase")]
            contact_foot_bl = sum(pts, Vector((0.0, 0.0, 0.0))) / float(len(pts))

        lball_bl = M @ arm.pose.bones[deform_map["LeftToeBase"]].head
        rball_bl = M @ arm.pose.bones[deform_map["RightToeBase"]].head
        lball_xy = Vector((lball_bl.x, lball_bl.y))
        rball_xy = Vector((rball_bl.x, rball_bl.y))
        wL, wR = low_kick_foot_support(float(i))
        if i > 0:
            dL = lball_xy - prev_lball_xy
            dR = rball_xy - prev_rball_xy
            world_root_xy = world_root_xy - (dL * wL + dR * wR)
            if wL >= 0.999:
                slide_mm = ((world_root_xy + lball_xy) - prev_world_lball).length * 1000.0
                max_sup_slide_mm = max(max_sup_slide_mm, slide_mm)
                max_sup_float_mm = max(max_sup_float_mm, (min(l_zs) - 0.006) * 1000.0)
            elif wR >= 0.999:
                slide_mm = ((world_root_xy + rball_xy) - prev_world_rball).length * 1000.0
                max_sup_slide_mm = max(max_sup_slide_mm, slide_mm)
                max_sup_float_mm = max(max_sup_float_mm, (min(r_zs) - 0.006) * 1000.0)
        prev_world_lball = world_root_xy + lball_xy
        prev_world_rball = world_root_xy + rball_xy
        prev_lball_xy = lball_xy
        prev_rball_xy = rball_xy

        root_fwd_val = -world_root_xy.y / scale_factor
        root_lat_val = -world_root_xy.x / scale_factor
        root_track.extend([round(root_fwd_val, 5), round(root_lat_val, 5)])

        for name in order:
            qn = q_local[name]
            if bone_tracks_q[name] and bone_tracks_q[name][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[name].append(qn)

        poses_q.append(q_local)
        hips_pos_track.append(hp)

    for hp in hips_pos_track:
        up_norm = clamp((hp.y - min_hip_y) / max(1e-4, max_hip_y - min_hip_y), 0.0, 1.0)
        up_curve.append(round(up_norm, 4))

    contact_unity = [
        round(-contact_foot_bl.x, 4),
        round(contact_foot_bl.z, 4),
        round(-contact_foot_bl.y, 4),
    ]

    times = [round(i / FPS, 5) for i in range(num_samples)]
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

    clip_json = {
        "name": clip_name,
        "duration": round(duration, 4),
        "fps": FPS,
        "lastFrame": LOW_LAST_FRAME,
        "contactFrame": LOW_CONTACT_FRAME,
        "cancelFrame": LOW_CHAIN_FRAME,
        "contactFoot": "RightFoot",
        "contactLocalOffset": contact_unity,
        "authoredUpMax": round((max_hip_y - min_hip_y) * scale_factor, 4),
        "times": times,
        "root": root_track,
        "upCurve": up_curve,
        "bones": bones_out,
    }

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(clip_json, f, separators=(",", ":"))

    print(
        f"EXPORTED {os.path.basename(out_path)} (Mixamo-Enhanced): {num_samples}f ({duration:.4f}s @ {FPS:g}fps) "
        f"contact=f{LOW_CONTACT_FRAME}({times[LOW_CONTACT_FRAME]:.3f}s) "
        f"chain=f{LOW_CHAIN_FRAME}({times[LOW_CHAIN_FRAME]:.3f}s) "
        f"contactOffset={contact_unity} minFootZ={min_foot_z_all:.4f}m "
        f"maxSupSlide={max_sup_slide_mm:.2f}mm maxSupFloat={max_sup_float_mm:.2f}mm"
    )
    return poses_q, hips_pos_track, order


# ======================================================================================
# HIT 2: COMBAT HIGH KICK (57 frames / 0.9333s @ 60fps — Mixamo m08..m37 + Clean Recovery from m37 Onwards!)
# Preserves 100% of Assets/Characters/Niko/SourceFBX/high kick spin.fbx (high kick (2).fbx) through
# Mixamo frame 37 (f00..f28: soaring head-level roundhouse, slash, 180-deg back-spin & spin-catch),
# then replaces ONLY the clumsy recovery from Mixamo frame 37 onwards (f28..f56):
#   1. True C1 monotonic cubic SO(3) quaternion Hermite upsampling from 30fps Mixamo LINEAR keys.
#   2. Seamless 0.0000-deg entry directly from LowKick[f32] orthodox guard with calm f00..f09 arm sweep.
#   3. Fast, dramatic head-level high roundhouse (contact=f16 / 0.267s, Y~1.72m, Z~+1.01m) + authentic
#      Mixamo 180-deg back-spin & spin-catch landing through Mixamo frame 37 (f28 / 0.467s).
#   4. Clean Improved Recovery from m37 onwards (f28..f36): Left ball-of-foot stays 100% locked (zero
#      14cm scuff!) as Niko rises upright, locks eyes on target, and takes ONE crisp, deliberate rear
#      Right-foot step (zero floor-scraping double-shuffle!) into poised upright orthodox guard (f36).
#   5. Continuous freeze-free grounded settle (f36..f56 -> exact 0.0000-deg idle.json[f00]) with NO
#      extra second Left-foot step, and exact 0.0000-deg chain handoff at f36 into ComboTornadoKick[f00]!
# ======================================================================================
HIGH_REC_START_FRAME = 28    # Exact Mixamo frame 37.0 (spin-catch rise -> improved recovery starts here!)
HIGH_REC_PLANT_FRAME = 36    # Clean single Right-foot rear step plant (Mixamo m48.0 upright guard) == HIGH_CHAIN_FRAME


def remap_mixamo_high_frame(f):
    """C1-continuous monotonic PCHIP time-remap preserving Mixamo high kick (2).fbx [0..28] -> m[8..37]."""
    return eval_pchip([
        (0.0,   8.0),   # Skips static f01..f07; blends cleanly from LowKick[f32] orthodox stance
        (4.5,  12.5),   # Crisp forward load onto lead Left foot
        (8.0,  15.5),   # Right rear foot lifts & chambers high
        (12.0, 19.5),   # High soaring roundhouse chamber driving above waist
        (16.0, 23.0),   # PEAK HEAD-LEVEL IMPACT (0.2667s, dead-center along forward aim line!)
        (19.0, 25.5),   # Punchy straight-leg slash follow-through across target
        (23.0, 30.0),   # Authentic Mixamo 180-deg CCW back-spin on locked Left ball-of-foot!
        (26.0, 34.0),   # Authentic Mixamo spin-catch touchdown (both feet grounded!)
        (28.0, 37.0),   # EXACT Mixamo 37th frame -> hands off seamlessly into improved recovery!
    ], f)


def decompose_world_y_twist_swing(q):
    """Exact SO(3) decomposition q = twist_Y @ swing around glTF vertical axis +Y."""
    qn = q.normalized()
    twist = Quaternion((qn.w, 0.0, qn.y, 0.0))
    if twist.magnitude < 1e-6:
        twist = Quaternion((1.0, 0.0, 0.0, 0.0))
    else:
        twist.normalize()
    theta = 2.0 * math.atan2(twist.y, twist.w)
    swing = (twist.inverted() @ qn).normalized()
    return theta, swing


def high_kick_foot_support(f):
    """
    Returns (wL, wR) ground support weights preserving 0.00mm planted-foot grounding through
    authentic Mixamo m08..m37 and our clean single-step m37+ recovery (ZERO double foot shuffle!):
      - f00..f04.0: Right foot locked during opening Left load step from LowKick[f32]
      - f04.0..f06.0: Smooth weight transfer onto lead Left foot
      - f06.0..f36.0: Left ball-of-foot 100% locked across kick, back-spin, m37 catch & clean rear Right step!
      - f36.0..f38.5: Smooth weight transfer onto newly planted rear Right foot
      - f38.5..f56.0: Right ball-of-foot 100% locked while posture/guard relax smoothly into idle.json[f00]
    """
    if f <= 4.0:
        return (0.0, 1.0)
    if f < 6.0:
        w = smootherstep(4.0, 6.0, f)
        return (w, 1.0 - w)
    if f <= float(HIGH_REC_PLANT_FRAME):
        return (1.0, 0.0)
    if f < float(HIGH_REC_PLANT_FRAME) + 2.5:
        w = smootherstep(float(HIGH_REC_PLANT_FRAME), float(HIGH_REC_PLANT_FRAME) + 2.5, f)
        return (1.0 - w, w)
    return (0.0, 1.0)


def apply_mixamo_high_additive_polish(f, mix_world, order, parents, rest_world):
    """
    Anatomical parent-relative additive polish on top of high kick (2).fbx:
      - Snaps kicking Right knee straight (~8-12 deg) seamlessly across contact f16 into high slash
      - Gentle upright chest/head lift during the spin-catch rise (f22..f35) so Niko spots the target
        cleanly through m37 instead of staring at the floor — ZERO second Left-foot hop on idle settle!
    """
    imp_w = smootherstep(11.0, 15.5, f) * (1.0 - smootherstep(15.8, 17.6, f))
    slash_w = smootherstep(11.5, 16.0, f) * (1.0 - smootherstep(18.0, 21.0, f))
    # Subtle upright martial poise lift around m33..m37 (f22..f35, tapers cleanly to 0 before chain f36!)
    spin_lift_w = smootherstep(22.0, 26.5, f) * (1.0 - smootherstep(30.0, 35.5, f))
    # Keep Left foot flat on the turf during f36..f56 idle settle (prevents mid-blend 3.8cm float / 2nd foot lift!)
    idle_flat_w = smootherstep(36.0, 44.5, f) * (1.0 - smootherstep(44.5, 56.0, f))

    identity = Quaternion((1.0, 0.0, 0.0, 0.0))

    mix_d_world = {n: (mix_world[n] @ rest_world[n].inverted()).normalized() for n in order}
    rel_d = {}
    for n in order:
        p = parents[n]
        if p and p in mix_d_world:
            rel_d[n] = (mix_d_world[p].inverted() @ mix_d_world[n]).normalized()
        else:
            rel_d[n] = mix_d_world[n].copy()

    local_adds = {
        # Keep Left foot grounded near turf throughout idle settle (zero second foot step!)
        "LeftUpLeg": make_euler_gltf(pitch_deg=-3.5 * idle_flat_w),
        "LeftLeg": make_euler_gltf(pitch_deg=8.0 * idle_flat_w),
        "LeftFoot": make_euler_gltf(pitch_deg=-3.5 * idle_flat_w),
        # Kicking Right leg: razor-straight jaw/head-level roundhouse driving forward along aim line!
        "RightUpLeg": make_euler_gltf(
            pitch_deg=4.0 * slash_w,
            roll_deg=6.0 * slash_w,
        ),
        "RightLeg": make_euler_gltf(
            pitch_deg=26.0 * imp_w,
        ),
        "RightFoot": make_euler_gltf(
            pitch_deg=-14.0 * slash_w,
        ),
        # Upper torso: diagonal anime balance on strike + proud upright lift through spin-catch m37!
        "Spine1": make_euler_gltf(
            pitch_deg=6.5 * spin_lift_w,
            yaw_deg=-3.0 * slash_w,
            roll_deg=3.5 * slash_w,
        ),
        "Spine2": make_euler_gltf(
            pitch_deg=6.5 * spin_lift_w,
            yaw_deg=-3.0 * slash_w,
            roll_deg=3.5 * slash_w,
        ),
        # Head: spots target crisply coming out of the spin-catch at m37!
        "Neck": make_euler_gltf(pitch_deg=5.0 * spin_lift_w, yaw_deg=5.0 * spin_lift_w),
        "Head": make_euler_gltf(pitch_deg=10.0 * spin_lift_w, yaw_deg=12.0 * spin_lift_w),
        # Arms: crisp counter-balance separation on high strike
        "RightArm": make_euler_gltf(pitch_deg=-10.0 * slash_w, roll_deg=6.0 * slash_w),
    }

    mod_d_world = {}
    mod_world = {}
    for n in order:
        p = parents[n]
        if not p or p not in mod_d_world:
            mod_d_world[n] = rel_d[n].copy()
        else:
            add_q = local_adds.get(n, identity)
            mod_rel = (rel_d[n] @ add_q).normalized()
            mod_d_world[n] = (mod_d_world[p] @ mod_rel).normalized()
        mod_world[n] = (mod_d_world[n] @ rest_world[n]).normalized()

    out_local = {}
    for n in order:
        p = parents[n]
        if p and p in mod_world:
            out_local[n] = (mod_world[p].inverted() @ mod_world[n]).normalized()
        else:
            out_local[n] = mod_world[n].copy()
    return out_local


def build_high_kick_m37_recovery_world(u, start_world, end_world, order, parents, rest_world):
    """
    Replaces ONLY Mixamo's clumsy recovery from frame 37 onwards (m37 -> m48, u in [0..1]):
      - Exact 0.0000-deg seam with Mixamo m37.0 at u=0.0 and upright orthodox guard m48.0 at u=1.0
      - Keeps lead Left ball-of-foot 100% locked (zero 14cm floor scuff!) while pivoting cleanly
        CCW (+61 deg) and rising smoothly upright into proud martial combat posture
      - Lifts Right foot cleanly (~6-8cm off turf, zero 1.9cm scrape!) in ONE crisp deliberate rear
        step directly into balanced dual-foot orthodox guard!
    """
    identity = Quaternion((1.0, 0.0, 0.0, 0.0))

    d_start = {n: (start_world[n] @ rest_world[n].inverted()).normalized() for n in order}
    d_end = {n: (end_world[n] @ rest_world[n].inverted()).normalized() for n in order}

    rel_start = {}
    rel_end = {}
    for n in order:
        p = parents[n]
        if p and p in d_start:
            rel_start[n] = (d_start[p].inverted() @ d_start[n]).normalized()
            rel_end[n] = (d_end[p].inverted() @ d_end[n]).normalized()
        else:
            rel_start[n] = d_start[n].copy()
            rel_end[n] = d_end[n].copy()

    # Exact CCW world-Y twist-swing for Hips (m37 twY=-103.7 -> m48 twY=-42.8 = +60.9 deg CCW!)
    th0, sw0 = decompose_world_y_twist_swing(d_start["Hips"])
    th1, sw1 = decompose_world_y_twist_swing(d_end["Hips"])
    delta_ccw = (th1 - th0) % (2.0 * math.pi)
    if delta_ccw > math.pi:
        delta_ccw -= 2.0 * math.pi

    # Nonzero-entry smooth ease-out matching incoming m36..m37 rotational momentum cleanly!
    yaw_u = eval_pchip([
        (0.00, 0.00),
        (0.25, 0.30),
        (0.55, 0.68),
        (0.82, 0.93),
        (1.00, 1.00),
    ], u)
    theta = th0 + delta_ccw * yaw_u

    tilt_u = eval_pchip([
        (0.00, 0.00),
        (0.25, 0.36),
        (0.55, 0.74),
        (0.82, 0.95),
        (1.00, 1.00),
    ], u)
    sw1_aligned = sw1 if sw0.dot(sw1) >= 0.0 else -sw1
    swing = sw0.slerp(sw1_aligned, tilt_u).normalized()
    hips_d_world = (Quaternion(AX_YAW, theta) @ swing).normalized()

    # Smooth zero-boundary bells (strictly 0.0 at u=0 & u=1 -> 0.0000-deg seams at f28 & f36!)
    # Crisp, deliberate Right-foot step-back clearance (~6-8cm off turf -> zero floor scrape!)
    step_bell = smootherstep(0.05, 0.44, u) * (1.0 - smootherstep(0.56, 0.96, u))
    poise_bell = smootherstep(0.05, 0.40, u) * (1.0 - smootherstep(0.60, 1.0, u))

    rec_adds = {
        # Crisp upright chest poise & eyes snapping dead-straight onto target
        "Spine1": make_euler_gltf(pitch_deg=4.0 * poise_bell),
        "Spine2": make_euler_gltf(pitch_deg=4.0 * poise_bell),
        "Head": make_euler_gltf(pitch_deg=4.0 * poise_bell, yaw_deg=8.0 * poise_bell),
        # ONE deliberate, crisp Right-foot rear step arc (~5-6cm clean turf clearance, plants solidly ONCE at u=1!)
        "RightUpLeg": make_euler_gltf(pitch_deg=14.0 * step_bell, roll_deg=-5.0 * step_bell),
        "RightLeg": make_euler_gltf(pitch_deg=-32.0 * step_bell),
        "RightFoot": make_euler_gltf(pitch_deg=-12.0 * step_bell),
    }

    limb_u = eval_pchip([
        (0.00, 0.00),
        (0.25, 0.28),
        (0.55, 0.65),
        (0.82, 0.92),
        (1.00, 1.00),
    ], u)

    mod_d_world = {}
    mod_world = {}
    for n in order:
        p = parents[n]
        if not p or p not in mod_d_world:
            mod_d_world[n] = hips_d_world
        else:
            qa = rel_start[n]
            qb = rel_end[n]
            if qa.dot(qb) < 0.0:
                qb = -qb
            base_rel = qa.slerp(qb, limb_u).normalized()
            add_q = rec_adds.get(n, identity)
            mod_rel = (base_rel @ add_q).normalized()
            mod_d_world[n] = (mod_d_world[p] @ mod_rel).normalized()
        mod_world[n] = (mod_d_world[n] @ rest_world[n]).normalized()
    return mod_world


def export_mixamo_high_kick(out_path, clip_name, entry_pose_q=None, entry_hips=None, entry_blend_end=5):
    """
    Retargets Assets/Characters/Niko/SourceFBX/high kick spin.fbx (high kick (2).fbx) onto Niko's
    65-bone rig preserving the authentic Mixamo kick + 180-deg back-spin + spin-catch through frame 37
    (f00..f28, via C1 cubic SO(3) quaternion Hermite upsampling), then cleanly improves ONLY the recovery
    from frame 37 onwards (f28..f36 single crisp rear step on locked Left foot -> f36..f56 freeze-free
    settle into idle.json[f00] with zero second foot shuffle and 0.0000-deg seams!).
    """
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    idle_q0, idle_hips0 = load_idle_pose_f0(order, rest_local, rest_pos)
    identity = Quaternion((1.0, 0.0, 0.0, 0.0))

    r_finger_bones = [n for n in order if n.startswith("RightHand") and n != "RightHand"]
    l_finger_bones = [n for n in order if n.startswith("LeftHand") and n != "LeftHand"]
    arm_entry_bones = {
        "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand",
        "RightShoulder", "RightArm", "RightForeArm", "RightHand",
    }

    num_samples = HIGH_LAST_FRAME + 1
    duration = HIGH_LAST_FRAME / FPS

    # --- Step 1: Pre-sample integer Mixamo frames [1..51] & evaluate via C1 cubic SO(3) spline ---
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=SRC_MIXAMO_HIGH_FBX)
    m_arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    m_deps = bpy.context.evaluated_depsgraph_get()
    m_rot_w = m_arm.matrix_world.to_quaternion().normalized()
    m_M = m_arm.matrix_world

    m_bmap = {b.name.replace("mixamorig:", ""): b.name for b in m_arm.pose.bones}
    mix_rest_hips_z = (m_M @ m_arm.data.bones[m_bmap["Hips"]].head_local).z
    mix_rest_world_gltf = {
        clean: bl_quat_to_gltf((m_rot_w @ m_arm.data.bones[bname].matrix_local.to_quaternion()).normalized())
        for clean, bname in m_bmap.items()
    }

    mix_world_keys = {n: [] for n in order}
    mix_hips_z_keys = []
    for mf in range(1, 52):
        bpy.context.scene.frame_set(mf)
        m_deps.update()
        for n in order:
            if n in m_bmap:
                pb = m_arm.pose.bones[m_bmap[n]]
                anim_gltf_q = bl_quat_to_gltf((m_rot_w @ pb.matrix.to_quaternion()).normalized())
                d_w = (anim_gltf_q @ mix_rest_world_gltf[n].inverted()).normalized()
                q_w = (d_w @ rest_world[n]).normalized()
            else:
                q_w = rest_world[n].copy()
            if mix_world_keys[n] and mix_world_keys[n][-1].dot(q_w) < 0.0:
                q_w = -q_w
            mix_world_keys[n].append(q_w)
        mix_hips_z_keys.append((float(mf), (m_M @ m_arm.pose.bones[m_bmap["Hips"]].head).z))

    def sample_mix_cubic(sf):
        idx_f = sf - 1.0
        mw = {n: eval_quat_cubic(mix_world_keys[n], idx_f) for n in order}
        hz = eval_pchip(mix_hips_z_keys, sf)
        return mw, hz

    rec_start_world, rec_start_hz = sample_mix_cubic(37.0)
    rec_end_world, rec_end_hz = sample_mix_cubic(48.0)

    sampled_mix_world = []
    sampled_mix_hips_z = []
    for i in range(num_samples):
        fi = float(i)
        if i <= HIGH_REC_START_FRAME:
            mw, hz = sample_mix_cubic(remap_mixamo_high_frame(fi))
        elif i < HIGH_REC_PLANT_FRAME:
            u = (fi - float(HIGH_REC_START_FRAME)) / float(HIGH_REC_PLANT_FRAME - HIGH_REC_START_FRAME)
            mw = build_high_kick_m37_recovery_world(u, rec_start_world, rec_end_world, order, parents, rest_world)
            hz = rec_start_hz + (rec_end_hz - rec_start_hz) * smootherstep(0.0, 1.0, u)
        else:
            # Post-plant grounded settle (f36..f56): gentle m48.0..m51.0 progression overlapping idle ease
            sf_post = eval_pchip([
                (float(HIGH_REC_PLANT_FRAME), 48.0),
                (float(HIGH_REC_PLANT_FRAME + 9), 50.4),
                (float(HIGH_LAST_FRAME), 51.0),
            ], fi)
            mw, hz = sample_mix_cubic(sf_post)
        sampled_mix_world.append(mw)
        sampled_mix_hips_z.append(hz)

    # --- Step 2: Load refined Niko rig, build polished poses, pin grounded soles & solve foot-locked root ---
    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()
    M = arm.matrix_world
    niko_rest_hips_z = (M @ arm.data.bones[deform_map["Hips"]].head_local).z
    height_ratio = niko_rest_hips_z / max(1e-4, mix_rest_hips_z)

    raw_frames = []
    for i in range(num_samples):
        fi = float(i)
        q_local = apply_mixamo_high_additive_polish(fi, sampled_mix_world[i], order, parents, rest_world)

        # Clenched combat fists from LowKick handoff through full 360-spin, relaxing cleanly into idle!
        fist_w = eval_pchip([
            (0.0, 1.0), (float(HIGH_CHAIN_FRAME), 1.0), (42.0, 0.85), (49.0, 0.15), (float(HIGH_LAST_FRAME), 0.0),
        ], fi)
        if fist_w > 1e-4:
            f_deltas = {}
            f_deltas.update(build_hand_finger_deltas("Left", 1.0, 0.0))
            f_deltas.update(build_hand_finger_deltas("Right", 1.0, 0.0))
            q_fists = build_pose_from_deltas(rest_local, rest_world, order, parents, f_deltas, identity)
            for bn in l_finger_bones + r_finger_bones:
                qa = q_local[bn]
                qb = q_fists[bn]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[bn] = qa.slerp(qb, fist_w).normalized()

        hp_y = (sampled_mix_hips_z[i] * height_ratio) / scale_factor
        hp = Vector((idle_hips0.x, hp_y, idle_hips0.z))

        # Exact LowKick[f32] entry blend (0.0000-deg seam; calm f00..f09 arm sweep avoids elbow drop!)
        if entry_pose_q is not None and entry_blend_end is not None and i < 9:
            w_ent_body = 1.0 - smootherstep(0.0, float(entry_blend_end), fi)
            w_ent_arms = 1.0 - smootherstep(0.0, 9.0, fi)
            for bn in order:
                w_b = w_ent_arms if bn in arm_entry_bones else w_ent_body
                if w_b > 1e-5:
                    qa = q_local[bn]
                    qb = entry_pose_q[bn]
                    if qa.dot(qb) < 0.0:
                        qb = -qb
                    q_local[bn] = qa.slerp(qb, w_b).normalized()
            if entry_hips is not None and w_ent_body > 1e-5:
                hp = hp.lerp(entry_hips, w_ent_body)

        # Exact idle.json[f00] recovery blend (f36..f56 -> continuous freeze-free settle, NEVER alters f36!)
        if i > HIGH_CHAIN_FRAME:
            t_rec = (fi - float(HIGH_CHAIN_FRAME)) / float(HIGH_LAST_FRAME - HIGH_CHAIN_FRAME)
            w_idle = eval_pchip([
                (0.00, 0.00),
                (0.22, 0.23),
                (0.55, 0.64),
                (0.84, 0.95),
                (1.00, 1.00),
            ], t_rec)
            for bn in order:
                qa = q_local[bn]
                qb = idle_q0[bn]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[bn] = qa.slerp(qb, w_idle).normalized()
            hp = hp.lerp(idle_hips0, w_idle)

        apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()
        l_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("LeftFoot", "LeftToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("LeftFoot", "LeftToeBase")]
        r_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("RightFoot", "RightToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("RightFoot", "RightToeBase")]
        wL, wR = high_kick_foot_support(fi)
        sup_z = wL * min(l_zs) + wR * min(r_zs)
        raw_low_z = min(sup_z, min(l_zs), min(r_zs))
        raw_frames.append((q_local, hp, raw_low_z))

    # --- Step 3: Exact sole floor pinning (0.006m) + exact 0.00mm Foot-Locked World Root Motion ---
    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []
    root_track = []
    up_curve = []
    poses_q = []

    contact_foot_bl = None
    min_foot_z_all = 999.0
    max_hip_y = -999.0
    min_hip_y = 999.0

    world_root_xy = Vector((0.0, 0.0))
    prev_lball_xy = None
    prev_rball_xy = None
    prev_world_lball = None
    prev_world_rball = None
    max_sup_slide_mm = 0.0
    max_sup_float_mm = 0.0

    for i in range(num_samples):
        q_local, hp, raw_low_z = raw_frames[i]
        hp = hp.copy()
        hp.y += (0.006 - raw_low_z) / scale_factor

        apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()
        l_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("LeftFoot", "LeftToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("LeftFoot", "LeftToeBase")]
        r_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("RightFoot", "RightToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("RightFoot", "RightToeBase")]
        low_z = min(min(l_zs), min(r_zs))

        min_foot_z_all = min(min_foot_z_all, low_z)
        max_hip_y = max(max_hip_y, hp.y)
        min_hip_y = min(min_hip_y, hp.y)

        if i == HIGH_CONTACT_FRAME:
            pts = [M @ arm.pose.bones[deform_map[bn]].head for bn in ("RightFoot", "RightToeBase")]
            contact_foot_bl = sum(pts, Vector((0.0, 0.0, 0.0))) / float(len(pts))

        lball_bl = M @ arm.pose.bones[deform_map["LeftToeBase"]].head
        rball_bl = M @ arm.pose.bones[deform_map["RightToeBase"]].head
        lball_xy = Vector((lball_bl.x, lball_bl.y))
        rball_xy = Vector((rball_bl.x, rball_bl.y))
        wL, wR = high_kick_foot_support(float(i))
        if i > 0:
            dL = lball_xy - prev_lball_xy
            dR = rball_xy - prev_rball_xy
            world_root_xy = world_root_xy - (dL * wL + dR * wR)
            if wL >= 0.999:
                slide_mm = ((world_root_xy + lball_xy) - prev_world_lball).length * 1000.0
                max_sup_slide_mm = max(max_sup_slide_mm, slide_mm)
                max_sup_float_mm = max(max_sup_float_mm, (min(l_zs) - 0.006) * 1000.0)
            elif wR >= 0.999:
                slide_mm = ((world_root_xy + rball_xy) - prev_world_rball).length * 1000.0
                max_sup_slide_mm = max(max_sup_slide_mm, slide_mm)
                max_sup_float_mm = max(max_sup_float_mm, (min(r_zs) - 0.006) * 1000.0)
        prev_world_lball = world_root_xy + lball_xy
        prev_world_rball = world_root_xy + rball_xy
        prev_lball_xy = lball_xy
        prev_rball_xy = rball_xy

        root_fwd_val = -world_root_xy.y / scale_factor
        root_lat_val = -world_root_xy.x / scale_factor
        root_track.extend([round(root_fwd_val, 5), round(root_lat_val, 5)])

        for name in order:
            qn = q_local[name]
            if bone_tracks_q[name] and bone_tracks_q[name][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[name].append(qn)

        poses_q.append(q_local)
        hips_pos_track.append(hp)

    for hp in hips_pos_track:
        up_norm = clamp((hp.y - min_hip_y) / max(1e-4, max_hip_y - min_hip_y), 0.0, 1.0)
        up_curve.append(round(up_norm, 4))

    contact_unity = [
        round(-contact_foot_bl.x, 4),
        round(contact_foot_bl.z, 4),
        round(-contact_foot_bl.y, 4),
    ]

    times = [round(i / FPS, 5) for i in range(num_samples)]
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

    clip_json = {
        "name": clip_name,
        "duration": round(duration, 4),
        "fps": FPS,
        "lastFrame": HIGH_LAST_FRAME,
        "contactFrame": HIGH_CONTACT_FRAME,
        "cancelFrame": HIGH_CHAIN_FRAME,
        "contactFoot": "RightFoot",
        "contactLocalOffset": contact_unity,
        "authoredUpMax": round((max_hip_y - min_hip_y) * scale_factor, 4),
        "times": times,
        "root": root_track,
        "upCurve": up_curve,
        "bones": bones_out,
    }

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(clip_json, f, separators=(",", ":"))

    print(
        f"EXPORTED {os.path.basename(out_path)} (Mixamo-360Spin): {num_samples}f ({duration:.4f}s @ {FPS:g}fps) "
        f"contact=f{HIGH_CONTACT_FRAME}({times[HIGH_CONTACT_FRAME]:.3f}s) "
        f"chain=f{HIGH_CHAIN_FRAME}({times[HIGH_CHAIN_FRAME]:.3f}s) "
        f"contactOffset={contact_unity} minFootZ={min_foot_z_all:.4f}m "
        f"maxSupSlide={max_sup_slide_mm:.2f}mm maxSupFloat={max_sup_float_mm:.2f}mm"
    )
    return poses_q, hips_pos_track, order


# ======================================================================================
# HIT 3: COMBO TORNADO KICK FINISHER (82 frames / 1.3500s @ 60fps)
# Preserves our dramatic aerial CCW tornado kick finisher with exact 0.0000-deg entry seam
# from HighKick[f35], landing cleanly into the classic anime forward-back 3-point superhero lunge:
#   - Front Left anchor lunge leg (horizontal thigh, vertical shin, 100% flat Left sole)
#   - Trailing Right rear lunge leg (long diagonal back-right stretch, natural soft knee dip, forefoot/toes)
#   - Right arm planted forward-center on widely splayed open 5-finger tripod beside Left foot
#   - Left arm swept high & back behind head with sleek anime extended-index / cascaded-finger gesture
#   - Living hero hold (f50..f61) -> natural stand-up & trailing Right leg step-in -> exact idle.json[f00]
# ======================================================================================
def sample_combo_tornado_channels(f):
    B = ANCHOR_HIGH_TO_TORNADO

    lag_env = smoothstep(0.0, 4.0, f) * (1.0 - smoothstep(70.0, 81.0, f))
    f_sp = f - 1.4 * lag_env
    f_hd = f - 1.0 * lag_env

    hips_pitch = eval_pchip([
        (0, B["hips_pitch"]), (6, -42.0), (11, -38.0), (15, -16.0),
        (18, 16.0), (23, 10.0), (26, 18.0), (29, 24.0),
        (33, -18.0), (37, -50.0), (41, -38.0), (44, -22.0),           # Dramatic corkscrew dive-gather -> elevated touchdown brace!
        (47, -18.0), (50, -29.0), (56, -29.0), (61, -27.0),
        (68, -14.0), (74, -6.0), (81, -2.0),
    ], f)

    hips_roll = eval_pchip([
        (0, B["hips_roll"]), (6, 18.0), (12, 14.0), (16, 4.0),
        (18, -10.0), (23, -44.0), (26, -68.0), (29, -74.0),
        (33, -80.0), (37, -56.0), (41, -28.0), (44, -10.0),           # Unwinds corkscrew banking smoothly right into touchdown!
        (47, -4.0), (50, -4.0), (56, -4.0), (61, -3.0),
        (68, -1.0), (75, 0.0), (81, 0.0),
    ], f)

    hips_yaw = eval_pchip([
        (0, B["hips_yaw"]), (5, 96.0), (10, 194.0), (14, 282.0),
        (18, 352.0), (22, 396.0), (25, 424.0), (28, 440.0), (29, 446.0),
        (32, 504.0), (35, 574.0), (38, 638.0), (41, 684.0),           # Explosive continuous CCW spin carry-through!
        (44, 706.0), (47, 712.0), (50, 712.0), (56, 712.0), (61, 712.0),  # Locks cleanly onto user 3-point yaw (~-8 deg)!
        (70, 718.0), (81, 720.0),
    ], f)

    spine_pitch = eval_pchip([
        (0, B["spine_pitch"]), (6, -38.0), (12, -32.0), (16, -10.0),
        (18, 22.0), (23, 16.0), (27, 28.0), (29, 34.0),
        (33, -10.0), (38, -32.0), (44, -34.0),
        (47, -38.0), (50, -45.0), (56, -46.0), (61, -42.0),           # Natural superhero forward torso line reaching floor cleanly!
        (69, -15.0), (75, -5.0), (81, -1.0),
    ], f_sp)

    spine_yaw = eval_pchip([
        (0, B["spine_yaw"]), (6, 46.0), (12, 50.0), (16, 32.0),
        (22, 16.0), (27, -20.0), (29, -28.0),
        (33, 24.0), (38, 24.0), (44, 18.0),
        (47, 20.0), (50, 22.0), (56, 22.0), (61, 18.0),               # Squares Right shoulder forward-center, sweeps Left shoulder back!
        (70, 6.0), (81, 0.0),
    ], f_sp)

    spine_roll = eval_pchip([
        (0, B["spine_roll"]), (7, -16.0), (14, 2.0), (23, 20.0),
        (29, 30.0), (34, 22.0), (41, 4.0),
        (47, -14.0), (50, -18.0), (56, -18.0), (61, -15.0),           # Gently drops Right shoulder toward floor, elevates Left!
        (70, -3.0), (81, 0.0),
    ], f_sp)

    head_pitch = eval_pchip([
        (0, B["head_pitch"]), (7, 30.0), (13, 18.0), (18, -8.0),
        (25, -10.0), (29, -16.0),
        (34, 16.0), (39, 26.0), (44, 40.0),
        (47, 52.0), (50, 61.0), (56, 62.0), (61, 56.0),               # Fierce forward glare straight down the attack line!
        (70, 20.0), (76, 5.0), (81, 0.0),
    ], f_hd)

    head_yaw = eval_pchip([
        (0, B["head_yaw"]), (5, 42.0), (11, 54.0), (16, 22.0),
        (23, -22.0), (28, -46.0), (29, -50.0),
        (34, -14.0), (39, 8.0), (45, 5.0),
        (47, 4.0), (50, 4.0), (56, 4.0), (61, 4.0),                   # Locks eyes dead-forward!
        (72, 2.0), (81, 0.0),
    ], f_hd)

    head_roll = eval_pchip([
        (0, B["head_roll"]), (10, 0.0), (43, 0.0),
        (50, 10.0), (56, 10.0), (61, 8.0), (72, 0.0), (81, 0.0),
    ], f_hd)

    # --- RIGHT LEG: Rear Trailing Lunge Leg (sweeps cleanly behind from tornado kick -> natural low knee dip & forefoot plant!) ---
    r_hip_pitch = eval_pchip([
        (0, B["r_hip_pitch"]), (5, 24.0), (11, 78.0), (18, 98.0),
        (22, 24.0), (24.5, -36.0), (26.5, -24.0),
        (28, 4.0), (29, 14.0),
        (32, 46.0), (35, 58.0), (38, 28.0), (42, -3.0),
        (47, -19.0), (50, -24.0), (56, -24.5), (61, -22.0),           # Diagonal back-down trailing lunge matching Left sole Z=0.006m!
        (68, 26.0), (74, 14.0), (81, 0.0),                            # Natural forward step-through to idle!
    ], f)

    r_hip_yaw = eval_pchip([
        (0, B["r_hip_yaw"]), (10, -8.0), (18, -14.0), (25, -18.0),
        (29, -6.0), (35, 8.0), (43, -4.0),
        (47, -6.0), (50, -8.0), (56, -8.0), (61, -6.0),
        (71, -2.0), (81, 0.0),
    ], f)

    r_hip_roll = eval_pchip([
        (0, B["r_hip_roll"]), (7, -14.0), (14, -16.0), (18, -18.0),
        (24, -30.0), (28, -54.0), (29, -58.0),
        (32, -56.0), (35, -44.0), (39, -24.0), (44, -16.0),
        (47, -14.0), (50, -14.0), (56, -14.0), (61, -12.0),           # Natural athletic rear-leg width (zero awkward split!)
        (71, -5.0), (81, -2.0),
    ], f)

    r_knee_pitch = eval_pchip([
        (0, B["r_knee_pitch"]), (5, -62.0), (11, -116.0), (18, -120.0),
        (24, -124.0), (26, -108.0), (27, -62.0), (28, -18.0),
        (29, -2.0), (32, -2.0), (35, -10.0), (38, -22.0), (43, -29.0),
        (47, -33.0), (50, -36.5), (56, -37.0), (61, -34.0),           # Authentic runner's lunge low knee dip matching Left foot plane!
        (68, -68.0), (74, -22.0), (81, -6.0),                         # Clean swing-knee bend stepping forward to idle!
    ], f)

    r_foot_pitch = eval_pchip([
        (0, B["r_foot_pitch"]), (8, -24.0), (18, -32.0), (25, -42.0),
        (28, -52.0), (29, -56.0), (33, -44.0), (38, -12.0), (43, 24.0),
        (47, 46.0), (50, 52.0), (56, 53.0), (61, 48.0),               # Grounded forefoot/toes plant with raised sprinter heel!
        (68, -12.0), (74, 2.0), (81, 0.0),
    ], f)

    r_foot_roll = eval_pchip([
        (0, 0.0), (43, 0.0), (47, 4.0), (50, 6.0), (56, 6.0), (61, 5.0), (72, 1.0), (81, 0.0),
    ], f)

    # --- LEFT LEG: Front Deep-Lunge Anchor Leg (drops Hips to Z~0.51m, vertical shin, 100% FLAT Left sole!) ---
    l_hip_pitch = eval_pchip([
        (0, B["l_hip_pitch"]), (6, 72.0), (12, 56.0),
        (18, -34.0),
        (22, 48.0), (25, 22.0), (28, -14.0), (29, -20.0),
        (33, -10.0), (37, 26.0), (42, 74.0),
        (47, 114.0), (50, 130.0), (56, 132.0), (61, 125.0),           # Deep superhero front lunge dropping pelvis to Z~0.51m!
        (68, 56.0), (74, 16.0), (81, 0.0),
    ], f)

    l_hip_yaw = eval_pchip([
        (0, B["l_hip_yaw"]), (10, 12.0), (18, 4.0), (29, 10.0),
        (42, 14.0), (47, 18.0), (50, 20.0), (56, 20.0), (61, 18.0),   # Points Left knee & foot cleanly forward!
        (71, 6.0), (81, 0.0),
    ], f)

    l_hip_roll = eval_pchip([
        (0, B["l_hip_roll"]), (7, 14.0), (13, 12.0), (18, 6.0),
        (24, 34.0), (28, 58.0), (29, 62.0),
        (33, 44.0), (38, 28.0), (43, 20.0),
        (47, 18.0), (50, 18.0), (56, 18.0), (61, 16.0),               # Clean athletic forward lunge (zero awkward side-split!)
        (69, 8.0), (75, 4.0), (81, 2.0),
    ], f)

    l_knee_pitch = eval_pchip([
        (0, B["l_knee_pitch"]), (6, -92.0), (12, -82.0),
        (18, -4.0),
        (22, -84.0), (25, -66.0), (28, -24.0), (29, -18.0),
        (34, -46.0), (39, -64.0), (44, -84.0),
        (47, -108.0), (50, -122.0), (56, -124.0), (61, -117.0),       # Deep vertical front lunge shin!
        (68, -56.0), (74, -20.0), (81, -6.0),
    ], f)

    l_foot_pitch = eval_pchip([
        (0, B["l_foot_pitch"]), (7, 24.0), (13, 14.0),
        (18, -46.0),
        (24, -26.0), (29, -44.0), (34, -22.0), (42, 6.0),
        (47, 18.0), (50, 22.0), (56, 22.0), (61, 20.0),               # 100% FLAT Left sole on turf!
        (68, 8.0), (74, 2.0), (81, 0.0),
    ], f)

    l_foot_roll = eval_pchip([
        (0, 0.0), (42, 0.0),
        (47, -8.0), (50, -10.0), (56, -10.0), (61, -8.0),             # Zero twisted ankle — natural flat foot!
        (68, -2.0), (75, 0.0), (81, 0.0),
    ], f)

    # --- LEFT ARM: Swept DIAGONALLY HIGH & BACK-LEFT Above Head/Shoulder + Sleek Extended-Index Anime Gesture! ---
    l_sh_pitch = eval_pchip([
        (0, B["l_sh_pitch"]), (7, -12.0), (13, 16.0), (18, 22.0), (25, 12.0), (29, -14.0),
        (36, 12.0), (44, -6.0),
        (47, -16.0), (50, -22.0), (56, -22.0), (61, -18.0),
        (71, -3.0), (81, 0.0),
    ], f)
    l_sh_roll = eval_pchip([
        (0, B["l_sh_roll"]), (7, 16.0), (14, 16.0), (18, 18.0), (25, 10.0), (29, 22.0),
        (36, 16.0), (44, 18.0),
        (47, 24.0), (50, 30.0), (56, 30.0), (61, 26.0),
        (72, 6.0), (81, 0.0),
    ], f)
    l_arm_pitch = eval_pchip([
        (0, B["l_arm_pitch"]), (6, -54.0), (12, -10.0),
        (15, 78.0), (18, 122.0),
        (22, 52.0), (25, -14.0), (29, -60.0),
        (33, 38.0), (37, 84.0), (43, -12.0),
        (47, -46.0), (50, -58.0), (56, -60.0), (61, -54.0),           # Sweeps diagonally HIGH & BACK-LEFT right above head level!
        (71, -16.0), (81, 0.0),
    ], f)
    l_arm_yaw = eval_pchip([
        (0, B["l_arm_yaw"]), (7, -28.0), (14, 24.0), (18, 16.0),
        (25, 34.0), (29, -34.0), (35, -18.0), (42, -20.0),
        (47, -26.0), (50, -30.0), (56, -30.0), (61, -26.0),           # Keeps wing cleanly swept out-back-left (visible beside head!)
        (72, -8.0), (81, 0.0),
    ], f)
    l_arm_roll = eval_pchip([
        (0, B["l_arm_roll"]), (7, 54.0), (14, 52.0), (18, 32.0),
        (25, 28.0), (29, 82.0), (34, 78.0), (42, 78.0),
        (47, 88.0), (50, 96.0), (56, 98.0), (61, 90.0),               # Extends boldly diagonally UP-OUT-LEFT matching reference!
        (71, 32.0), (81, 4.0),
    ], f)
    l_forearm_pitch = eval_pchip([
        (0, B["l_forearm_pitch"]), (7, 44.0), (14, 46.0), (18, 26.0),
        (25, 88.0), (29, 10.0), (34, 14.0), (42, 20.0),
        (47, 14.0), (50, 10.0), (56, 10.0), (61, 12.0),               # Long sleek arm silhouette matching reference!
        (71, 20.0), (81, 14.0),
    ], f)
    l_forearm_yaw = eval_pchip([
        (0, 0.0), (42, 0.0),
        (47, 38.0), (50, 50.0), (56, 50.0), (61, 44.0),               # Smooth crease-free pronation turning thumb down!
        (72, 10.0), (81, 0.0),
    ], f)
    l_forearm_roll = eval_pchip([
        (0, B["l_forearm_roll"]), (8, -14.0), (18, 16.0), (25, 20.0), (29, -20.0), (42, -6.0),
        (47, 0.0), (50, 0.0), (56, 0.0), (61, 0.0), (81, 0.0),
    ], f)
    l_hand_pitch = eval_pchip([
        (0, B["l_hand_pitch"]), (8, -22.0), (18, -28.0), (25, 20.0), (29, -28.0), (42, -6.0),
        (47, -6.0), (50, -8.0), (56, -8.0), (61, -6.0),
        (72, -2.0), (81, 0.0),
    ], f)
    l_hand_yaw = eval_pchip([(0, 0.0), (43, 0.0), (50, 6.0), (56, 6.0), (61, 4.0), (72, 0.0), (81, 0.0)], f)
    l_hand_roll = eval_pchip([
        (0, B["l_hand_roll"]), (18, 12.0), (29, -14.0), (43, 0.0),
        (50, -6.0), (56, -6.0), (61, -4.0), (72, 0.0), (81, 0.0),
    ], f)

    # --- RIGHT ARM: Forward-Center 3-Point Open-Hand Floor Anchor Beside Left Foot (smooth deltoid, zero pinch!) ---
    r_sh_pitch = eval_pchip([
        (0, B["r_sh_pitch"]), (7, 16.0), (14, 20.0), (18, 22.0), (25, 14.0), (29, -14.0),
        (36, 16.0), (44, 16.0),
        (47, 16.0), (50, 18.0), (56, 18.0), (61, 16.0),               # Smooth natural clavicle protraction!
        (72, 4.0), (81, 0.0),
    ], f)
    r_sh_roll = eval_pchip([
        (0, B["r_sh_roll"]), (7, -16.0), (14, -16.0), (18, -18.0), (25, -8.0), (29, -22.0),
        (36, -16.0), (44, 2.0),
        (47, 8.0), (50, 10.0), (56, 10.0), (61, 8.0),                 # Smooth round Right deltoid (no shoulder cap crease!)
        (72, 2.0), (81, 0.0),
    ], f)
    r_arm_pitch = eval_pchip([
        (0, B["r_arm_pitch"]), (6, 76.0), (12, 46.0),
        (15, 102.0), (18, 126.0),
        (22, 52.0), (25, 48.0), (29, -46.0),
        (33, -86.0), (38, -28.0), (43, 30.0),
        (47, 64.0), (50, 76.0), (56, 77.0), (61, 71.0),               # Plants forward-center right in front of torso beside Left foot!
        (68, 30.0), (75, 8.0), (81, 0.0),
    ], f)
    r_arm_yaw = eval_pchip([
        (0, B["r_arm_yaw"]), (7, -34.0), (14, -26.0), (18, -14.0),
        (25, -38.0), (29, 36.0), (35, 24.0), (43, 0.0),
        (47, -10.0), (50, -14.0), (56, -14.0), (61, -10.0),           # Shares pronation cleanly at upper arm!
        (72, 0.0), (81, 0.0),
    ], f)
    r_arm_roll = eval_pchip([
        (0, B["r_arm_roll"]), (7, -46.0), (14, -50.0), (18, -30.0),
        (25, -24.0), (29, -82.0), (34, -78.0), (42, -10.0),
        (47, -2.0), (50, -2.0), (56, -2.0), (61, -2.0),               # Natural hanging deltoid angle -> 100% smooth shoulder!
        (72, -3.0), (81, -4.0),
    ], f)
    r_forearm_pitch = eval_pchip([
        (0, B["r_forearm_pitch"]), (7, 46.0), (14, 58.0), (18, 24.0),
        (25, 98.0), (29, 16.0), (34, 12.0), (42, 12.0),
        (47, 6.0), (50, 2.0), (56, 2.0), (61, 5.0),                   # Full clean athletic reach planting all 5 fingertips on floor!
        (70, 22.0), (81, 14.0),
    ], f)
    r_forearm_yaw = eval_pchip([
        (0, 0.0), (42, 0.0),
        (47, -36.0), (50, -46.0), (56, -46.0), (61, -40.0),           # Levels thumb & all 4 splayed fingers flat onto floor!
        (72, -10.0), (81, 0.0),
    ], f)
    r_forearm_roll = eval_pchip([
        (0, B["r_forearm_roll"]), (8, 14.0), (18, -16.0), (25, -20.0), (29, 20.0), (42, 6.0),
        (47, 0.0), (50, 0.0), (56, 0.0), (61, 0.0), (81, 0.0),
    ], f)
    r_hand_pitch = eval_pchip([
        (0, B["r_hand_pitch"]), (8, 16.0), (18, -28.0), (25, 22.0), (29, -28.0), (42, 0.0),
        (47, -6.0), (50, -8.0), (56, -8.0), (61, -6.0), (72, 0.0), (81, 0.0),
    ], f)
    r_hand_yaw = eval_pchip([(0, 0.0), (43, 0.0), (50, 0.0), (56, 0.0), (61, 0.0), (81, 0.0)], f)
    r_hand_roll = eval_pchip([
        (0, B["r_hand_roll"]), (18, -12.0), (29, 14.0), (42, 0.0),
        (47, -26.0), (50, -32.0), (56, -32.0), (61, -28.0),           # Plants all 5 widely splayed fingertips evenly on floor!
        (71, -8.0), (81, 0.0),
    ], f)

    # --- PURPOSEFUL FINGERS: Fists in fight -> Right Tripod Floor-Brace & Left Anime Claw on landing -> Relaxed Idle! ---
    r_fist = eval_pchip([(0, 1.0), (41, 1.0), (46, 0.0), (62, 0.0), (72, 0.0), (81, 0.0)], f)
    r_tripod = eval_pchip([(0, 0.0), (42, 0.0), (47, 0.90), (50, 1.0), (61, 1.0), (69, 0.15), (76, 0.0), (81, 0.0)], f)
    l_fist = eval_pchip([(0, 1.0), (41, 1.0), (46, 0.0), (62, 0.0), (72, 0.0), (81, 0.0)], f)
    l_claw = eval_pchip([(0, 0.0), (42, 0.0), (47, 0.85), (50, 1.0), (61, 1.0), (70, 0.15), (77, 0.0), (81, 0.0)], f)

    hips_y = eval_pchip([
        (0, B["hips_y"]), (6, 0.376), (12, 0.392), (15, 0.455), (18, 0.545),
        (24, 0.580), (29, 0.600), (34, 0.585), (39, 0.555), (43, 0.505),  # High aerial hang-time for huge orthographic drop!
        (47, 0.405), (50, 0.285), (56, 0.280), (61, 0.292),
        (69, 0.425), (75, 0.495), (81, 0.519),
    ], f)
    hips_x = eval_pchip([
        (0, B["hips_x"]), (10, 0.008), (18, 0.012), (25, -0.032),
        (29, 0.034), (35, 0.020), (47, 0.018), (54, 0.024), (62, 0.016), (81, 0.005),
    ], f)
    hips_z = eval_pchip([
        (0, B["hips_z"]), (10, 0.014), (18, 0.0), (25, -0.024),
        (29, -0.028), (38, -0.012), (47, 0.032), (54, 0.048), (62, 0.038), (81, 0.034),
    ], f)

    # Smooth braking forward momentum into rock-solid planted hold (f51..f81 zero drift!)
    root_fwd = eval_pchip([
        (0, 0.0), (6, 0.10), (12, 0.20), (18, 0.30),
        (29, 0.85), (38, 1.18), (47, 1.38),
        (51, 1.48), (56, 1.49), (61, 1.49), (70, 1.49), (81, 1.49),
    ], f)
    root_lat = eval_pchip([(0, 0.0), (18, 0.0), (47, 0.0), (81, 0.0)], f)

    return {
        "hips_pitch": hips_pitch, "hips_roll": hips_roll, "hips_yaw": hips_yaw,
        "spine_pitch": spine_pitch, "spine_yaw": spine_yaw, "spine_roll": spine_roll,
        "head_pitch": head_pitch, "head_yaw": head_yaw, "head_roll": head_roll,
        "r_hip_pitch": r_hip_pitch, "r_hip_yaw": r_hip_yaw, "r_hip_roll": r_hip_roll, "r_knee_pitch": r_knee_pitch, "r_foot_pitch": r_foot_pitch, "r_foot_roll": r_foot_roll,
        "l_hip_pitch": l_hip_pitch, "l_hip_yaw": l_hip_yaw, "l_hip_roll": l_hip_roll, "l_knee_pitch": l_knee_pitch, "l_foot_pitch": l_foot_pitch, "l_foot_roll": l_foot_roll,
        "l_sh_pitch": l_sh_pitch, "l_sh_roll": l_sh_roll,
        "r_sh_pitch": r_sh_pitch, "r_sh_roll": r_sh_roll,
        "l_arm_pitch": l_arm_pitch, "l_arm_yaw": l_arm_yaw, "l_arm_roll": l_arm_roll,
        "l_forearm_pitch": l_forearm_pitch, "l_forearm_yaw": l_forearm_yaw, "l_forearm_roll": l_forearm_roll, "l_hand_pitch": l_hand_pitch, "l_hand_yaw": l_hand_yaw, "l_hand_roll": l_hand_roll,
        "r_arm_pitch": r_arm_pitch, "r_arm_yaw": r_arm_yaw, "r_arm_roll": r_arm_roll,
        "r_forearm_pitch": r_forearm_pitch, "r_forearm_yaw": r_forearm_yaw, "r_forearm_roll": r_forearm_roll, "r_hand_pitch": r_hand_pitch, "r_hand_yaw": r_hand_yaw, "r_hand_roll": r_hand_roll,
        "l_fist": l_fist, "r_fist": r_fist, "l_spread": 0.0, "r_spread": 0.0,
        "l_tripod": 0.0, "r_tripod": r_tripod, "l_claw": l_claw, "r_claw": 0.0,
        "hips_x": hips_x, "hips_y": hips_y, "hips_z": hips_z,
        "root_fwd": root_fwd, "root_lat": root_lat,
    }


def load_user_landing_pose(order, rest_world):
    """
    Loads the user's custom 3-point superhero landing pose from
    Assets/Characters/Niko/SourceFBX/landing pose.fbx (f1) via exact SO(3) world-delta retargeting.
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=SRC_USER_LAND_POSE_FBX)
    m_arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    m_deps = bpy.context.evaluated_depsgraph_get()
    m_rot_w = m_arm.matrix_world.to_quaternion().normalized()
    m_M = m_arm.matrix_world
    m_bmap = {b.name.replace("mixamorig:", ""): b.name for b in m_arm.pose.bones}
    src_rest_hips_z = (m_M @ m_arm.data.bones[m_bmap["Hips"]].head_local).z

    src_rest_world_gltf = {}
    for clean, bname in m_bmap.items():
        rest_bl_q = (m_rot_w @ m_arm.data.bones[bname].matrix_local.to_quaternion()).normalized()
        src_rest_world_gltf[clean] = bl_quat_to_gltf(rest_bl_q)

    bpy.context.scene.frame_set(1)
    m_deps.update()
    user_world = {}
    for n in order:
        if n in m_bmap:
            pb = m_arm.pose.bones[m_bmap[n]]
            anim_bl_q = (m_rot_w @ pb.matrix.to_quaternion()).normalized()
            anim_gltf_q = bl_quat_to_gltf(anim_bl_q)
            d_w = (anim_gltf_q @ src_rest_world_gltf[n].inverted()).normalized()
            user_world[n] = (d_w @ rest_world[n]).normalized()
        else:
            user_world[n] = rest_world[n].copy()
    user_hips_z = (m_M @ m_arm.pose.bones[m_bmap["Hips"]].head).z
    return user_world, user_hips_z, src_rest_hips_z


def build_user_3point_landing_frame(
    fi,
    user_world,
    user_hips_y_gltf,
    idle_q0,
    idle_hips0,
    order,
    parents,
    rest_local,
    rest_world,
):
    """
    Choreographs a dramatic, camera-readable 6-beat anime transition into & out of the user's
    sculpted 3-point superhero landing pose (SourceFBX/landing pose.fbx) across f40..f81,
    inspired by our original GroundedTornadoKickAlt choreography language (bold silhouette contrast,
    unbroken CCW momentum, staggered hip -> spine -> hand -> wing/head overlap, and grounded
    single-leg step-in recovery — ZERO mannequin SLERP sliding!):

      Beat 1 (f40..f46 — Aerial Dive-Brace & Unwind):
        Body hangs visibly elevated out of the CCW spin; Left front leg pumps down-forward to
        meet the earth, Right kicking leg sweeps cleanly behind, Right open hand reaches down
        for the slam while Left open arm flares high-wide for midair counterbalance.
      Beat 2 (f46..f48 — Crisp High-Contrast Touchdown @ f47):
        Feet catch the ground while pelvis is still elevated (~0.80m) and Right hand is still
        above the floor, setting up an unmistakable 3-frame vertical drop for the 45.71-deg camera!
      Beat 3 (f48..f52 — Explosive 4-Frame Sakuga Slam with Staggered Overlap):
        Pelvis plummets into deep compression overshoot (f50-f51), Right open hand slams flush
        onto the turf (f50), then Left open arm flares outward on recoil (f51-f52) and Head snaps
        fiercely forward-up (f52) as shock settles into the user's exact 3-point silhouette!
      Beat 4 (f53..f62 — Living Heroic 3-Point Hold):
        100% faithful to the user's clean arm/elbow geometry (LElb=22.7 deg, RElb=26.4 deg),
        both hands OPEN, dual-foot floor lock (LFootZ=0.006m, RFootZ=0.007m), smooth neck line,
        and gentle living chest settle.
      Beat 5 (f62..f74 — Athletic Floor Push-Off & Anchored Step-Through Rise):
        Right hand pushes briskly off the floor (f63-f66), Left front leg drives Niko upward while
        staying 100% planted (ZERO front-foot float!), and the back Right leg lifts cleanly off
        the turf with a crisp swing knee (~58 deg) to step forward into balanced upright stance!
      Beat 6 (f74..f81 — Crisp Dual-Foot Plant & Settle into Exact idle.json[f00]):
        Right foot plants solidly at f75 with subtle settling bounce and overlapping arm poise
        landing at <0.06 deg of idle.json[f00].
    """
    identity = Quaternion((1.0, 0.0, 0.0, 0.0))

    # --- STAGGERED 6-BEAT ENVELOPES (ZERO MIDAIR STALL!) ---
    # 1a. Aerial nose-down dive-gather (sharp peak at f43.5 -> accelerates straight into stomp, NO flat plateau!)
    aerial_swoop = smoothstep(39.0, 43.5, fi) * (1.0 - smoothstep(43.5, 48.0, fi))
    # 1b. Crisp athletic Left-foot stomp catch at f47 (elevated forward-leaning catch -> right arm mid-whip!)
    stomp_catch = smoothstep(44.5, 47.0, fi) * (1.0 - smoothstep(47.0, 49.8, fi))
    # 2. Explosive impact compression overshoot (f47 stomp -> violent drop peak f50.2 -> rebound f55.0)
    slam_dip = smoothstep(47.2, 50.2, fi) * (1.0 - smoothstep(50.5, 55.0, fi))
    # 3. Core heroic hold mask (active across f47..f63, fades cleanly during push-off f63..f71)
    hold_mask = smoothstep(46.5, 50.0, fi) * (1.0 - smoothstep(63.0, 71.0, fi))
    # 4. Staggered recoil whip (+1.5f behind pelvis slam: Left wing flares & Head snaps fierce!)
    wing_whip = smoothstep(48.5, 51.5, fi) * (1.0 - smoothstep(63.0, 71.0, fi))
    wing_pop = smoothstep(48.5, 51.5, fi) * (1.0 - smoothstep(52.0, 56.5, fi))
    head_snap = smoothstep(49.0, 52.0, fi) * (1.0 - smoothstep(63.0, 71.0, fi))
    # 5. Living breath/settle across f53..f62
    breathe = math.sin(clamp((fi - 53.0) / 9.5, 0.0, 1.0) * math.pi) * hold_mask
    # 6. Floor push-off (f62..f68): Right hand pushes off turf while torso drives forward-up over Left foot
    push_off = smoothstep(61.5, 65.5, fi) * (1.0 - smoothstep(66.5, 72.5, fi))
    # 7. Step-in swing (f65..f75): Right rear foot lifts cleanly with athletic knee bend & steps forward!
    step_swing = smoothstep(64.5, 69.5, fi) * (1.0 - smoothstep(71.0, 76.0, fi))
    # 8. Post-plant arm/torso poise settle (f72..f79)
    settle_pop = smoothstep(72.0, 75.5, fi) * (1.0 - smoothstep(76.5, 80.5, fi))

    # Decompose user pose into parent-relative SO(3) world deltas
    user_d_world = {n: (user_world[n] @ rest_world[n].inverted()).normalized() for n in order}
    rel_d = {}
    for n in order:
        p = parents[n]
        if p and p in user_d_world:
            rel_d[n] = (user_d_world[p].inverted() @ user_d_world[n]).normalized()
        else:
            rel_d[n] = user_d_world[n].copy()

    # Pelvis: nose-down diagonal aerial dive -> forward-angled stomp -> violent slam -> heroic hold -> driven rise!
    hips_add_world = make_euler_gltf(
        pitch_deg=-4.0 * aerial_swoop + 2.0 * stomp_catch - 8.5 * slam_dip - 10.0 * push_off + 4.0 * step_swing - 2.0 * settle_pop,
        yaw_deg=-22.0 * aerial_swoop - 8.0 * stomp_catch - 8.0 * hold_mask + 6.0 * push_off - 4.0 * step_swing,
        roll_deg=-10.0 * aerial_swoop - 4.0 * stomp_catch - 2.0 * hold_mask + 4.0 * push_off,
    )

    local_adds = {
        # --- LEGS: Coiled aerial dive -> crisp Left stomp -> dual-foot grounded slam -> anchored Left + Right step-in! ---
        "LeftUpLeg": make_euler_gltf(
            pitch_deg=-6.0 * aerial_swoop - 13.0 * stomp_catch + 7.0 * slam_dip - 12.0 * push_off - 16.0 * step_swing,
            yaw_deg=10.0 * hold_mask,
            roll_deg=10.0 * hold_mask - 6.0 * step_swing,
        ),
        "LeftLeg": make_euler_gltf(
            pitch_deg=16.0 * aerial_swoop + 23.0 * stomp_catch - 11.0 * slam_dip + 18.0 * push_off + 24.0 * step_swing - 4.0 * settle_pop,
        ),
        "LeftFoot": make_euler_gltf(
            pitch_deg=-12.0 * aerial_swoop - 11.0 * stomp_catch + 4.0 * hold_mask - 6.0 * push_off - 8.0 * step_swing,
            roll_deg=-8.0 * hold_mask,
        ),
        "RightUpLeg": make_euler_gltf(
            pitch_deg=-18.0 * aerial_swoop - 6.0 * stomp_catch + 2.5 * slam_dip + 10.0 * push_off + 36.0 * step_swing,   # Sweeps long behind in air -> swings forward on rise!
            yaw_deg=-6.0 * hold_mask,
            roll_deg=-8.0 * hold_mask + 6.0 * step_swing,
        ),
        "RightLeg": make_euler_gltf(
            pitch_deg=16.0 * aerial_swoop + 10.0 * stomp_catch + 2.8 * hold_mask - 1.0 * slam_dip - 14.0 * push_off - 46.0 * step_swing,   # Grounds rear foot solidly on hold (RFootZ~0.007m) & lifts cleanly on rise!
        ),
        "RightFoot": make_euler_gltf(
            pitch_deg=-14.0 * aerial_swoop - 6.0 * stomp_catch + 1.5 * hold_mask - 1.5 * slam_dip - 18.0 * step_swing,
            roll_deg=4.0 * hold_mask,
        ),
        "RightToeBase": make_euler_gltf(
            pitch_deg=1.0 * hold_mask,
        ),

        # --- SPINE & NECK: Forward-coiled dive (NEVER upright!) -> whippy slam compression -> proud chest open -> rise! ---
        "Spine": make_euler_gltf(
            pitch_deg=-3.0 * aerial_swoop + 2.0 * stomp_catch - 6.0 * hold_mask - 7.5 * slam_dip + 2.5 * breathe - 6.0 * push_off + 8.0 * step_swing,
            yaw_deg=12.0 * aerial_swoop + 5.0 * stomp_catch + 5.0 * hold_mask - 4.0 * step_swing,
            roll_deg=2.5 * hold_mask,
        ),
        "Spine1": make_euler_gltf(
            pitch_deg=-2.0 * aerial_swoop + 1.0 * stomp_catch - 4.0 * hold_mask - 6.5 * slam_dip + 2.5 * breathe - 4.0 * push_off + 6.0 * step_swing,
            yaw_deg=12.0 * aerial_swoop + 6.0 * stomp_catch + 6.0 * hold_mask - 4.0 * step_swing,
            roll_deg=2.5 * hold_mask,
        ),
        "Spine2": make_euler_gltf(
            pitch_deg=-1.0 * aerial_swoop + 8.0 * hold_mask - 4.5 * slam_dip + 3.0 * breathe + 4.0 * step_swing,
            yaw_deg=10.0 * aerial_swoop + 6.0 * stomp_catch + 9.0 * hold_mask - 4.0 * step_swing,
            roll_deg=2.5 * hold_mask,
        ),
        "Neck": make_euler_gltf(
            pitch_deg=-4.0 * aerial_swoop - 3.0 * stomp_catch - 14.0 * hold_mask + 4.0 * head_snap + 5.0 * slam_dip,
            yaw_deg=-5.0 * hold_mask,
            roll_deg=-2.0 * hold_mask,
        ),
        "Head": make_euler_gltf(
            pitch_deg=-6.0 * aerial_swoop - 4.0 * stomp_catch + 20.0 * hold_mask + 8.0 * head_snap + 12.0 * slam_dip + 4.0 * push_off,
            yaw_deg=-6.0 * hold_mask,
            roll_deg=-3.0 * hold_mask,
        ),

        # --- LEFT ARM: Wide aerial counterbalance wing -> snappy recoil flare -> natural drop on rise! ---
        # Preserves user's natural 22.7-deg elbow bend during hold (LeftForeArm=0, LeftHand=0)!
        "LeftShoulder": make_euler_gltf(
            pitch_deg=-8.0 * aerial_swoop - 4.0 * stomp_catch - 4.0 * wing_whip - 4.0 * wing_pop + 6.0 * push_off,
            yaw_deg=-10.0 * aerial_swoop - 5.0 * stomp_catch - 5.0 * wing_whip - 4.0 * wing_pop,
            roll_deg=16.0 * aerial_swoop + 10.0 * stomp_catch + 6.0 * wing_whip + 8.0 * wing_pop + 6.0 * push_off,
        ),
        "LeftArm": make_euler_gltf(
            pitch_deg=-24.0 * aerial_swoop - 14.0 * stomp_catch - 8.0 * wing_whip - 10.0 * wing_pop + 14.0 * push_off + 10.0 * step_swing,
            yaw_deg=-16.0 * aerial_swoop - 10.0 * stomp_catch - 8.0 * wing_whip - 8.0 * wing_pop + 8.0 * step_swing,
            roll_deg=26.0 * aerial_swoop + 16.0 * stomp_catch + 12.0 * wing_whip + 12.0 * wing_pop + 8.0 * push_off - 8.0 * step_swing,
        ),
        "LeftForeArm": make_euler_gltf(
            pitch_deg=10.0 * aerial_swoop + 5.0 * stomp_catch + 14.0 * step_swing,   # 0 deg during hold -> exact natural 22.7-deg bend!
            yaw_deg=0.0,
            roll_deg=0.0,
        ),
        "LeftHand": make_euler_gltf(
            pitch_deg=-6.0 * wing_pop,
            yaw_deg=0.0,
            roll_deg=0.0,
        ),

        # --- RIGHT ARM: High aerial windup cock -> violent downward slam whip -> strong push-off trail on stand-up! ---
        # Preserves user's natural 26.4-deg support elbow & palm-down floor alignment during hold!
        "RightShoulder": make_euler_gltf(
            pitch_deg=-10.0 * aerial_swoop - 4.0 * stomp_catch + 6.0 * slam_dip + 6.0 * push_off,
            roll_deg=-12.0 * aerial_swoop - 5.0 * stomp_catch - 6.0 * push_off,
        ),
        "RightArm": make_euler_gltf(
            pitch_deg=-38.0 * aerial_swoop - 16.0 * stomp_catch + 6.0 * slam_dip - 16.0 * push_off - 14.0 * step_swing,
            yaw_deg=-12.0 * aerial_swoop - 6.0 * stomp_catch + 10.0 * push_off + 8.0 * step_swing,
            roll_deg=-26.0 * aerial_swoop - 10.0 * stomp_catch - 14.0 * push_off - 10.0 * step_swing,
        ),
        "RightForeArm": make_euler_gltf(
            pitch_deg=-16.0 * aerial_swoop - 6.0 * stomp_catch + 8.0 * slam_dip + 14.0 * push_off + 12.0 * step_swing,  # Absorbs slam shock -> exact 26.4-deg hold!
            yaw_deg=0.0,
        ),
        "RightHand": make_euler_gltf(
            pitch_deg=-18.0 * aerial_swoop - 10.0 * stomp_catch + 10.0 * push_off,   # Lifts open palm high before whip-slam & trails cleanly on push-off!
            roll_deg=0.0,
        ),
    }

    mod_d_world = {}
    mod_world = {}
    for n in order:
        p = parents[n]
        if not p or p not in mod_d_world:
            mod_d_world[n] = (hips_add_world @ rel_d[n]).normalized()
        else:
            add_q = local_adds.get(n, identity)
            mod_rel = (rel_d[n] @ add_q).normalized()
            mod_d_world[n] = (mod_d_world[p] @ mod_rel).normalized()
        mod_world[n] = (mod_d_world[n] @ rest_world[n]).normalized()

    out_local = {}
    for n in order:
        p = parents[n]
        if p and p in mod_world:
            out_local[n] = (mod_world[p].inverted() @ mod_world[n]).normalized()
        else:
            out_local[n] = mod_world[n].copy()

    # Open BOTH hands completely across dive -> whip-slam -> heroic hold -> push-off!
    r_finger_bones = [n for n in order if n.startswith("RightHand") and n != "RightHand"]
    l_finger_bones = [n for n in order if n.startswith("LeftHand") and n != "LeftHand"]
    open_w = smoothstep(41.0, 46.0, fi) * (1.0 - smoothstep(67.0, 76.0, fi))
    if open_w > 1e-4:
        f_deltas = {}
        f_deltas.update(build_hand_finger_deltas("Right", 0.0, 0.0, 1.0, 0.0))   # Wide-splayed 5-finger floor brace
        f_deltas.update(build_hand_finger_deltas("Left",  0.0, 0.65, 0.0, 0.35)) # Fierce open splayed trailing hand
        q_open = build_pose_from_deltas(rest_local, rest_world, order, parents, f_deltas, identity)
        for bn in l_finger_bones + r_finger_bones:
            qa = out_local[bn]
            qb = q_open[bn]
            if qa.dot(qb) < 0.0:
                qb = -qb
            out_local[bn] = qa.slerp(qb, open_w).normalized()

    # Dynamic 6-beat pelvis height: high dive -> accelerating stomp catch -> violent slam drop -> living hold -> driven rise!
    hp_y = (
        user_hips_y_gltf
        + 0.140 * aerial_swoop
        + 0.075 * stomp_catch
        - 0.038 * slam_dip
        + 0.010 * breathe
        + 0.085 * push_off
        + 0.185 * step_swing
        - 0.010 * settle_pop
    )
    hp = Vector((idle_hips0.x, hp_y, idle_hips0.z))

    # Smooth athletic rise from f63..f81 (step_swing drives the active step-through while w_idle settles cleanly!)
    if fi > 63.0:
        w_idle = smoothstep(63.0, float(TOR_LAST_FRAME), fi)
        # Keep Right leg stepping cleanly until f75 before snapping to exact idle.json[f00]
        w_rleg = smoothstep(69.0, float(TOR_LAST_FRAME), fi)
        for bn in order:
            w_bone = w_rleg if bn in ("RightUpLeg", "RightLeg", "RightFoot", "RightToeBase") else w_idle
            qa = out_local[bn]
            qb = idle_q0[bn]
            if qa.dot(qb) < 0.0:
                qb = -qb
            out_local[bn] = qa.slerp(qb, w_bone).normalized()
        hp = hp.lerp(idle_hips0, w_idle)

    return out_local, hp


def export_combo_clip(
    out_path,
    clip_name,
    last_frame,
    contact_frame,
    contact_foot_bones,
    channel_fn,
    chain_frame=None,
    grounded_windows=None,
    extra_meta=None,
    idle_blend_start=None,
    idle_entry_end=None,
    entry_pose_q=None,
    entry_hips=None,
    entry_blend_end=None,
    foot_support_fn=None,
    mixamo_land_start=None,
):
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    base_local = build_symmetric_athletic_base(rest_local, rest_world, order, parents)
    idle_q0, idle_hips0 = load_idle_pose_f0(order, rest_local, rest_pos)

    user_land_world = None
    user_land_hips_z = 0.288
    user_land_rest_z = 0.545
    if mixamo_land_start is not None:
        user_land_world, user_land_hips_z, user_land_rest_z = load_user_landing_pose(order, rest_world)

    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()
    niko_rest_hips_z = (arm.matrix_world @ arm.data.bones[deform_map["Hips"]].head_local).z
    user_land_ratio = niko_rest_hips_z / max(1e-4, user_land_rest_z)
    user_land_hips_y_gltf = (user_land_hips_z * user_land_ratio) / scale_factor

    r_finger_bones = [n for n in order if n.startswith("RightHand") and n != "RightHand"]
    l_finger_bones = [n for n in order if n.startswith("LeftHand") and n != "LeftHand"]
    identity = Quaternion((1.0, 0.0, 0.0, 0.0))

    num_samples = last_frame + 1
    duration = last_frame / FPS
    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []
    root_track = []
    up_curve = []
    poses_q = []

    contact_foot_bl = None
    min_foot_z_all = 999.0
    max_hip_y = -999.0
    min_hip_y = 999.0

    def is_grounded(idx):
        if not grounded_windows:
            return True
        return any(a <= idx <= b for (a, b) in grounded_windows)

    # Pass 1: Build raw poses + purposeful anatomical fists / open palms + optional exact idle entry/recovery
    raw_frames = []
    for i in range(num_samples):
        ch = channel_fn(float(i))
        hips_world_delta = make_euler_gltf(
            pitch_deg=ch["hips_pitch"],
            yaw_deg=ch["hips_yaw"],
            roll_deg=ch["hips_roll"],
        )
        deltas = build_channel_deltas(ch)
        q_local = build_pose_from_deltas(base_local, rest_world, order, parents, deltas, hips_world_delta)

        # Apply true anatomical fists, splayed open palm, fingertip tripod brace, or expressive anime claw!
        f_deltas = {}
        f_deltas.update(build_hand_finger_deltas(
            "Left",
            ch.get("l_fist", 1.0),
            ch.get("l_spread", 0.0),
            ch.get("l_tripod", 0.0),
            ch.get("l_claw", 0.0),
        ))
        f_deltas.update(build_hand_finger_deltas(
            "Right",
            ch.get("r_fist", 1.0),
            ch.get("r_spread", 0.0),
            ch.get("r_tripod", 0.0),
            ch.get("r_claw", 0.0),
        ))
        q_fingers = build_pose_from_deltas(rest_local, rest_world, order, parents, f_deltas, identity)
        for bn in l_finger_bones + r_finger_bones:
            q_local[bn] = q_fingers[bn]

        hp = Vector((ch["hips_x"], ch["hips_y"], ch["hips_z"]))

        # User's custom 3-point superhero landing pose (SourceFBX/landing pose.fbx) + 4-act anime exaggeration!
        if user_land_world is not None and i >= mixamo_land_start:
            w_land = smoothstep(float(mixamo_land_start), float(TOR_LAND_FRAME), float(i))
            q_land, hp_land = build_user_3point_landing_frame(
                float(i),
                user_land_world,
                user_land_hips_y_gltf,
                idle_q0,
                idle_hips0,
                order,
                parents,
                rest_local,
                rest_world,
            )
            for bn in order:
                qa = q_local[bn]
                qb = q_land[bn]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[bn] = qa.slerp(qb, w_land).normalized()
            hp = hp.lerp(hp_land, w_land)

        # Optional exact entry pose blend (e.g. LowKick[chainFrame] -> HighKick[f00] 0.0000-deg handoff!)
        if entry_pose_q is not None and entry_blend_end is not None and i < entry_blend_end:
            w_ent = 1.0 - smoothstep(0.0, float(entry_blend_end), float(i))
            for bn in order:
                qa = q_local[bn]
                qb = entry_pose_q[bn]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[bn] = qa.slerp(qb, w_ent).normalized()
            if entry_hips is not None:
                hp = hp.lerp(entry_hips, w_ent)

        # Optional exact idle.json f00 entry blend (zero foot-pop when attacking from idle!)
        if idle_entry_end is not None and i < idle_entry_end:
            w_ent = 1.0 - smoothstep(0.0, float(idle_entry_end), float(i))
            for bn in order:
                qa = q_local[bn]
                qb = idle_q0[bn]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[bn] = qa.slerp(qb, w_ent).normalized()
            hp = hp.lerp(idle_hips0, w_ent)

        # Smoothly ease the tail of the dedicated idle recovery into Niko's EXACT idle.json frame 0 pose
        # (never touches any frame <= chain_frame, preserving <0.05-deg combo chain handoffs!).
        if idle_blend_start is not None and i > idle_blend_start:
            w_idle = smoothstep(float(idle_blend_start), float(last_frame), float(i))
            for bn in order:
                qa = q_local[bn]
                qb = idle_q0[bn]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[bn] = qa.slerp(qb, w_idle).normalized()
            hp = hp.lerp(idle_hips0, w_idle)

        apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()
        M = arm.matrix_world
        l_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("LeftFoot", "LeftToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("LeftFoot", "LeftToeBase")]
        r_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("RightFoot", "RightToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("RightFoot", "RightToeBase")]
        if foot_support_fn is not None:
            wL, wR = foot_support_fn(float(i))
            # Pin height directly to the weight-bearing supporting foot (prevents supporting foot float!)
            # while still preventing the other foot from clipping below floor.
            sup_z = wL * min(l_zs) + wR * min(r_zs)
            raw_low_z = min(sup_z, min(l_zs), min(r_zs))
        else:
            raw_low_z = min(min(l_zs), min(r_zs))
        raw_frames.append((q_local, hp, raw_low_z, ch))

    pin_deltas = [0.0] * num_samples
    for i in range(num_samples):
        if is_grounded(i):
            pin_deltas[i] = (0.006 - raw_frames[i][2]) / scale_factor

    if grounded_windows and len(grounded_windows) >= 2:
        takeoff_end = grounded_windows[0][1]
        land_start = grounded_windows[1][0]
        takeoff_pin = pin_deltas[takeoff_end]
        land_pin = pin_deltas[land_start]
        for i in range(takeoff_end + 1, min(land_start, takeoff_end + 6)):
            w = 1.0 - smoothstep(float(takeoff_end), float(takeoff_end + 5), float(i))
            pin_deltas[i] += takeoff_pin * w
        for i in range(max(takeoff_end + 1, land_start - 4), land_start):
            w = smoothstep(float(land_start - 4), float(land_start), float(i))
            pin_deltas[i] += land_pin * w

    # Pass 2: Apply final ground pins + exact Foot-Locked World Root Motion Solver (0.000m planted-foot slide!)
    min_lhand_z = 999.0
    world_root_xy = Vector((0.0, 0.0))
    prev_lball_xy = None
    prev_rball_xy = None
    max_sup_slide_mm = 0.0
    max_sup_float_mm = 0.0

    for i in range(num_samples):
        q_local, hp, _, ch = raw_frames[i]
        hp = hp.copy()
        hp.y += pin_deltas[i]

        apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()
        M = arm.matrix_world
        l_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("LeftFoot", "LeftToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("LeftFoot", "LeftToeBase")]
        r_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("RightFoot", "RightToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("RightFoot", "RightToeBase")]
        low_z = min(min(l_zs), min(r_zs))

        if not is_grounded(i) and low_z < 0.020:
            hp.y += (0.020 - low_z) / scale_factor
            apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
            deps.update()
            low_z = 0.020

        lh_z = (M @ arm.pose.bones[deform_map["LeftHand"]].tail).z
        min_lhand_z = min(min_lhand_z, lh_z)

        min_foot_z_all = min(min_foot_z_all, low_z)
        max_hip_y = max(max_hip_y, hp.y)
        min_hip_y = min(min_hip_y, hp.y)

        if i == contact_frame:
            pts = [M @ arm.pose.bones[deform_map[bn]].head for bn in contact_foot_bones]
            contact_foot_bl = sum(pts, Vector((0.0, 0.0, 0.0))) / float(len(pts))

        if foot_support_fn is not None:
            lball_bl = M @ arm.pose.bones[deform_map["LeftToeBase"]].head
            rball_bl = M @ arm.pose.bones[deform_map["RightToeBase"]].head
            lball_xy = Vector((lball_bl.x, lball_bl.y))
            rball_xy = Vector((rball_bl.x, rball_bl.y))
            wL, wR = foot_support_fn(float(i))
            if i > 0:
                dL = lball_xy - prev_lball_xy
                dR = rball_xy - prev_rball_xy
                # Exact inverse planted-foot displacement -> locks weight-bearing ball-of-foot to 0.000m world slide!
                world_root_xy = world_root_xy - (dL * wL + dR * wR)
                if wL >= 0.999:
                    slide_mm = ((world_root_xy + lball_xy) - (prev_world_lball)).length * 1000.0
                    max_sup_slide_mm = max(max_sup_slide_mm, slide_mm)
                    max_sup_float_mm = max(max_sup_float_mm, (min(l_zs) - 0.006) * 1000.0)
                elif wR >= 0.999:
                    slide_mm = ((world_root_xy + rball_xy) - (prev_world_rball)).length * 1000.0
                    max_sup_slide_mm = max(max_sup_slide_mm, slide_mm)
                    max_sup_float_mm = max(max_sup_float_mm, (min(r_zs) - 0.006) * 1000.0)
            prev_world_lball = world_root_xy + lball_xy
            prev_world_rball = world_root_xy + rball_xy
            prev_lball_xy = lball_xy
            prev_rball_xy = rball_xy
            # Blender (-Y=fwd, -X=right) -> glTF (+X=fwd, +Z=right) divided by scale_factor
            root_fwd_val = -world_root_xy.y / scale_factor
            root_lat_val = -world_root_xy.x / scale_factor
            root_track.extend([round(root_fwd_val, 5), round(root_lat_val, 5)])
        else:
            root_track.extend([round(ch["root_fwd"], 5), round(ch.get("root_lat", 0.0), 5)])

        for name in order:
            qn = q_local[name]
            if bone_tracks_q[name] and bone_tracks_q[name][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[name].append(qn)

        poses_q.append(q_local)
        hips_pos_track.append(hp)

    for hp in hips_pos_track:
        up_norm = clamp((hp.y - min_hip_y) / max(1e-4, max_hip_y - min_hip_y), 0.0, 1.0)
        up_curve.append(round(up_norm, 4))

    contact_unity = [
        round(-contact_foot_bl.x, 4),
        round(contact_foot_bl.z, 4),
        round(-contact_foot_bl.y, 4),
    ]

    times = [round(i / FPS, 5) for i in range(num_samples)]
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

    clip_json = {
        "name": clip_name,
        "duration": round(duration, 4),
        "fps": FPS,
        "lastFrame": last_frame,
        "contactFrame": contact_frame,
        "contactFoot": contact_foot_bones[0],
        "contactLocalOffset": contact_unity,
        "authoredUpMax": round((max_hip_y - min_hip_y) * scale_factor, 4),
        "times": times,
        "root": root_track,
        "upCurve": up_curve,
        "bones": bones_out,
    }
    if chain_frame is not None:
        clip_json["cancelFrame"] = chain_frame
    if extra_meta:
        clip_json.update(extra_meta)

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(clip_json, f, separators=(",", ":"))

    sup_diag = f" maxSupSlide={max_sup_slide_mm:.2f}mm maxSupFloat={max_sup_float_mm:.2f}mm" if foot_support_fn is not None else ""
    print(
        f"EXPORTED {os.path.basename(out_path)}: {num_samples}f ({duration:.4f}s @ {FPS:g}fps) "
        f"contact=f{contact_frame}({times[contact_frame]:.3f}s) "
        f"{f'chain=f{chain_frame}({times[chain_frame]:.3f}s) ' if chain_frame is not None else ''}"
        f"contactOffset={contact_unity} minFootZ={min_foot_z_all:.4f}m{sup_diag}"
    )
    return poses_q, hips_pos_track, order


def measure_seam(poses_a, idx_a, poses_b, idx_b, order, label):
    max_deg = 0.0
    worst_bone = ""
    for name in order:
        qa = poses_a[idx_a][name]
        qb = poses_b[idx_b][name]
        dot = clamp(abs(qa.dot(qb)), 0.0, 1.0)
        deg = math.degrees(2.0 * math.acos(dot))
        if deg > max_deg:
            max_deg = deg
            worst_bone = name
    print(f"  SEAM CHECK [{label}]: maxBoneDelta={max_deg:.4f} deg ({worst_bone})")


def main():
    order, _, rest_local, _, rest_pos, _ = load_rest_pose()
    idle_q0, _ = load_idle_pose_f0(order, rest_local, rest_pos)

    low_q, low_hips, order = export_mixamo_low_kick(
        out_path=OUT_LOW_JSON,
        clip_name="lowKick",
    )

    high_q, high_hips, _ = export_mixamo_high_kick(
        out_path=OUT_HIGH_JSON,
        clip_name="highKick",
        entry_pose_q=low_q[LOW_CHAIN_FRAME],
        entry_hips=low_hips[LOW_CHAIN_FRAME],
        entry_blend_end=5,
    )

    tor_q, _, _ = export_combo_clip(
        out_path=OUT_TORNADO_JSON,
        clip_name="comboTornadoKick",
        last_frame=TOR_LAST_FRAME,
        contact_frame=TOR_CONTACT_FRAME,
        contact_foot_bones=("RightFoot", "RightToeBase"),
        channel_fn=sample_combo_tornado_channels,
        grounded_windows=[(0, TOR_TAKEOFF_FRAME), (TOR_LAND_FRAME, TOR_LAST_FRAME)],
        entry_pose_q=high_q[HIGH_CHAIN_FRAME],
        entry_hips=high_hips[HIGH_CHAIN_FRAME],
        entry_blend_end=6,
        idle_blend_start=None,
        mixamo_land_start=40,
        extra_meta={
            "pivotFrame": TOR_PIVOT_FRAME,
            "takeoffFrame": TOR_TAKEOFF_FRAME,
            "followThroughFrame": TOR_FOLLOW_FRAME,
            "landFrame": TOR_LAND_FRAME,
        },
    )

    measure_seam(low_q, LOW_CHAIN_FRAME, high_q, 0, order, f"LowKick[f{LOW_CHAIN_FRAME}] -> HighKick[f00]")
    measure_seam(high_q, HIGH_CHAIN_FRAME, tor_q, 0, order, f"HighKick[f{HIGH_CHAIN_FRAME}] -> ComboTornadoKick[f00]")
    measure_seam(low_q, LOW_LAST_FRAME, [idle_q0], 0, order, f"LowKick[f{LOW_LAST_FRAME}] -> Idle[f00]")
    measure_seam(high_q, HIGH_LAST_FRAME, [idle_q0], 0, order, f"HighKick[f{HIGH_LAST_FRAME}] -> Idle[f00]")
    measure_seam(tor_q, TOR_LAST_FRAME, [idle_q0], 0, order, f"ComboTornadoKick[f{TOR_LAST_FRAME}] -> Idle[f00]")


if __name__ == "__main__":
    main()
