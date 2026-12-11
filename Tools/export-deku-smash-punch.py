"""
Authors Niko's heavy, explosive anime "Flying Knee -> Detroit Smash" (`deku-smash-punch.json`)
combining the **explosive timing, deep compression, anticipation hold, 4-frame snap, and heavy
follow-through DNA of our original Grounded Tornado Kick (`GroundedTornadoKickAlt`, 68 frames / 1.1167s)**
with the **organic 65-bone whole-body coordination of `FlyingKneePunchCombo_Ref.fbx`** so natural
human body mechanics *support* dramatic anime exaggeration instead of suppressing it.

  Explosive Anime Phrasing (60 fps, 68 samples / lastFrame = 67 / duration = 1.1167s):
    1. Deep Predator Crouch & Uncoil (f00..f16, crouch=f09, takeoff=f16):
       - Heavy compressed two-foot gather (-28/-24 overlay crouch) -> violent double-leg spring!
    2. Driving Flying Knee & Taut Rubber-Band Coil Hold (f16..f36, kneeApex=f28, hold=f30..f36):
       - Aggressive forward-high right knee drive -> slows time across f30..f36 while pulling the
         right fist deep behind the coiled shoulder (-66 deg CW body spring!) and aiming left arm forward.
    3. BLISTERING 4-FRAME EXPLOSIVE SNAP (f36..f40 = 0.067s, contact=f40!):
       - Hips, staggered spine wave, right shoulder, and counter-pulling left arm detonate together
         into a locked, dead-straight forward cannon punch (RElbAng <= 10 deg, Z >= +1.00m, |X| <= 0.06m)!
    4. Heavy Impact Carry & Violent Follow-Through (f40..f51, followThrough=f47):
       - Holds locked arm extension across f40..f44 while over-rotating torso & hips through the blast,
         then rides heavy shockwave recoil into legs-down balance.
    5. Seamless Parkour Shoulder-Roll Seam (f51..f67, land=f59):
       - Unwinds cleanly forward-facing and blends all 65 bones into `roll.json` f4.5 (<= 0.06 deg seam
         straight into `FlipKickRecovery` / `FallRun`).

  Output:
    - Assets/Characters/Niko/Data/deku-smash-punch.json
"""
import json
import math
import os
import bpy
from mathutils import Matrix, Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
RF_DIR = os.path.normpath(os.path.join(REPO, "..", "RigelFrix.github.io", "assets", "niko"))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")

REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
REF_FBX_LOCAL = os.path.join(REPO, "Art", "Reference", "FlyingKneePunchCombo_Ref.fbx")
REF_FBX_FALLBACK = r"C:\Users\User\Downloads\Flying Knee Punch Combo (2).fbx"
REF_FBX = REF_FBX_LOCAL if os.path.exists(REF_FBX_LOCAL) else REF_FBX_FALLBACK

SRC_IDLE_JSON = os.path.join(RF_DIR, "idle.json")
SRC_ROLL_JSON = os.path.join(RF_DIR, "roll.json")
OUT_RECOVERY_JSON = os.path.join(LOCAL_DATA, "flip-kick-recovery.json")
OUT_JSON = os.path.join(LOCAL_DATA, "deku-smash-punch.json")

# Rich 84-frame / 1.3833s Sakuga anime choreography on the refined all-quad Niko_Body:
# Clear high-cocked anticipation -> blistering diagonal downward meteor arc -> heavy impact &
# sustained carry -> zero-pop continuous forward-dive carry straight into FlipKickRecovery f00!
FPS = 60.0
LAST_FRAME = 83
NUM_SAMPLES = LAST_FRAME + 1
DURATION = LAST_FRAME / FPS

CROUCH_FRAME = 11          # 0.183s — deep compressed two-foot predator gather
TAKEOFF_FRAME = 18         # 0.300s — explosive double-leg catapult launch
WINDUP_APEX_FRAME = 40     # 0.667s — high-cocked bow-arch coil apex (10 readable anticipation frames!)
CONTACT_FRAME = 48         # 0.800s — HEAVY DIAGONAL DOWNWARD Meteor Smash contact (-30 deg strike!)
FOLLOW_THROUGH_FRAME = 56  # 0.933s — heavy diagonal overshoot carry before rolling dive conversion
LAND_FRAME = 74            # 1.233s — continuous touchdown dive-brace into flip-kick-recovery.json!
ROLL_ENTRY_FRAME = 4.5     # Fallback roll.json seam if flip-kick-recovery.json isn't present

AX_PITCH = Vector((0.0, 0.0, 1.0))
AX_YAW = Vector((0.0, 1.0, 0.0))
AX_ROLL = Vector((1.0, 0.0, 0.0))


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def smoothstep(edge0, edge1, x):
    t = clamp((x - edge0) / max(1e-6, edge1 - edge0), 0.0, 1.0)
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


def gltf_vec_to_bl(v):
    return Vector((-v.z, -v.x, v.y))


def gltf_q_to_bl(q):
    return Quaternion((q.w, -q.z, -q.x, q.y)).normalized()


def bl_q_to_gltf(q):
    return Quaternion((q.w, -q.y, q.z, -q.x)).normalized()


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


def load_clip_pose(path, frame_idx=0):
    with open(path, "r", encoding="utf-8") as f:
        data = json.load(f)
    pose_q = {}
    hips_pos = Vector((0.0, 0.50, 0.0))
    for b in data["bones"]:
        name = b["name"]
        q = b["q"]
        n = len(q) // 4
        fi = min(max(frame_idx, 0), n - 1)
        pose_q[name] = gltf_arr_to_q(q[fi * 4 : fi * 4 + 4])
        if name == "Hips" and "pos" in b:
            pos = b["pos"]
            np = len(pos) // 3
            pi = min(max(frame_idx, 0), np - 1)
            hips_pos = Vector((pos[pi * 3], pos[pi * 3 + 1], pos[pi * 3 + 2]))
    return pose_q, hips_pos


def load_clip_all_frames(path):
    with open(path, "r", encoding="utf-8") as f:
        data = json.load(f)
    n = len(data["bones"][0]["q"]) // 4
    frames_q = [{} for _ in range(n)]
    frames_hips = [Vector((0.0, 0.50, 0.0)) for _ in range(n)]
    for b in data["bones"]:
        name = b["name"]
        q = b["q"]
        for i in range(n):
            frames_q[i][name] = gltf_arr_to_q(q[i * 4 : i * 4 + 4])
        if name == "Hips" and "pos" in b:
            pos = b["pos"]
            for i in range(min(n, len(pos) // 3)):
                frames_hips[i] = Vector((pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]))
    return frames_q, frames_hips


def sample_clip_at_float(frames_q, frames_hips, f_float, order):
    n = len(frames_q)
    f_clamped = clamp(f_float, 0.0, float(n - 1))
    i0 = int(math.floor(f_clamped))
    i1 = min(n - 1, i0 + 1)
    a = f_clamped - i0
    out_q = {}
    for bn in order:
        q0 = frames_q[i0][bn]
        q1 = frames_q[i1][bn]
        if q0.dot(q1) < 0.0:
            q1 = -q1
        out_q[bn] = q0.slerp(q1, a).normalized()
    hp = frames_hips[i0].lerp(frames_hips[i1], a)
    return out_q, hp


def load_reference_fbx_motion(order, parents, rest_world, rest_pos, scale_factor):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=REF_FBX)
    ref_arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    act = ref_arm.animation_data.action
    f_start = int(round(act.frame_range[0]))
    f_end = int(round(act.frame_range[1]))

    bmap = {b.name.replace("mixamorig:", ""): b.name for b in ref_arm.data.bones}
    rmw3 = ref_arm.matrix_world.to_3x3()
    ref_rest_w = {}
    for cn, fn in bmap.items():
        ref_rest_w[cn] = (rmw3 @ ref_arm.data.bones[fn].matrix_local.to_3x3()).to_quaternion().normalized()
    ref_hips_rest = ref_arm.matrix_world @ ref_arm.data.bones[bmap["Hips"]].head_local
    niko_hips_rest_z = rest_pos["Hips"].y * scale_factor
    ref_to_niko_scale = niko_hips_rest_z / max(0.1, ref_hips_rest.z)

    deps = bpy.context.evaluated_depsgraph_get()
    frames_q = []
    frames_hips_y = []
    frames_hips_x_sway = []
    frames_root_fwd = []

    ref_f0_y = None
    for f in range(f_start, f_end + 1):
        bpy.context.scene.frame_set(f)
        deps.update()
        gltf_w = {}
        for cn in order:
            if cn in bmap:
                pb = ref_arm.pose.bones[bmap[cn]]
                cur_w_bl = (ref_arm.matrix_world @ pb.matrix).to_3x3().to_quaternion().normalized()
                d_bl = (cur_w_bl @ ref_rest_w[cn].inverted()).normalized()
                d_gltf = bl_q_to_gltf(d_bl)
                gltf_w[cn] = (d_gltf @ rest_world[cn]).normalized()
            else:
                gltf_w[cn] = rest_world[cn].copy()

        q_local = {}
        for cn in order:
            p = parents[cn]
            if p and p in gltf_w:
                q_local[cn] = (gltf_w[p].inverted() @ gltf_w[cn]).normalized()
            else:
                q_local[cn] = gltf_w[cn].copy()

        hp_bl = ref_arm.matrix_world @ ref_arm.pose.bones[bmap["Hips"]].head
        if ref_f0_y is None:
            ref_f0_y = hp_bl.y
        fwd_m = -(hp_bl.y - ref_f0_y) * ref_to_niko_scale
        hips_z_niko = hp_bl.z * ref_to_niko_scale
        hips_y_gltf = hips_z_niko / scale_factor
        lat_sway = clamp(-(hp_bl.x - ref_hips_rest.x) * 0.14, -0.025, 0.025)

        frames_q.append(q_local)
        frames_hips_y.append(hips_y_gltf)
        frames_hips_x_sway.append(lat_sway)
        frames_root_fwd.append(fwd_m)

    return f_start, frames_q, frames_hips_y, frames_hips_x_sway, frames_root_fwd


def sample_ref_pose(ref_f_start, frames_q, frames_hips_y, frames_hips_x, frames_fwd, f_ref_float, order):
    idx_f = clamp(f_ref_float - ref_f_start, 0.0, float(len(frames_q) - 1))
    i0 = int(math.floor(idx_f))
    i1 = min(len(frames_q) - 1, i0 + 1)
    a = idx_f - i0
    out_q = {}
    for bn in order:
        q0 = frames_q[i0][bn]
        q1 = frames_q[i1][bn]
        if q0.dot(q1) < 0.0:
            q1 = -q1
        out_q[bn] = q0.slerp(q1, a).normalized()
    hy = frames_hips_y[i0] * (1.0 - a) + frames_hips_y[i1] * a
    hx = frames_hips_x[i0] * (1.0 - a) + frames_hips_x[i1] * a
    fwd = frames_fwd[i0] * (1.0 - a) + frames_fwd[i1] * a
    return out_q, hy, hx, fwd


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


def make_local_euler_gltf(bone_rest_world, pitch_deg=0.0, yaw_deg=0.0, roll_deg=0.0):
    """Unused placeholder kept for readability."""
    return make_euler_gltf(pitch_deg, yaw_deg, roll_deg)


def build_hand_finger_deltas(side, fist_w, spread_w=0.0):
    """
    True anatomical boxing fist (fist_w=1.0) vs expressive sighting open hand (fist_w=0.0)
    in T-pose glTF world-delta space (+X=fwd, +Y=up, +Z=right):
      - Right fingers point +Z, palm -Y -> +roll (around +X) curls fingers cleanly into palm!
      - Left  fingers point -Z, palm -Y -> -roll (around +X) curls fingers cleanly into palm!
      - Thumb wraps inward & across the curled index/middle proximal knuckles so there is
        ZERO open-claw gap (solid anime boxing fist!).
    """
    s = 1.0 if side == "Right" else -1.0
    f = clamp(fist_w, 0.0, 1.0)
    sp = clamp(spread_w, 0.0, 1.0) * (1.0 - f)
    d = {}

    # 4 fingers: slight natural stagger (pinky curls slightly tighter than index)
    finger_specs = [
        ("Index",  86.0, 102.0, 72.0,  14.0,  16.0, 10.0,  10.0),
        ("Middle", 90.0, 106.0, 74.0,  16.0,  18.0, 12.0,   3.0),
        ("Ring",   94.0, 108.0, 76.0,  18.0,  20.0, 12.0,  -4.0),
        ("Pinky",  98.0, 110.0, 78.0,  20.0,  22.0, 14.0, -11.0),
    ]
    for fname, c1, c2, c3, o1, o2, o3, splay_yaw in finger_specs:
        r1 = o1 * (1.0 - f) + c1 * f
        r2 = o2 * (1.0 - f) + c2 * f
        r3 = o3 * (1.0 - f) + c3 * f
        yw = splay_yaw * sp
        d[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * yw, roll_deg=s * r1)
        d[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * r2)
        d[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * r3)

    # Thumb: folds flush horizontally across curled Index2/Middle2 knuckles (ZERO downward thumb spike!)
    t1_pitch = -4.0 * (1.0 - f)
    t1_yaw = s * (-16.0 * sp + (-38.0) * f)
    t1_roll = s * (6.0 * (1.0 - f))
    t2_yaw = s * (-36.0 * f)
    t2_roll = s * (4.0 * (1.0 - f))
    t3_yaw = s * (-24.0 * f)
    t3_roll = s * (4.0 * (1.0 - f))

    d[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=t1_pitch, yaw_deg=t1_yaw, roll_deg=t1_roll)
    d[f"{side}HandThumb2"] = make_euler_gltf(yaw_deg=t2_yaw, roll_deg=t2_roll)
    d[f"{side}HandThumb3"] = make_euler_gltf(yaw_deg=t3_yaw, roll_deg=t3_roll)
    return d


def make_aimed_right_arm_world_delta(target_dir_gltf, palm_down_hint=Vector((0.0, -1.0, 0.0))):
    """
    Computes the exact ZERO-TWIST glTF world rotation delta taking rest T-pose RightArm
    (arm=+Z, palm=-Y, thumb=+X) directly onto `target_dir_gltf` with palm facing `palm_down_hint`.
    Guarantees 0 deg forearm twist, 0 deg elbow candy-wrapper pinch, and dead-flat boxing knuckles!
    """
    z_axis = target_dir_gltf.normalized()
    # Project palm_down (-Y_arm) perpendicular to arm axis
    neg_y = (palm_down_hint - z_axis * palm_down_hint.dot(z_axis))
    if neg_y.length < 1e-4:
        neg_y = Vector((0.0, -1.0, 0.0))
    y_axis = (-neg_y).normalized()  # +Y_arm = back of hand (UP!)
    x_axis = y_axis.cross(z_axis).normalized()  # +X_arm = thumb side (inward/left!)
    y_axis = z_axis.cross(x_axis).normalized()
    rot_m = Matrix((
        (x_axis.x, y_axis.x, z_axis.x),
        (x_axis.y, y_axis.y, z_axis.y),
        (x_axis.z, y_axis.z, z_axis.z),
    ))
    return rot_m.to_quaternion().normalized()


def build_hero_3panel_pose(f, order, parents, rest_local, rest_world):
    """
    Full 84-frame / 1.3833s stylized anime Jump-Punch ("Deku Meteor Smash") on refined all-quad Niko_Body:
      - Panels 01 (f00..f12, crouch=f11): Deep wide-knee 4-point predator crouch with BOTH splayed open
        hands bracing low near the turf in front of Niko's toes and chin-tucked upward glare.
      - Panels 02-03 (f13..f25, takeoff=f18): Explosive catapult spring off straight rear push-off leg
        with driving lead knee & clenched fists -> sleek diagonal mid-air surge with brief tight chest gather.
      - Panel 05 (f27..f32, sight=f30): Mid-air open-claw Left-hand target-sighting reach while Right fist
        draws back and torso starts winding CW.
      - Panels 06-07-08 (f33..f43, apex=f40): Dramatic twisted bow-draw charge — high-cocked chamber (f35)
        opening into a bold wide rear-extended power charge apex (f40) with splayed forward-low Left
        balance hand & fierce eye-lock -> elastic whip release (f42..f43) where hips & Left hikite lead
        while the Right fist lags and snaps onto the blistering diagonal downward strike!
      - Preserved Impact & Recovery (f44..f83, contact=f48, followThrough=f56, land=f74):
        Exact blistering 60+ deg/f diagonal downward Meteor Smash (-30 -> -36 deg), locked palm-down
        boxing fist, tight left hikite, staggered recoil overshoot, and continuous roll-dive into
        FlipKickRecovery f00 (<0.06 deg seam)!
    """
    # --- HIPS (LEADS THE ENTIRE BODY BY 1.5-3 FRAMES: 4-point crouch -> catapult -> twisted bow charge -> CCW detonation!) ---
    hips_pitch = eval_pchip([
        (0, -8.0), (5, -30.0), (11, -44.0), (14, -18.0),                  # Panel 01: deep primal 4-point spider crouch!
        (18, 10.0), (23, -10.0), (28, -4.0), (31, 4.0),                   # Panel 02-05: explosive launch -> surge -> open aim!
        (35, 10.0), (40, 16.0),                                           # Panel 06-07: living proud bow-arch charge apex!
        (42, 4.0), (45, -24.0), (47, -42.0), (48, -48.0),                 # Preserved blistering diagonal downward detonation!
        (51, -52.0), (55, -55.0), (62, -57.0), (72, -56.0), (83, -55.0),  # Preserved recoil overshoot -> roll-dive seam!
    ], f)
    hips_yaw = eval_pchip([
        (0, 0.0), (6, -3.0), (11, -4.0), (18, -14.0),                     # Panel 01-02: grounded square power -> open launch
        (24, -18.0), (30, -24.0), (35, -30.0), (40, -34.0),               # Panel 05-07: crisp open-chest CW bow twist (-34 deg hips!)
        (41, -28.0), (43, -6.0), (45, 14.0), (48, 25.0),                  # HIPS LEAD DETONATION AT f41 (2f before Right arm!)
        (51, 30.0), (55, 27.0), (62, 12.0), (72, -3.0), (83, -8.0),       # Preserved recoil overshoot -> smooth roll unwind!
    ], f)
    hips_roll = eval_pchip([
        (0, 0.0), (11, 0.0), (18, -4.0), (25, 0.0), (30, 5.0),            # Athletic aerial lean through launch & aim
        (35, 9.0), (40, 12.0),                                            # Tilts right side high-back into wide rear charge!
        (43, 2.0), (46, -4.0), (48, -6.0), (52, -9.0),                    # Preserved right-shoulder drive over punch!
        (60, -13.0), (70, -17.0), (83, -19.0),                            # Preserved continuous bank into FlipKickRecovery!
    ], f)

    # --- STAGGERED SPINE WAVE (+1.6f / +3.2f lag behind hips -> fluid organic whip, NEVER rigid block!) ---
    lag_fade = smoothstep(2.0, 10.0, f) * (1.0 - smoothstep(64.0, 78.0, f))
    f_sp0 = f
    f_sp1 = clamp(f - 1.6 * lag_fade, 0.0, 83.0)
    f_sp2 = clamp(f - 3.2 * lag_fade, 0.0, 83.0)

    sp_pitch_k = [
        (0, -4.0), (6, -22.0), (11, -30.0), (15, -8.0),                   # Panel 01: coiled low 4-point crouch spine
        (18, 12.0), (24, -4.0), (30, 8.0), (35, 14.0), (41, 20.0),        # Panel 02-07: catapult open -> deep proud bow-charge chest!
        (44, -6.0), (47, -18.0), (49, -22.0), (53, -26.0),                # Preserved explosive chest crunch + follow-through!
        (60, -21.0), (70, -15.0), (83, -12.0),
    ]
    sp_yaw_k = [
        (0, 0.0), (11, -2.0), (18, -10.0), (24, -14.0),                   # Coiled launch & surge
        (30, -20.0), (35, -26.0), (41, -30.0),                            # Panel 05-07: ribcage stacks to -64 deg crisp open-chest twist!
        (44, 6.0), (47, 24.0), (49, 30.0), (53, 35.0),                    # Preserved explosive shoulder whip + recoil carry!
        (61, 14.0), (71, -8.0), (83, -16.0),
    ]
    sp_roll_k = [
        (0, 0.0), (11, 0.0), (18, 4.0), (25, 0.0), (30, -4.0),
        (35, -7.0), (40, -10.0),                                          # Organic S-curve counter-balance in Panel 06-07!
        (45, 0.0), (49, 5.0), (54, 7.0), (68, 7.5), (83, 8.0),
    ]

    # --- HEAD (Lags +1.5f behind chest: fierce upward crouch glare -> laser-locked eyes through twist & smash!) ---
    f_hd = clamp(f - 1.5 * lag_fade, 0.0, 83.0)
    head_pitch = eval_pchip([
        (0, 4.0), (6, 36.0), (11, 58.0), (15, 22.0),                      # Panel 01: chin tucked, glaring fiercely up-forward!
        (18, -10.0), (24, 14.0), (30, -4.0), (35, -14.0), (41, -22.0),    # Panel 02-07: tracks target cleanly through arch!
        (45, 16.0), (48, 36.0), (51, 41.0), (56, 37.0),                   # Preserved sharp recoil nod -> steady forward spot!
        (68, 35.0), (83, 34.0),
    ], f_hd)
    head_yaw = eval_pchip([
        (0, 0.0), (11, 6.0), (18, 22.0), (24, 30.0),
        (30, 42.0), (36, 52.0), (41, 60.0),                               # Eyes stay laser-locked straight at enemy across -64 deg twist!
        (45, -14.0), (48, -48.0), (52, -56.0), (57, -46.0),               # Preserved recoil counter-turn
        (66, -12.0), (75, 14.0), (83, 24.0),
    ], f_hd)

    # --- LEFT ARM (Panel 01 floor brace -> Panel 02 guard -> Panel 05 open-claw sighting reach -> Panel 06-07 balance -> Panel 08-09 hikite!) ---
    l_sh_yaw = eval_pchip([
        (0, 0.0), (6, -6.0), (11, -8.0), (18, 6.0), (24, -8.0),           # Panel 01: shoulder-width brace (zero crossing!)
        (30, -14.0), (35, -12.0), (40, -12.0),                            # Panel 05-07: drives open aiming arm cleanly forward!
        (43, 4.0), (46, 20.0), (48, 27.0), (51, 31.0),                    # Preserved leading hikite rip-back + recoil!
        (57, 18.0), (67, 2.0), (83, -10.0),
    ], f)
    l_sh_roll = eval_pchip([
        (0, 0.0), (11, -6.0), (18, -4.0), (25, -4.0), (30, -4.0),
        (35, -6.0), (40, -8.0), (48, -6.0), (52, -8.0), (66, -5.0), (83, -4.0),
    ], f)
    l_arm_yaw = eval_pchip([
        (0, -10.0), (5, -48.0), (11, -70.0), (15, -36.0),                 # Panel 01: shoulder-width down-forward brace right on turf!
        (18, -20.0), (24, -26.0), (30, -32.0),                            # Panel 02-05: snaps tight -> dead-forward open-claw sighting reach!
        (35, -20.0), (40, -14.0),                                         # Panel 06-07: clean forward-down open balance hand (zero over-cross!)
        (43, -8.0), (46, 22.0), (48, 46.0), (51, 56.0),                   # Preserved hikite rip-back ahead of fist!
        (57, 24.0), (65, -8.0), (74, -20.0), (83, -24.0),
    ], f)
    l_arm_roll = eval_pchip([
        (0, -68.0), (5, -44.0), (11, -24.0), (15, -36.0),                 # Panel 01: plants palms cleanly on turf right in front of toes!
        (18, -46.0), (24, -36.0), (30, -16.0),                            # Panel 05: raises cleanly to target-sighting height!
        (35, -24.0), (40, -48.0),                                         # Panel 06 -> Panel 07: lowers forward-down balancing wide charge!
        (45, -24.0), (48, -32.0), (52, -36.0), (60, -26.0), (71, -17.0), (83, -12.0),
    ], f)
    l_arm_pitch = eval_pchip([
        (0, 0.0), (11, 26.0), (18, 6.0), (24, 4.0), (30, 8.0),
        (35, 10.0), (40, 12.0), (48, 8.0), (52, 10.0), (65, 3.0), (83, 0.0),
    ], f)
    l_elbow_bend = eval_pchip([
        (0, 18.0), (6, 14.0), (11, 8.0), (15, 58.0),                      # Panel 01: straight strong floor-brace arm reaching turf!
        (18, 92.0), (24, 54.0), (30, 12.0),                               # Panel 02: tight coiled guard -> Panel 05: extended open-claw reach!
        (35, 22.0), (40, 28.0),                                           # Panel 06-07: natural athletic forward balance bend!
        (44, 66.0), (48, 96.0), (51, 106.0),                              # Preserved tight hikite snap + recoil compression!
        (58, 76.0), (68, 54.0), (83, 44.0),
    ], f)

    # --- RIGHT ARM (Panel 01 floor brace -> Panel 02 cocked spring -> Panel 04 chest gather -> Panel 06 high cock -> Panel 07 wide rear-right power charge -> Panel 08-09 METEOR SMASH!) ---
    r_sh_yaw = eval_pchip([
        (0, 0.0), (6, 6.0), (11, 8.0), (16, -6.0),                        # Panel 01: shoulder-width brace (zero crossing!)
        (18, -12.0), (24, 10.0), (30, -14.0),                             # Panel 02: cocked launch -> Panel 04: chest gather -> Panel 05: draws back!
        (35, -18.0), (40, -22.0), (41.5, -22.0),                          # Panel 06-07: strong rear-right shoulder open (ZERO behind-back wrap!)
        (44, 6.0), (47, 28.0), (48, 33.0), (53, 38.0),                    # Preserved massive forward punch thrust + carry!
        (62, 22.0), (72, 11.0), (83, 6.0),
    ], f)
    r_sh_roll = eval_pchip([
        (0, 0.0), (11, 6.0), (18, -12.0), (24, 6.0), (30, -6.0),
        (35, -20.0), (40, -14.0), (41.5, -18.0),                          # Panel 06 high cock -> Panel 07 wide muscular rear-right charge!
        (45, -10.0), (48, -6.0), (53, -4.0), (64, 2.0), (83, 6.0),
    ], f)
    r_arm_yaw = eval_pchip([
        (0, 10.0), (5, 48.0), (11, 70.0), (15, 28.0),                     # Panel 01: shoulder-width down-forward brace right on turf!
        (18, 6.0), (24, 34.0), (30, -14.0),                               # Panel 02: tight high-cocked fist -> Panel 04: chest gather -> Panel 05: draws back!
        (35, -16.0), (40, -12.0), (42.5, -22.0),                          # Panel 06 -> Panel 07: BOLD WIDE REAR-RIGHT CHARGE (X~+0.55, Z~-0.60!)
        (45, 42.0), (48, 76.0), (54, 78.0),                               # Preserved blistering explosive diagonal whip!
        (62, 62.0), (72, 44.0), (83, 30.0),
    ], f)
    r_arm_roll = eval_pchip([
        (0, 68.0), (5, 44.0), (11, 24.0), (15, 10.0),                     # Panel 01: plants palm cleanly on turf right in front of toes!
        (18, -24.0), (24, 34.0), (30, 6.0),                               # Panel 02: high-cocked launch fist -> Panel 04: chest gather -> Panel 05: sweeps out!
        (35, -28.0), (40, -10.0), (42.5, -22.0),                          # Panel 06: high-cocked hammer -> Panel 07: WIDE REAR-RIGHT POWER CHARGE!
        (45, 2.0), (48, 16.0), (54, 18.0), (63, 14.0), (73, 14.0), (83, 14.0),
    ], f)
    r_arm_pitch = eval_pchip([
        (0, 0.0), (11, -26.0), (18, -10.0), (24, 8.0), (30, -10.0),
        (35, -20.0), (40, -14.0), (45, -8.0), (48, 0.0), (56, 0.0), (83, 0.0),
    ], f)
    # Pure anatomical elbow hinge: straight floor brace (01) -> tight cock (02/04/06) -> bold wide rear-right charge (07: 26 deg!) -> explosive snap onto 3 deg lock at f48!
    r_elbow_bend = eval_pchip([
        (0, 18.0), (6, 14.0), (11, 8.0), (15, 74.0),                      # Panel 01: straight floor-brace arm reaching turf!
        (18, 102.0), (24, 108.0), (30, 64.0),                             # Panel 02: tight cocked fist -> Panel 04: chest gather -> Panel 05: drawing back!
        (35, 82.0), (40, 26.0), (42.5, 58.0),                             # Panel 06: high cocked hammer -> Panel 07: WIDE REAR-RIGHT CHARGE -> Panel 08: whip lag!
        (45, 54.0), (46.5, 22.0), (47.5, 7.0), (48, 3.0), (53, 5.0),      # PRESERVES BLISTERING SHARP HAND SNAP AT f48!!
        (58, 18.0), (65, 38.0), (74, 58.0), (83, 70.0),
    ], f)

    # Exact ZERO-TWIST world-aimed DIAGONAL DOWNWARD Meteor trajectory (preserved 1:1!)
    aim_w = smoothstep(42.5, 46.8, f) * (1.0 - smoothstep(54.5, 65.5, f))

    # --- LEGS (Panel 01 wide deep 4-point squat -> Panel 02-03 catapult split -> Panel 05-07 aerial S-curve -> Preserved f48 impact & roll!) ---
    l_hip_pitch = eval_pchip([
        (0, 6.0), (5, 66.0), (11, 104.0), (15, 86.0),                     # Panel 01: deep wide predator spider squat!
        (18, 74.0), (24, 58.0), (30, 62.0), (35, 56.0), (40, 48.0),       # Panel 02-07: driving lead knee staying clean & dynamic!
        (43, 62.0), (46, 76.0), (48, 82.0), (51, 88.0),                   # Preserved front knee lunge + impact recoil!
        (57, 74.0), (66, 56.0), (75, 46.0), (83, 48.0),
    ], f)
    l_hip_roll = eval_pchip([
        (0, 4.0), (6, 22.0), (11, 34.0), (16, 14.0),                      # Panel 01: wide spread knees framing floor-braced arms cleanly!
        (24, 8.0), (32, 10.0), (40, 12.0), (48, 5.0), (52, 4.0), (66, 7.0), (83, 10.0),
    ], f)
    l_knee_pitch = eval_pchip([
        (0, -14.0), (5, -90.0), (11, -132.0), (15, -118.0),               # Panel 01: deep coiled spring!
        (18, -108.0), (24, -96.0), (30, -104.0), (35, -108.0), (40, -112.0), # Panel 02-07: athletic aerial front knee tuck!
        (44, -92.0), (48, -108.0), (51, -116.0),                          # Preserved snap + recoil compression!
        (58, -98.0), (67, -80.0), (75, -70.0), (83, -72.0),
    ], f)
    l_foot_pitch = eval_pchip([
        (0, 0.0), (6, 16.0), (11, 26.0), (18, -28.0),                     # Grounded flat crouch foot -> pointed aerial takeoff!
        (26, -24.0), (34, -22.0), (41, -28.0), (48, -30.0), (53, -32.0), (68, -16.0), (83, -8.0),
    ], f)

    r_hip_pitch = eval_pchip([
        (0, -4.0), (5, 60.0), (11, 100.0), (15, 22.0),                    # Panel 01: wide coiled squat -> drives hard backward!
        (18, -26.0), (24, -32.0), (30, -28.0), (35, -30.0), (40, -34.0),  # Panel 02-07: powerful straight catapult push-off -> trailing aerial split!
        (44, -38.0), (48, -22.0), (52, -28.0),                            # Preserved streamlined meteor trail + recoil lift!
        (59, -6.0), (67, 26.0), (75, 54.0), (83, 66.0),
    ], f)
    r_hip_roll = eval_pchip([
        (0, -4.0), (6, -22.0), (11, -34.0), (16, -10.0),                  # Panel 01: wide athletic crouch stance!
        (24, -6.0), (32, -9.0), (40, -12.0), (48, -5.0), (53, -6.0), (68, -6.0), (83, -6.0),
    ], f)
    r_knee_pitch = eval_pchip([
        (0, -14.0), (5, -86.0), (11, -128.0), (15, -48.0),                # Panel 01: deep spring -> explodes straight on takeoff!
        (18, -10.0), (24, -18.0), (30, -44.0), (35, -82.0), (40, -96.0),  # Panel 02-03: straight launch leg -> Panel 06-07: bent trailing aerial S-curve!
        (44, -34.0), (48, -14.0), (52, -20.0),                            # Preserved straight meteor trail + subtle recoil flex!
        (60, -44.0), (69, -74.0), (76, -88.0), (83, -92.0),
    ], f)
    r_foot_pitch = eval_pchip([
        (0, 0.0), (6, 14.0), (11, 24.0), (15, -18.0),
        (18, -42.0), (24, -38.0), (34, -26.0), (41, -30.0), (48, -36.0), (53, -40.0), (68, -18.0), (83, -10.0),
    ], f)

    # Hands:
    #   - Panel 01 (f04..f14): BOTH hands splayed open bracing near the floor!
    #   - Panel 02-08 (f16..f54): Right hand LOCKED boxing fist through launch, charge, and smash!
    #   - Panel 02 (f16..f22): Left hand coiled fist -> Panel 05-07 (f26..f41): Left hand SPLAYED OPEN targeting/balance hand ->
    #     Panel 08-09 (f44..f54): Left hand snaps into TIGHT clenched hikite fist!
    r_fist_w = eval_pchip([(0, 0.2), (6, 0.0), (12, 0.0), (16, 0.95), (18, 1.0), (54, 1.0), (66, 0.25), (83, 0.15)], f)
    l_fist_w = eval_pchip([(0, 0.2), (6, 0.0), (12, 0.0), (17, 0.85), (21, 0.75), (27, 0.0), (40, 0.0), (44, 0.85), (48, 1.0), (53, 1.0), (64, 0.20), (83, 0.10)], f)

    # Wrist extension during Panel 01 floor-brace so splayed palms sit cleanly parallel to the ground!
    brace_w = smoothstep(4.0, 9.0, f) * (1.0 - smoothstep(13.0, 16.5, f))
    l_hand_brace = make_euler_gltf(roll_deg=-52.0 * brace_w)
    r_hand_brace = make_euler_gltf(roll_deg=52.0 * brace_w)

    hips_delta = make_euler_gltf(pitch_deg=hips_pitch, yaw_deg=hips_yaw, roll_deg=hips_roll)
    deltas = {
        "Spine": make_euler_gltf(
            pitch_deg=eval_pchip(sp_pitch_k, f_sp0) * 0.28,
            yaw_deg=eval_pchip(sp_yaw_k, f_sp0) * 0.28,
            roll_deg=eval_pchip(sp_roll_k, f_sp0) * 0.28,
        ),
        "Spine1": make_euler_gltf(
            pitch_deg=eval_pchip(sp_pitch_k, f_sp1) * 0.36,
            yaw_deg=eval_pchip(sp_yaw_k, f_sp1) * 0.36,
            roll_deg=eval_pchip(sp_roll_k, f_sp1) * 0.36,
        ),
        "Spine2": make_euler_gltf(
            pitch_deg=eval_pchip(sp_pitch_k, f_sp2) * 0.36,
            yaw_deg=eval_pchip(sp_yaw_k, f_sp2) * 0.36,
            roll_deg=eval_pchip(sp_roll_k, f_sp2) * 0.36,
        ),
        "Neck": make_euler_gltf(pitch_deg=head_pitch * 0.35, yaw_deg=head_yaw * 0.35),
        "Head": make_euler_gltf(pitch_deg=head_pitch * 0.65, yaw_deg=head_yaw * 0.65),
        "LeftShoulder": make_euler_gltf(yaw_deg=l_sh_yaw, roll_deg=l_sh_roll),
        "LeftArm": make_euler_gltf(pitch_deg=l_arm_pitch, yaw_deg=l_arm_yaw, roll_deg=l_arm_roll),
        "LeftForeArm": make_euler_gltf(yaw_deg=-l_elbow_bend),
        "LeftHand": l_hand_brace,
        "RightShoulder": make_euler_gltf(yaw_deg=r_sh_yaw, roll_deg=r_sh_roll),
        "RightArm": make_euler_gltf(pitch_deg=r_arm_pitch, yaw_deg=r_arm_yaw, roll_deg=r_arm_roll),
        "RightForeArm": make_euler_gltf(yaw_deg=r_elbow_bend),
        "RightHand": r_hand_brace,
        "LeftUpLeg": make_euler_gltf(pitch_deg=l_hip_pitch, roll_deg=l_hip_roll),
        "LeftLeg": make_euler_gltf(pitch_deg=l_knee_pitch),
        "LeftFoot": make_euler_gltf(pitch_deg=l_foot_pitch),
        "RightUpLeg": make_euler_gltf(pitch_deg=r_hip_pitch, roll_deg=r_hip_roll),
        "RightLeg": make_euler_gltf(pitch_deg=r_knee_pitch),
        "RightFoot": make_euler_gltf(pitch_deg=r_foot_pitch),
    }
    deltas.update(build_hand_finger_deltas("Right", r_fist_w, spread_w=1.0))
    deltas.update(build_hand_finger_deltas("Left", l_fist_w, spread_w=1.0))

    q_hero = build_pose_from_deltas(rest_local, order, parents, deltas, hips_delta)

    # Exact ZERO-TWIST world-aimed DIAGONAL DOWNWARD Meteor trajectory:
    # Sweeps HIGH (+18 deg) -> blistering sharp plunge onto -30 deg CONTACT (f48) -> heavy -36 deg carry (f54)!
    if aim_w > 0.0:
        wq = {}
        for name in order:
            p = parents[name]
            wq[name] = (wq[p] @ q_hero[name]).normalized() if (p and p in wq) else q_hero[name].copy()
        elev_deg = eval_pchip([
            (42.5, 18.0), (44.5, 4.0), (46.5, -16.0), (48.0, -30.0), (52.0, -34.0), (56.0, -36.0), (66.0, -28.0),
        ], f)
        lat_z = eval_pchip([
            (42.5, 0.28), (45.0, 0.10), (48.0, -0.04), (54.0, -0.08), (66.0, 0.06),
        ], f)
        er = math.radians(elev_deg)
        punch_dir = Vector((math.cos(er), math.sin(er), lat_z)).normalized()
        aim_d_world = make_aimed_right_arm_world_delta(punch_dir, Vector((0.0, -1.0, 0.0)))
        target_ra_world = (aim_d_world @ rest_world["RightArm"]).normalized()
        sh_world = wq["RightShoulder"]
        target_ra_local = (sh_world.inverted() @ target_ra_world).normalized()
        qa = q_hero["RightArm"]
        qb = target_ra_local
        if qa.dot(qb) < 0.0:
            qb = -qb
        q_hero["RightArm"] = qa.slerp(qb, aim_w).normalized()

    return q_hero


def sample_explosive_punch_curves(f):
    """
    Sakuga Timing & Exaggeration modeled on original `GroundedTornadoKickAlt` (f00..f67 @ 60fps = 1.1167s),
    riding ON TOP of `FlyingKneePunchCombo_Ref.fbx`'s living 65-bone whole-body coordination:
      - DISTINCT NON-LINEAR TIMING (NEVER uniform speed!):
          * f00..f09 (0.15s): Deep heavy predator crouch compression.
          * f09..f16 (0.12s): Explosive double-leg catapult launch.
          * f16..f28 (0.20s): Aggressive driving Flying Knee -> transitions directly into...
          * f28..f36 (0.13s): TAUT RUBBER-BAND COIL HOLD! Time compresses while the torso, hips,
                              and right fist pull WAY back storing massive elastic tension!
          * f36..f40 (0.067s — JUST 4 FRAMES!): VIOLENT EXPLOSIVE SNAP! Entire body detonates CCW
                              into a dead-straight, full-reach forward Detroit Smash at f40!
          * f40..f45 (0.083s): HEAVY IMPACT CARRY & OVERSHOOT! Locked straight arm holds through
                              4+ frames while hips/torso over-rotate past the strike delivering force!
          * f45..f67 (0.367s): Shockwave recoil -> natural legs-down recovery -> roll.json f4.5!
    """
    # Non-linear Sakuga time-warp for organic crouch (f00..f11) -> catapult launch (f11..f18) -> Flying Knee (f18..f30):
    ref_f = eval_pchip([
        (0, 12.8),
        (6, 14.8),
        (11, 16.4),     # Deep predator crouch anticipation
        (15, 18.4),
        (18, 20.4),     # Explosive double-leg takeoff
        (24, 24.8),     # Rapid aerial knee drive
        (30, 28.6),     # Peak aggressive Flying Knee -> blends smoothly into Hero 3-Panel showcase!
        (40, 31.2),
        (48, 35.8),
        (60, 40.6),
        (74, 46.8),
        (83, 48.2),
    ], f)

    # --- HEAVY COMPRESSION -> EXPLOSIVE LAUNCH -> AGGRESSIVE SMASH COMMITMENT ---
    hips_pitch = eval_pchip([
        (0, -8.0), (5, -22.0), (9, -28.0), (13, -10.0),       # Deep GroundedTornadoKickAlt-style tiger compression!
        (16, 10.0), (22, 4.0), (28, -4.0),                    # Violent upward uncoil -> fierce Flying Knee!
        (33, 6.0), (36, 8.0),                                 # Chest opens/arches back slightly during taut coil hold!
        (38, -8.0), (40, -16.0), (44, -18.0),                 # DRIVES WHOLE BODY FORWARD INTO HEAVY SMASH + CHEST-LEVEL CARRY!
        (50, -14.0), (58, -8.0), (67, 0.0),
    ], f)

    # Massive elastic CW wind-up (-36 hips + -42 spine = -78 deg extra coil!) -> VIOLENT 4-FRAME CCW DETONATION!
    hips_yaw = eval_pchip([
        (0, -10.0), (9, -24.0), (16, -12.0),                  # Coiled crouch load
        (23, -18.0), (28, -24.0), (33, -34.0), (35, -36.0),   # TAUT RUBBER-BAND COIL HOLD (hips lead release at f35!)
        (37, -4.0), (39, 28.0), (40, 38.0), (44, 52.0),       # VIOLENT +74 DEG HIP WHIP -> HEAVY +52 OVERSHOOT CARRY!
        (50, 56.0), (56, 68.0), (62, 52.0), (67, 0.0),        # Unwinds ref's sideways turn smoothly forward into roll!
    ], f)

    hips_roll = eval_pchip([
        (0, 0.0), (9, 10.0), (16, -6.0),
        (28, -8.0), (35, 12.0),                               # Tilts right shoulder high-back in coiled anticipation!
        (38, -4.0), (40, -8.0), (44, -10.0),                  # Athletic 40 deg anime bank (stacks cleanly with ref's bank — never flat horizontal!)
        (51, -6.0), (59, -2.0), (67, 0.0),
    ], f)

    # Staggered spine wave (+1.5f / +3.0f lag) so chest & right shoulder whip 1-2 frames AFTER hips explode!
    lag_env = smoothstep(0.0, 5.0, f) * (1.0 - smoothstep(54.0, 63.0, f))
    f_sp0 = f
    f_sp1 = clamp(f - 1.4 * lag_env, 0.0, float(LAST_FRAME))
    f_sp2 = clamp(f - 2.8 * lag_env, 0.0, float(LAST_FRAME))

    sp_pitch_keys = [
        (0, -6.0), (9, -24.0), (16, 14.0),                    # Huge +38 deg crouch-to-launch spine whip!
        (26, 6.0), (33, 12.0), (36, 10.0),                    # Proud open-chest coil tension!
        (38, -4.0), (40, -14.0), (44, -18.0),                 # Violently crunches chest forward into Smash + carry!
        (50, -6.0), (58, -4.0), (67, 0.0),
    ]
    sp_yaw_keys = [
        (0, -6.0), (9, -20.0), (16, -6.0),
        (26, -24.0), (33, -40.0), (36, -42.0),                # Stays coiled through f36 WHILE hips already fire at f36!!
        (38, 12.0), (40, 38.0), (44, 46.0),                   # BLISTERING +80 DEG RIBCAGE WHIP -> HEAVY OVERSHOOT!
        (51, 24.0), (59, 8.0), (67, 0.0),
    ]
    sp_roll_keys = [
        (0, 0.0), (9, -8.0), (28, 8.0), (35, -12.0),          # Coils ribcage away -> snaps aggressively over Smash!
        (40, 10.0), (44, 12.0), (52, 5.0), (67, 0.0),
    ]

    sp0_p, sp1_p, sp2_p = eval_pchip(sp_pitch_keys, f_sp0) * 0.28, eval_pchip(sp_pitch_keys, f_sp1) * 0.36, eval_pchip(sp_pitch_keys, f_sp2) * 0.36
    sp0_y, sp1_y, sp2_y = eval_pchip(sp_yaw_keys, f_sp0) * 0.28, eval_pchip(sp_yaw_keys, f_sp1) * 0.36, eval_pchip(sp_yaw_keys, f_sp2) * 0.36
    sp0_r, sp1_r, sp2_r = eval_pchip(sp_roll_keys, f_sp0) * 0.28, eval_pchip(sp_roll_keys, f_sp1) * 0.36, eval_pchip(sp_roll_keys, f_sp2) * 0.36

    # Fierce glaring head lock dead-on target through crouch, coil, and heavy cheek-behind-shoulder Smash!
    head_pitch = eval_pchip([
        (0, 6.0), (9, 34.0), (16, -8.0), (28, 6.0), (35, -4.0),
        (40, 26.0), (44, 30.0), (52, 16.0), (67, 0.0),
    ], f)
    head_yaw = eval_pchip([
        (0, 10.0), (9, 28.0), (16, 10.0), (28, 32.0), (35, 52.0),  # Fierce anime eye-lock across -78 deg coil!
        (38, 4.0), (40, -52.0), (44, -56.0), (53, -26.0), (62, -6.0), (67, 0.0),
    ], f)

    # --- AGGRESSIVE FLYING KNEE -> POWERFUL COUNTER-ANCHOR SPLIT ON SMASH ---
    r_hip_pitch = eval_pchip([
        (0, 0.0), (9, 14.0), (16, 8.0),
        (22, 22.0), (28, 32.0), (35, 22.0),                   # Explosive high-forward Flying Knee drive!
        (38, -6.0), (40, -14.0), (44, -16.0),                 # Clean athletic diagonal trailing leg anchoring the Smash!
        (51, -8.0), (59, 0.0), (67, 0.0),
    ], f)
    r_knee_pitch = eval_pchip([
        (0, 0.0), (9, -14.0), (16, 0.0),
        (24, -18.0), (29, -22.0), (35, -14.0),
        (40, 18.0), (44, 16.0), (53, 0.0), (67, 0.0),         # Straightens trailing counter-leg dynamically on Smash!
    ], f)
    r_hip_roll = eval_pchip([
        (0, 0.0), (28, -8.0), (40, -8.0), (56, 0.0), (67, 0.0),
    ], f)

    l_hip_pitch = eval_pchip([
        (0, 0.0), (9, 16.0), (16, -8.0),
        (24, -18.0), (29, -22.0), (35, -10.0),                # Sleek trailing counterbalance during Flying Knee
        (38, 16.0), (40, 28.0), (44, 26.0),                   # Bold forward counter-lunge knee under heavy Smash!
        (52, 12.0), (60, 0.0), (67, 0.0),
    ], f)
    l_knee_pitch = eval_pchip([
        (0, 0.0), (9, -14.0), (16, 8.0),
        (29, -10.0), (40, -18.0), (45, -14.0), (59, 0.0), (67, 0.0),
    ], f)

    # --- RIGHT ARM (DEEP TAUT COIL HOLD f30..f36 -> VIOLENT 4-FRAME CANNON SNAP f36..f40 -> LOCKED HEAVY CARRY f40..f44!) ---
    r_sh_pitch = eval_pchip([
        (0, 0.0), (16, 0.0), (31, -16.0), (36, -20.0),        # Pulls right shoulder WAY back during taut coil hold!
        (38, 10.0), (40, 28.0), (44, 30.0),                   # SHOVES RIGHT SHOULDER MASSIVELY FORWARD THROUGH SMASH!
        (51, 10.0), (60, 0.0), (67, 0.0),
    ], f)
    r_sh_yaw = eval_pchip([
        (0, 0.0), (31, -24.0), (36, -28.0),
        (38, 12.0), (40, 32.0), (44, 34.0), (51, 12.0), (60, 0.0), (67, 0.0),
    ], f)
    r_arm_pitch = eval_pchip([
        (0, 0.0), (9, -10.0), (16, 4.0),
        (26, -12.0), (32, -28.0), (36, -34.0),                # PULLS DEEP BACK INTO LOADED CANNON CHAMBER (f32..f36 hold!)
        (38, 22.0), (39, 48.0), (40, 64.0), (44, 66.0),       # VIOLENT 4-FRAME SNAP -> LOCKED CHEST-HIGH CANNON CARRY!
        (49, 34.0), (56, 10.0), (63, 0.0), (67, 0.0),
    ], f)
    r_arm_yaw = eval_pchip([
        (0, 0.0), (31, 26.0), (36, 32.0),                     # Wide coiled back-angle before detonation
        (38, -24.0), (39, -60.0), (40, -84.0), (44, -88.0),   # LASER-LOCKED DEAD-CENTER FORWARD CANNON + HEAVY CARRY!
        (50, -42.0), (57, -12.0), (63, 0.0), (67, 0.0),
    ], f)
    r_arm_roll = eval_pchip([
        (0, 0.0), (32, -16.0), (36, -18.0),                   # Muscular coiled chamber (compact, NEVER starfish!)
        (40, -8.0), (44, -10.0), (53, -4.0), (63, 0.0), (67, 0.0),
    ], f)
    r_forearm_pitch = 0.0  # Driven cleanly in anatomical local hinge space below!
    r_forearm_yaw = 0.0    # Zero world-Y bend so local hinge locks dead-straight (<= 10 deg)!

    # Local anatomical elbow hinge: cocked tighter during f30..f36 hold -> SNAPS DEAD-STRAIGHT (0.95) at f40 & HOLDS f40..f44!
    r_elbow_extend_w = eval_pchip([
        (0, 0.0), (35, 0.0), (37, 0.18), (39, 0.78),
        (40, 0.95), (44, 0.92),                               # DEAD-STRAIGHT LOCKED CANNON HELD THROUGH HEAVY IMPACT CARRY!
        (48, 0.45), (54, 0.0), (67, 0.0),
    ], f)

    # Local compact left-arm counterbalance: forward sighting guard at f30..f36 -> TUCKS CLEANLY BESIDE LEFT RIBS at f38..f45!
    l_arm_tuck_w = eval_pchip([
        (0, 0.0), (31, 0.0), (36, 0.25), (39, 0.78),
        (40, 0.92), (45, 0.90), (52, 0.40), (58, 0.0), (67, 0.0),
    ], f)

    # --- LEFT ARM (Forward sighting guard during coil -> TIGHT BENT HIKITE GUARD BESIDE LEFT RIBS ON SMASH!) ---
    l_arm_pitch = eval_pchip([
        (0, 0.0), (9, 10.0), (16, 4.0),
        (28, 16.0), (35, 22.0),                               # Forward sighting guard during taut coil hold!
        (38, 14.0), (40, 14.0), (44, 14.0),                   # Tucked compactly down-beside left ribs (never raised skyward!)
        (51, 8.0), (60, 0.0), (67, 0.0),
    ], f)
    l_arm_yaw = eval_pchip([
        (0, 0.0), (28, 18.0), (35, 26.0),
        (40, -14.0), (44, -14.0), (54, -6.0), (67, 0.0),
    ], f)
    l_arm_roll = eval_pchip([
        (0, 0.0), (35, 6.0), (40, -8.0), (44, -8.0), (56, -2.0), (67, 0.0),  # Pulls left arm INWARD to ribs instead of flaring out!
    ], f)
    l_forearm_pitch = eval_pchip([
        (0, 0.0), (35, -10.0), (40, 58.0), (45, 54.0), (56, 12.0), (67, 0.0),
    ], f)

    # Crisp clenched punching fist (rock-solid through coil, detonation & heavy carry!)
    r_fist_curl = eval_pchip([
        (0, 1.0), (9, 1.40), (16, 1.15), (28, 1.55), (35, 1.75), (40, 1.82), (45, 1.80), (53, 1.40), (62, 1.10), (67, 1.0),
    ], f)
    l_fist_curl = eval_pchip([
        (0, 1.0), (9, 0.60), (35, 0.35), (40, 1.65), (46, 1.50), (56, 1.15), (67, 1.0),
    ], f)

    return {
        "ref_f": ref_f,
        "hips_pitch": hips_pitch, "hips_yaw": hips_yaw, "hips_roll": hips_roll,
        "sp0_p": sp0_p, "sp0_y": sp0_y, "sp0_r": sp0_r,
        "sp1_p": sp1_p, "sp1_y": sp1_y, "sp1_r": sp1_r,
        "sp2_p": sp2_p, "sp2_y": sp2_y, "sp2_r": sp2_r,
        "head_pitch": head_pitch, "head_yaw": head_yaw,
        "r_hip_pitch": r_hip_pitch, "r_knee_pitch": r_knee_pitch, "r_hip_roll": r_hip_roll,
        "l_hip_pitch": l_hip_pitch, "l_knee_pitch": l_knee_pitch,
        "r_sh_pitch": r_sh_pitch, "r_sh_yaw": r_sh_yaw,
        "r_arm_pitch": r_arm_pitch, "r_arm_yaw": r_arm_yaw, "r_arm_roll": r_arm_roll,
        "r_forearm_pitch": r_forearm_pitch, "r_forearm_yaw": r_forearm_yaw,
        "r_elbow_extend_w": r_elbow_extend_w, "l_arm_tuck_w": l_arm_tuck_w,
        "l_arm_pitch": l_arm_pitch, "l_arm_yaw": l_arm_yaw, "l_arm_roll": l_arm_roll,
        "l_forearm_pitch": l_forearm_pitch,
        "r_fist_curl": r_fist_curl, "l_fist_curl": l_fist_curl,
    }


def build_overlay_deltas(ch):
    return {
        "Spine": make_euler_gltf(pitch_deg=ch["sp0_p"], yaw_deg=ch["sp0_y"], roll_deg=ch["sp0_r"]),
        "Spine1": make_euler_gltf(pitch_deg=ch["sp1_p"], yaw_deg=ch["sp1_y"], roll_deg=ch["sp1_r"]),
        "Spine2": make_euler_gltf(pitch_deg=ch["sp2_p"], yaw_deg=ch["sp2_y"], roll_deg=ch["sp2_r"]),
        "Neck": make_euler_gltf(pitch_deg=ch["head_pitch"] * 0.35, yaw_deg=ch["head_yaw"] * 0.35),
        "Head": make_euler_gltf(pitch_deg=ch["head_pitch"] * 0.65, yaw_deg=ch["head_yaw"] * 0.65),
        "RightUpLeg": make_euler_gltf(pitch_deg=ch["r_hip_pitch"], roll_deg=ch["r_hip_roll"]),
        "RightLeg": make_euler_gltf(pitch_deg=ch["r_knee_pitch"]),
        "LeftUpLeg": make_euler_gltf(pitch_deg=ch["l_hip_pitch"]),
        "LeftLeg": make_euler_gltf(pitch_deg=ch["l_knee_pitch"]),
        "RightShoulder": make_euler_gltf(pitch_deg=ch["r_sh_pitch"], yaw_deg=ch["r_sh_yaw"]),
        "RightArm": make_euler_gltf(pitch_deg=ch["r_arm_pitch"], yaw_deg=ch["r_arm_yaw"], roll_deg=ch["r_arm_roll"]),
        "RightForeArm": make_euler_gltf(pitch_deg=ch["r_forearm_pitch"], yaw_deg=ch["r_forearm_yaw"]),
        "LeftArm": make_euler_gltf(pitch_deg=ch["l_arm_pitch"], yaw_deg=ch["l_arm_yaw"], roll_deg=ch["l_arm_roll"]),
        "LeftForeArm": make_euler_gltf(pitch_deg=ch["l_forearm_pitch"]),
    }


def setup_niko_armature():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=NIKO_FBX)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    deform_map = {b.name.replace("mixamorig:", ""): b.name for b in arm.data.bones}
    arm_rest_world_bl = {}
    mw3 = arm.matrix_world.to_3x3()
    for clean, full in deform_map.items():
        b = arm.data.bones[full]
        arm_rest_world_bl[clean] = (mw3 @ b.matrix_local.to_3x3()).to_quaternion().normalized()
    return arm, deform_map, arm_rest_world_bl


def apply_pose_to_niko(arm, q_local, hips_pos_gltf, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl):
    wq = {}
    for name in order:
        p = parents[name]
        wq[name] = (wq[p] @ q_local[name]).normalized() if (p and p in wq) else q_local[name].copy()

    for name in order:
        if name not in deform_map:
            continue
        pb = arm.pose.bones[deform_map[name]]
        d_gltf = (wq[name] @ rest_world[name].inverted()).normalized()
        target_world_bl = (gltf_q_to_bl(d_gltf) @ arm_rest_world_bl[name]).normalized()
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


def generate_deku_smash_punch():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    idle_q0, _ = load_clip_pose(SRC_IDLE_JSON, 0)
    if os.path.exists(OUT_RECOVERY_JSON):
        entry_roll_q, entry_roll_hp = load_clip_pose(OUT_RECOVERY_JSON, 0)
    else:
        roll_frames_q, roll_frames_hips = load_clip_all_frames(SRC_ROLL_JSON)
        entry_roll_q, entry_roll_hp = sample_clip_at_float(roll_frames_q, roll_frames_hips, ROLL_ENTRY_FRAME, order)

    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()

    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []
    root_track = []
    up_curve = []

    contact_fist_world_bl = None
    takeoff_pin_offset = 0.0
    min_grounded_foot_z = 999.0
    min_crouch_hand_z = 999.0

    TAIL_BLEND_START = 65.0
    TAIL_BLEND_END = float(LAST_FRAME)
    ref_rest_hy = rest_pos["Hips"].y
    min_hip_y = 0.28
    max_hip_y = 0.64

    root_fwd_keys = [
        (0, 0.0), (6, 0.10), (11, 0.16), (15, 0.25), (18, 0.336),
        (24, 0.458), (30, 0.576), (40, 0.656), (48, 0.793),
        (56, 0.846), (74, 0.999), (83, 1.028),
    ]

    for i in range(NUM_SAMPLES):
        fi = float(i)
        q_local = build_hero_3panel_pose(fi, order, parents, rest_local, rest_world)

        if i <= TAKEOFF_FRAME:
            local_hy = eval_pchip([
                (0, 0.505), (5, 0.365), (11, 0.255), (14, 0.350), (18, 0.545),
            ], fi)
        else:
            aerial_hy = eval_pchip([
                (18, 0.545), (24, 0.595), (30, 0.625), (40, 0.650), (48, 0.648),
            ], min(fi, 48.0))
            dive_drop = smoothstep(46.0, 78.0, fi)
            local_hy = aerial_hy * (1.0 - dive_drop) + entry_roll_hp.y * dive_drop

        # Forward kinetic surge into the heavy diagonal downward smash (f44..f56)!
        punch_fwd_shift = 0.062 * math.exp(-((i - 50.0) / 5.5) ** 2)
        hp = Vector((0.0, local_hy, punch_fwd_shift))

        entry_w = 1.0 - smoothstep(0.0, 3.0, fi)
        if entry_w > 0.0:
            for name in order:
                qa = q_local[name]
                qb = idle_q0[name]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[name] = qa.slerp(qb, entry_w * 0.45).normalized()

        # Velocity-preserving quadratic ease-in tail blend (t^2 has non-zero slope at f83 -> ZERO stall entering FlipKickRecovery!)
        t_raw = clamp((fi - TAIL_BLEND_START) / max(1e-6, TAIL_BLEND_END - TAIL_BLEND_START), 0.0, 1.0)
        tail_w = t_raw * t_raw
        if tail_w > 0.0:
            for name in order:
                qa = q_local[name]
                qb = entry_roll_q[name]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[name] = qa.slerp(qb, tail_w).normalized()
            hp = hp.lerp(entry_roll_hp, tail_w)

        apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()

        M = arm.matrix_world
        foot_zs = []
        for fn in ("LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase"):
            pb = arm.pose.bones[deform_map[fn]]
            foot_zs.append((M @ pb.head).z)
            foot_zs.append((M @ pb.tail).z)
        low_z = min(foot_zs)

        if i <= TAKEOFF_FRAME:
            pin_delta = (0.006 - low_z) / scale_factor
            hp.y += pin_delta
            if i == TAKEOFF_FRAME:
                takeoff_pin_offset = pin_delta
            apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
            deps.update()
            low_z = 0.006
            min_grounded_foot_z = min(min_grounded_foot_z, low_z)
            lh_z = (M @ arm.pose.bones[deform_map["LeftHand"]].tail).z
            rh_z = (M @ arm.pose.bones[deform_map["RightHand"]].tail).z
            min_crouch_hand_z = min(min_crouch_hand_z, lh_z, rh_z)
        else:
            if i <= TAKEOFF_FRAME + 5:
                decay = 1.0 - smoothstep(float(TAKEOFF_FRAME), float(TAKEOFF_FRAME + 5), fi)
                hp.y += takeoff_pin_offset * decay
                apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
                deps.update()
                foot_zs = []
                for fn in ("LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase"):
                    pb = arm.pose.bones[deform_map[fn]]
                    foot_zs.append((M @ pb.head).z)
                    foot_zs.append((M @ pb.tail).z)
                low_z = min(foot_zs)

            if low_z < 0.015:
                hp.y += (0.015 - low_z) / scale_factor
                apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
                deps.update()
                low_z = 0.015
            if i >= LAND_FRAME:
                min_grounded_foot_z = min(min_grounded_foot_z, low_z)

        if i in (0, 11, 18, 24, 30, 35, 40, 42, 44, 46, 47, 48, 52, 56, 65, 74, 83):
            r_hand_pb = arm.pose.bones[deform_map["RightHand"]]
            l_hand_pb = arm.pose.bones[deform_map["LeftHand"]]
            ph = M @ r_hand_pb.tail
            pl = M @ l_hand_pb.tail
            print(f"  STRIKE_ARC f{i:02d} | LHand=({-pl.x:+.2f},{pl.z:+.2f},{-pl.y:+.2f}) | RFist=({-ph.x:+.2f},{ph.z:+.2f},{-ph.y:+.2f})")

        if i == CONTACT_FRAME:
            r_hand_pb = arm.pose.bones[deform_map["RightHand"]]
            contact_fist_world_bl = M @ r_hand_pb.tail

        for name in order:
            qn = q_local[name]
            if bone_tracks_q[name] and bone_tracks_q[name][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[name].append(qn)

        hips_pos_track.append(hp)
        root_fwd_gltf = eval_pchip(root_fwd_keys, fi)
        root_track.extend([round(root_fwd_gltf, 5), 0.0])
        up_norm = clamp((hp.y - min_hip_y) / max(1e-4, max_hip_y - min_hip_y), 0.0, 1.0)
        up_curve.append(round(up_norm, 4))

    contact_unity = [
        round(-contact_fist_world_bl.x, 4),
        round(contact_fist_world_bl.z, 4),
        round(-contact_fist_world_bl.y, 4),
    ]

    times = [round(i / FPS, 5) for i in range(NUM_SAMPLES)]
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
        "name": "dekuSmashPunch",
        "duration": round(DURATION, 4),
        "fps": FPS,
        "lastFrame": LAST_FRAME,
        "pivotFrame": CROUCH_FRAME,
        "takeoffFrame": TAKEOFF_FRAME,
        "flipApexFrame": WINDUP_APEX_FRAME,
        "contactFrame": CONTACT_FRAME,
        "followThroughFrame": FOLLOW_THROUGH_FRAME,
        "landFrame": LAND_FRAME,
        "contactFoot": "RightHand",
        "contactLocalOffset": contact_unity,
        "authoredUpMax": round((max_hip_y - min_hip_y) * scale_factor, 4),
        "times": times,
        "root": root_track,
        "upCurve": up_curve,
        "bones": bones_out,
    }

    os.makedirs(os.path.dirname(OUT_JSON), exist_ok=True)
    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump(clip_json, f, separators=(",", ":"))

    print(f"EXPORTED {OUT_JSON} ({os.path.getsize(OUT_JSON)} bytes, dur={DURATION:.4f}s, frames={NUM_SAMPLES})")
    print(f"  crouch=f{CROUCH_FRAME} takeoff=f{TAKEOFF_FRAME} coilApex=f{WINDUP_APEX_FRAME} contact=f{CONTACT_FRAME} followThrough=f{FOLLOW_THROUGH_FRAME} land=f{LAND_FRAME}")
    print(f"  contactLocalOffset (Unity X,Y,Z)={contact_unity}  minGroundedFootZ={min_grounded_foot_z:.4f}m  minCrouchHandZ={min_crouch_hand_z:.4f}m")

    if os.path.exists(OUT_RECOVERY_JSON):
        with open(OUT_RECOVERY_JSON, "r", encoding="utf-8") as rf:
            rec_json = json.load(rf)
        s_map = {b["name"]: b["q"] for b in clip_json["bones"]}
        r_map = {b["name"]: b["q"] for b in rec_json["bones"]}
        max_e, wb = 0.0, ""
        for bn in order:
            qe = gltf_arr_to_q(s_map[bn][LAST_FRAME * 4 : LAST_FRAME * 4 + 4])
            qb = gltf_arr_to_q(r_map[bn][0:4])
            err = math.degrees(2.0 * math.acos(min(1.0, abs(qe.dot(qb)))))
            if err > max_e:
                max_e, wb = err, bn
        print(f"SEAM_CHECK (DekuSmashPunch f{LAST_FRAME} -> Recovery f0): MAX_BONE_ERR={max_e:.3f} deg (worst={wb})")


if __name__ == "__main__":
    generate_deku_smash_punch()
