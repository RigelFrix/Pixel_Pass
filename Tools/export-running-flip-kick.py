"""
Authors a hyper-stylized, exaggerated anime fight-sequence Mid-Air Flip-Kick for Niko
(triggered exclusively mid-air from an Evolved Sprint):
  Instant mid-air flash-coil -> oblique 3D corkscrew front-flip -> exaggerated bow-draw
  chamber -> lightning whip-kick with 172-deg split-V silhouette & Sakuga impact hold ->
  sky-cleaving vertical follow-through -> poised airborne/landing recovery.

  Outputs:
    - Assets/Characters/Niko/Data/running-flip-kick.json

  Usage (Blender 5.2 headless):
    blender --background --python Tools/export-running-flip-kick.py -- --preview <out_png>
"""
import json
import math
import os
import sys
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
RF_DIR = os.path.normpath(os.path.join(REPO, "..", "RigelFrix.github.io", "assets", "niko"))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")

REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
SRC_RUN_JSON = os.path.join(RF_DIR, "run.json")
SRC_SPRINT_JSON = os.path.join(RF_DIR, "sprint.json")
SRC_ROLL_JSON = os.path.join(RF_DIR, "roll.json")
SRC_IDLE_JSON = os.path.join(RF_DIR, "idle.json")
OUT_JSON = os.path.join(LOCAL_DATA, "running-flip-kick.json")
OUT_ALT_JSON = os.path.join(LOCAL_DATA, "running-flip-kick-alt.json")
OUT_GROUNDED_JSON = os.path.join(LOCAL_DATA, "grounded-tornado-kick.json")
OUT_GROUNDED_ALT_JSON = os.path.join(LOCAL_DATA, "grounded-tornado-kick-alt.json")
OUT_RECOVERY_JSON = os.path.join(LOCAL_DATA, "flip-kick-recovery.json")

# Authoring timing (60 fps, 0.733s Mid-Air Aerial Bow-Draw / Scissor-Cock Volley + CCW Twist = 45 samples / lastFrame = 44)
FPS = 60.0
LAST_FRAME = 44
NUM_SAMPLES = LAST_FRAME + 1
DURATION = LAST_FRAME / FPS  # 0.7333s

# Grounded Evolved-Sprint CCW Tornado Kick (@jankyanims f08..f38 1:1 with extended readable 0.467s grounded pivot wind-up!)
GND_LAST_FRAME = 67
GND_NUM_SAMPLES = GND_LAST_FRAME + 1
GND_DURATION = GND_LAST_FRAME / FPS  # 1.1167s
GND_PIVOT_FRAME = 10         # 0.167s — deep grounded pivot foot plant (dust beat)
GND_TAKEOFF_FRAME = 28       # 0.467s — explosive grounded skyward launch off planted left leg!
GND_CONTACT_FRAME = 40       # 0.667s — dead-center forward horizontal volley impact (continuous CCW momentum!)
GND_FOLLOW_FRAME = 48        # 0.800s — high overhead-left CCW leg follow-through while torso twists belly-down
GND_LAND_FRAME = 60          # 1.000s — parkour dive-brace touchdown matching flip-kick-recovery f00!

# After-kick readable parkour dive-and-shoulder-roll from authentic roll.json (f4.5..f35) -> phase-matched sprint.json (60 fps, 0.75s = 46 samples)
REC_LAST_FRAME = 45
REC_NUM_SAMPLES = REC_LAST_FRAME + 1
REC_DURATION = REC_LAST_FRAME / FPS  # 0.7500s
REC_ROLL_START_FRAME = 7     # 0.117s — hands reach ground entering diagonal shoulder-roll (roll.json ~f10)
REC_ROLL_APEX_FRAME = 18     # 0.300s — wide staggered-leg parkour roll apex (roll.json ~f19)
REC_HAND_PUSH_FRAME = 29     # 0.483s — athletic low crouch drive-up (roll.json ~f28)
REC_CANCEL_FRAME = 37        # 0.617s — early move-cancel directly into standard Sprint/Jog
ROLL_ENTRY_FRAME = 4.5       # Natural falling-recovery / parkour dive-brace pose shared by Kick ends & Recovery f00!

# Mid-Air key gameplay/timing beat frames (Aerial Bow-Draw / Scissor-Cock -> impact @ f18 -> continuous CCW twist -> dive-brace!)
TAKEOFF_FRAME = 4          # 0.067s — airborne scissor-lift entry into bow-draw
FLIP_APEX_FRAME = 11       # 0.183s — peak Aerial Bow-Draw / Scissor-Cock (no spin: chest open, arms wide, right leg cocked far back)
CONTACT_FRAME = 18         # 0.300s — dead-center forward horizontal volley impact (+94 deg CCW)
FOLLOW_THROUGH_FRAME = 27  # 0.450s — high overhead-left CCW leg follow-through & belly-down aerial twist
LAND_FRAME = 39            # 0.650s — parkour dive-brace matching flip-kick-recovery f00!

# glTF Right-Handed axes (+X forward, +Y up, +Z right):
#   AX_PITCH (+Z): +angle pitches UP-bones backward / swings DOWN-bones forward; -angle front-flips!
#   AX_YAW   (+Y): +angle turns LEFT (CCW from above); -angle turns RIGHT (CW from above)
#   AX_ROLL  (+X): +angle leans UP-bones RIGHT / swings DOWN-bones LEFT; -angle leans LEFT / abducts Right limb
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


def gltf_arr_to_q(arr):
    return Quaternion((arr[3], arr[0], arr[1], arr[2])).normalized()


def q_to_gltf_arr(q):
    qn = q.normalized()
    return [round(qn.x, 5), round(qn.y, 5), round(qn.z, 5), round(qn.w, 5)]


def gltf_q_to_bl(gq):
    # glTF (+X fwd, +Y up, +Z right) -> Blender (-Y fwd, +Z up, -X right)
    q = gq.normalized()
    return Quaternion((q.w, -q.z, -q.x, q.y)).normalized()


def bl_quat_to_gltf(bq):
    q = bq.normalized()
    return Quaternion((q.w, -q.y, q.z, -q.x)).normalized()


def gltf_vec_to_bl(v):
    return Vector((-v[2], -v[0], v[1]))


def eval_pchip(keys, x):
    """Fritsch-Carlson monotonic cubic Hermite curve (C1 smooth, zero ringing/overshoot)."""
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
        if p and p in rest_world:
            rest_world[name] = (rest_world[p] @ rest_local[name]).normalized()
        else:
            rest_world[name] = rest_local[name].copy()
    scale_factor = float(rest_data.get("scaleFactor", 2.15501))
    return order, parents, rest_local, rest_world, rest_pos, scale_factor


def load_clip_pose(path, frame_idx=0):
    d = json.load(open(path, "r", encoding="utf-8"))
    quats = {}
    hips_pos = None
    for b in d["bones"]:
        name = b["name"]
        n = len(b["q"]) // 4
        fi = clamp(frame_idx, 0, n - 1)
        quats[name] = gltf_arr_to_q(b["q"][fi * 4 : fi * 4 + 4])
        if name == "Hips" and b.get("pos"):
            np = len(b["pos"]) // 3
            pi = clamp(frame_idx, 0, np - 1)
            hips_pos = Vector((b["pos"][pi * 3], b["pos"][pi * 3 + 1], b["pos"][pi * 3 + 2]))
    return quats, hips_pos


def build_neutral_standing_base(idle_q0, rest_local, order):
    """Starts from idle.json f0 for natural finger/shoulder/spine resting posture."""
    base = {}
    for name in order:
        base[name] = idle_q0[name].copy() if name in idle_q0 else rest_local[name].copy()
    return base


def build_symmetric_athletic_base(idle_q0, rest_local, rest_world, order, parents):
    """
    True 100%-symmetric neutral athletic standing base for biomechanically accurate authoring:
    - Uses symmetric T-pose `rest_local` for Hips, Spine, Neck, Head, Shoulders, Arms, Legs, Feet
      (so 0 deg knee = truly straight leg, 0 deg elbow = truly straight arm, zero asymmetric idle bend!).
    - Drops LeftArm (-76 deg AX_ROLL) and RightArm (+76 deg AX_ROLL) cleanly to neutral relaxed sides
      with palms facing inward so +AX_PITCH bends BOTH elbows along their exact anatomical hinge axis!
    - Preserves `idle_q0` curled finger poses (`Thumb/Index/Middle/Ring/Pinky`) for natural athletic hands.
    """
    base_local = {}
    for name in order:
        if any(tok in name for tok in ("Thumb", "Index", "Middle", "Ring", "Pinky")):
            base_local[name] = idle_q0[name].copy() if name in idle_q0 else rest_local[name].copy()
        else:
            base_local[name] = rest_local[name].copy()

    # Drop T-pose arms cleanly down to relaxed athletic sides (palms inward -> natural +AX_PITCH elbow hinge)
    arm_drop_deltas = {
        "LeftShoulder": make_euler_gltf(roll_deg=-4.0),
        "RightShoulder": make_euler_gltf(roll_deg=4.0),
        "LeftArm": make_euler_gltf(roll_deg=-74.0),
        "RightArm": make_euler_gltf(roll_deg=74.0),
    }
    identity = Quaternion((1.0, 0.0, 0.0, 0.0))
    return build_pose_from_deltas(base_local, rest_world, order, parents, arm_drop_deltas, identity)


def make_euler_gltf(pitch_deg=0.0, yaw_deg=0.0, roll_deg=0.0):
    """Builds a glTF world-space delta quaternion: Yaw * Roll * Pitch (clean athletic order)."""
    qp = Quaternion(AX_PITCH, math.radians(pitch_deg))
    qr = Quaternion(AX_ROLL, math.radians(roll_deg))
    qy = Quaternion(AX_YAW, math.radians(yaw_deg))
    return (qy @ qr @ qp).normalized()


def build_pose_from_deltas(base_local, rest_world, order, parents, world_deltas, hips_world_delta):
    """
    Constructs a full 65-bone local quaternion dictionary cleanly:
    1. Starts from a neutral upright base pose (`idle_q0` -> natural fingers & shoulders).
    2. Computes body-frame world rotations with additive limb/spine deltas in upright body space.
    3. Applies the continuous `hips_world_delta` (full 360-deg front-flip + corkscrew tilt + yaw)
       to the whole body cleanly so every limb rides the flip with ZERO gimbal lock!
    """
    # Compute base world rotations (upright body frame)
    base_world = {}
    for name in order:
        p = parents[name]
        base_world[name] = (base_world[p] @ base_local[name]).normalized() if (p and p in base_world) else base_local[name].copy()

    # Apply per-bone hierarchical deltas in body space (so rotating Spine rotates arms/head naturally,
    # and rotating UpLeg rotates Leg/Foot naturally!)
    body_world = {}
    accum_delta = {}
    for name in order:
        p = parents[name]
        parent_acc = accum_delta[p] if (p and p in accum_delta) else Quaternion((1.0, 0.0, 0.0, 0.0))
        local_d = world_deltas.get(name, Quaternion((1.0, 0.0, 0.0, 0.0)))
        # Compose this bone's body-space delta on top of its parent's accumulated body-space delta
        acc = (parent_acc @ local_d).normalized()
        accum_delta[name] = acc
        # Rotate base world orientation by accumulated body-space delta, then by whole-body flip!
        body_world[name] = (hips_world_delta @ acc @ base_world[name]).normalized()

    # Convert back to local bone quaternions
    out_local = {}
    for name in order:
        p = parents[name]
        if p and p in body_world:
            out_local[name] = (body_world[p].inverted() @ body_world[name]).normalized()
        else:
            out_local[name] = body_world[name].copy()
    return out_local


def build_channel_deltas(ch):
    """Builds the full acrobatic upper/lower body bone delta dictionary including clavicles, 3-axis arms & expressive wrists."""
    sp = ch["spine_pitch"]
    sy = ch["spine_yaw"]
    sr = ch["spine_roll"]
    return {
        "Spine": make_euler_gltf(pitch_deg=sp * 0.28, yaw_deg=sy * 0.28, roll_deg=sr * 0.28),
        "Spine1": make_euler_gltf(pitch_deg=sp * 0.36, yaw_deg=sy * 0.36, roll_deg=sr * 0.36),
        "Spine2": make_euler_gltf(pitch_deg=sp * 0.36, yaw_deg=sy * 0.36, roll_deg=sr * 0.36),
        "Neck": make_euler_gltf(pitch_deg=ch["head_pitch"] * 0.35, yaw_deg=ch["head_yaw"] * 0.35),
        "Head": make_euler_gltf(pitch_deg=ch["head_pitch"] * 0.65, yaw_deg=ch["head_yaw"] * 0.65),
        "LeftShoulder": make_euler_gltf(pitch_deg=ch.get("l_sh_pitch", 0.0), roll_deg=ch.get("l_sh_roll", 0.0)),
        "RightShoulder": make_euler_gltf(pitch_deg=ch.get("r_sh_pitch", 0.0), roll_deg=ch.get("r_sh_roll", 0.0)),
        "RightUpLeg": make_euler_gltf(pitch_deg=ch["r_hip_pitch"], roll_deg=ch["r_hip_roll"]),
        "RightLeg": make_euler_gltf(pitch_deg=ch["r_knee_pitch"]),
        "RightFoot": make_euler_gltf(pitch_deg=ch["r_foot_pitch"]),
        "LeftUpLeg": make_euler_gltf(pitch_deg=ch["l_hip_pitch"], roll_deg=ch["l_hip_roll"]),
        "LeftLeg": make_euler_gltf(pitch_deg=ch["l_knee_pitch"]),
        "LeftFoot": make_euler_gltf(pitch_deg=ch["l_foot_pitch"]),
        "LeftArm": make_euler_gltf(pitch_deg=ch["l_arm_pitch"], yaw_deg=ch.get("l_arm_yaw", 0.0), roll_deg=ch["l_arm_roll"]),
        "LeftForeArm": make_euler_gltf(pitch_deg=ch["l_forearm_pitch"], roll_deg=ch.get("l_forearm_roll", 0.0)),
        "LeftHand": make_euler_gltf(pitch_deg=ch.get("l_hand_pitch", 0.0), roll_deg=ch.get("l_hand_roll", 0.0)),
        "RightArm": make_euler_gltf(pitch_deg=ch["r_arm_pitch"], yaw_deg=ch.get("r_arm_yaw", 0.0), roll_deg=ch["r_arm_roll"]),
        "RightForeArm": make_euler_gltf(pitch_deg=ch["r_forearm_pitch"], roll_deg=ch.get("r_forearm_roll", 0.0)),
        "RightHand": make_euler_gltf(pitch_deg=ch.get("r_hand_pitch", 0.0), roll_deg=ch.get("r_hand_roll", 0.0)),
    }


def sample_flip_kick_channels(f):
    """
    Biomechanically realistic + orthographically readable athletic curves at frame f in [0..44] (60fps, 0.733s)
    for the refined MID-AIR AERIAL BOW-DRAW / SCISSOR-COCK VOLLEY + CCW TWIST (authored on
    `build_symmetric_athletic_base` where 0 deg = truly straight leg/arm and every joint respects natural
    human anatomical ranges!):
      - Phase 1 (f00..f12): CONTINUOUS ELASTIC AERIAL BOW-DRAW / SCISSOR-COCK (ZERO pre-spin, ZERO plateau!):
        * Pelvis & chest arch elastically backward (+16/+24 deg) with a subtle -22 deg CW counter-load
        * Left leg pumps smoothly up & forward (+74 deg scissor-lift, natural ~90 deg knee)
        * Right kicking leg draws elastically back (-64 deg, natural ~109 deg knee, NEVER hyper-folded into thigh!)
        * Left aiming arm extends forward-out & right wing sweeps wide back with truly straight athletic elbows (~20 deg!)
      - Phase 2 (f12..f18): Smooth 5-frame scissor-switch whip (max knee step <= 28 deg/f, human neck yaw <= 40 deg) ->
                            dead-center forward horizontal volley impact (f18 @ +86 deg CCW, R knee truly straight ~9 deg!)
      - Phase 3 (f18..f32): Continuous unbroken CCW rotational leg sweep + athletic aerial twist-dive (hips -44, spine -22)
                            with wide spotting/balance arms (ZERO fist-in-chin/chest clipping!)
      - Phase 4 (f32..f44): Smooth 65-bone slerp straight into roll.json f4.5 dive-brace (+360 deg == 0 deg, <0.1 deg seam)
                            with continuous floor clearance across all frames (ZERO landing pop!).
    """
    # --- PELVIS ORIENTATION ---
    hips_pitch = eval_pchip([
        (0, -10.0), (4, 2.0), (8, 12.0), (12, 16.0),          # Continuous elastic rise into proud open aerial bow-draw
        (15, 14.0), (18, 16.0),                               # Heroic athletic volley arch at impact!
        (22, -14.0), (26, -40.0), (30, -44.0),                # Athletic aerial twist-dive (never upside-down!)
        (36, -36.0), (44, -32.0),
    ], f)

    hips_roll = eval_pchip([
        (0, 0.0), (5, -8.0), (9, -14.0), (12, -26.0),         # Stays proud & readable in bow-draw, begins smooth roll-in
        (15, -52.0), (18, -72.0),                             # Clean horizontal volley lay-out at impact!
        (22, -76.0), (26, -54.0), (30, -26.0),
        (36, -8.0), (44, 0.0),
    ], f)

    # ZERO PRE-SPIN! Smooth elastic -22 deg CW counter-load -> crisp CCW whip through dead-center impact (+86) -> +360 deg!
    hips_yaw = eval_pchip([
        (0, 0.0), (4, -10.0), (8, -18.0), (11, -22.0),        # Elastic counter-load right during bow-draw (NO pre-spin!)
        (13, -6.0), (15, 28.0), (17, 66.0), (18, 86.0),       # Smooth explosive scissor-whip straight into dead-center impact!
        (21, 136.0), (24, 196.0), (27, 258.0), (31, 314.0),   # Continuous unbroken CCW leg & hip follow-through!
        (35, 344.0), (39, 356.0), (44, 360.0),                # Exact +360 deg (== 0 deg) aligned with roll.json f4.5!
    ], f)

    # --- SPINE & HEAD (Natural human thoracic & cervical ranges!) ---
    spine_pitch = eval_pchip([
        (0, -6.0), (4, 8.0), (8, 18.0), (12, 24.0),           # Proud elastic chest-open bow-draw arch!
        (15, 20.0), (18, 24.0),                               # Athletic volley arch at impact!
        (22, -4.0), (27, -22.0), (33, -22.0), (44, -18.0),    # Clean tuck toward parkour dive-brace
    ], f)

    spine_yaw = eval_pchip([
        (0, -4.0), (4, -16.0), (8, -28.0), (12, -32.0),       # Ribcage loads real rotational torque in bow-draw!
        (15, -24.0), (18, -22.0),                             # Counter-twists cleanly open on impact
        (22, 14.0), (27, 26.0), (34, 10.0), (44, 0.0),
    ], f)

    spine_roll = eval_pchip([
        (0, 0.0), (6, -6.0), (11, -8.0), (15, 10.0),          # Opens ribcage away in bow-draw, arches cleanly at impact
        (18, 22.0), (23, 16.0), (29, 8.0), (36, 2.0), (44, 0.0),
    ], f)

    head_pitch = eval_pchip([
        (0, 6.0), (5, -4.0), (11, -12.0), (15, -10.0),        # Eyes stay level & locked straight ahead onto the ball!
        (18, -10.0), (23, 12.0), (29, 22.0), (37, 16.0), (44, 14.0),
    ], f)

    head_yaw = eval_pchip([
        (0, 4.0), (5, 22.0), (11, 34.0), (14, 10.0),          # Human cervical tracking (<= 40 deg!) locked on target
        (16, -24.0), (18, -40.0), (23, -12.0), (29, 12.0), (37, 4.0), (44, 0.0),
    ], f)

    # --- RIGHT LEG (Elastic bowstring pull -> smooth 5-frame whip unfold -> TRULY STRAIGHT dead-center volley!) ---
    r_hip_pitch = eval_pchip([
        (0, -14.0), (4, -36.0), (8, -56.0), (12, -64.0),      # Smooth elastic pull behind arched torso (NO flat stall!)
        (14, -44.0), (16, -16.0), (18, 6.0),                  # Whips cleanly to dead-center forward (+Z) impact!
        (21, 42.0), (24, 56.0), (27, 38.0),                   # Continuous unbroken CCW follow-through sweep!
        (31, 8.0), (37, 14.0), (44, 18.0),
    ], f)

    r_hip_roll = eval_pchip([
        (0, -4.0), (6, -10.0), (11, -16.0), (14, -30.0),      # Clean hip abduction sweep into horizontal volley!
        (16, -46.0), (18, -58.0),
        (21, -56.0), (24, -46.0), (28, -24.0),
        (33, -8.0), (39, -2.0), (44, 0.0),
    ], f)

    # True anatomical knee angles on symmetric base (0 = ~7 deg straight, -102 = ~109 deg athletic tuck; max step <= 28 deg/f!)
    r_knee_pitch = eval_pchip([
        (0, -56.0), (4, -78.0), (8, -94.0), (12, -102.0),     # Natural athletic heel-draw (never clips thigh!)
        (13, -98.0), (14, -82.0), (15, -58.0), (16, -30.0),   # Smooth 5-frame whip unfold (zero knee snap!)
        (17, -8.0), (18, -2.0), (21, -2.0), (24, -8.0), (27, -20.0),  # TRULY STRAIGHT KICKING LEG (~9 deg!)
        (31, -44.0), (37, -62.0), (44, -64.0),
    ], f)

    r_foot_pitch = eval_pchip([
        (0, -20.0), (6, -34.0), (12, -44.0), (16, -46.0),     # Clean athletic instep point through whip & impact!
        (18, -48.0), (22, -44.0), (27, -30.0),
        (33, -16.0), (39, -10.0), (44, -8.0),
    ], f)

    # --- LEFT LEG (Smooth high scissor-pump during bow-draw -> athletic scissor-switch counterbalance at impact!) ---
    l_hip_pitch = eval_pchip([
        (0, 34.0), (4, 52.0), (8, 66.0), (12, 74.0),          # Smooth athletic scissor-lift knee (clear below chest)
        (14, 50.0), (16, 12.0), (18, -18.0),                  # Powerful scissor-switch down-back into volley split!
        (22, -26.0), (27, -16.0), (32, 18.0), (38, 38.0), (44, 42.0),
    ], f)

    l_hip_roll = eval_pchip([
        (0, 4.0), (6, 8.0), (11, 12.0), (14, 28.0),
        (16, 44.0), (18, 52.0),
        (22, 38.0), (27, 20.0), (34, 8.0), (44, 4.0),
    ], f)

    l_knee_pitch = eval_pchip([
        (0, -64.0), (4, -74.0), (8, -82.0), (12, -84.0),      # Crisp athletic scissor tuck (~91 deg true knee bend)
        (15, -52.0), (18, -22.0),
        (23, -44.0), (28, -60.0), (35, -64.0), (44, -64.0),
    ], f)

    l_foot_pitch = eval_pchip([
        (0, -20.0), (11, -34.0), (18, -38.0), (23, -28.0), (31, -14.0), (44, -8.0),
    ], f)

    # --- LEFT ARM + SHOULDER + HAND (Long extended forward-out aiming arm -> smooth wide counter-fling -> wide floor spot!) ---
    l_sh_pitch = eval_pchip([
        (0, 4.0), (6, 12.0), (12, 16.0), (15, 6.0), (18, -10.0), (24, 14.0), (32, 10.0), (44, 6.0),
    ], f)
    l_sh_roll = eval_pchip([
        (0, 4.0), (6, 12.0), (12, 14.0), (15, 14.0), (18, 18.0), (25, 14.0), (34, 6.0), (44, 0.0),
    ], f)
    l_arm_pitch = eval_pchip([
        (0, 38.0), (5, 52.0), (10, 62.0), (12, 64.0),         # Long clean forward-out aiming arm (front of bow!)
        (14, 34.0), (16, -8.0), (18, -46.0),                  # Smooth explosive wide counter-fling on impact!
        (20, -24.0), (22, 8.0), (25, 48.0), (28, 68.0),       # Wide athletic spotting arm toward landing (NO chin clip!)
        (33, 76.0), (39, 68.0), (44, 62.0),
    ], f)
    l_arm_yaw = eval_pchip([
        (0, 4.0), (6, 10.0), (12, 14.0), (15, 0.0), (18, -24.0), (24, -14.0), (31, 10.0), (39, 4.0), (44, 0.0),
    ], f)
    l_arm_roll = eval_pchip([
        (0, 22.0), (6, 32.0), (12, 38.0), (15, 54.0),         # Open silhouette completely clear of head & chest!
        (18, 74.0), (23, 66.0), (29, 46.0), (37, 24.0), (44, 16.0),
    ], f)
    l_forearm_pitch = eval_pchip([
        (0, 36.0), (6, 24.0), (12, 18.0), (15, 24.0),         # True extended athletic arm (~19..37 deg, ZERO T-Rex bend!)
        (18, 16.0), (23, 20.0), (29, 28.0), (37, 32.0), (44, 30.0),
    ], f)
    l_forearm_roll = eval_pchip([
        (0, 0.0), (12, 12.0), (18, -14.0), (27, -10.0), (39, 0.0), (44, 0.0),
    ], f)
    l_hand_pitch = eval_pchip([
        (0, -8.0), (12, -20.0), (18, -22.0), (24, -16.0), (30, 18.0), (38, 10.0), (44, 0.0),
    ], f)
    l_hand_roll = eval_pchip([
        (0, 0.0), (12, 10.0), (18, -12.0), (28, 10.0), (44, 0.0),
    ], f)

    # --- RIGHT ARM + SHOULDER + HAND (Wide swept-back eagle wing -> opposing impact wing -> smooth balance windmill!) ---
    r_sh_pitch = eval_pchip([
        (0, -4.0), (6, -10.0), (12, -14.0), (15, -10.0), (18, -10.0), (24, 12.0), (32, 8.0), (44, 6.0),
    ], f)
    r_sh_roll = eval_pchip([
        (0, -6.0), (6, -14.0), (12, -18.0), (15, -16.0), (18, -18.0), (25, -14.0), (34, -6.0), (44, 0.0),
    ], f)
    r_arm_pitch = eval_pchip([
        (0, -20.0), (5, -40.0), (10, -52.0), (12, -54.0),     # Swept wide back behind torso like a drawn bow wing!
        (15, -48.0), (18, -42.0),                             # Wide opposing wing at impact!
        (22, -74.0), (27, -26.0), (33, 34.0), (39, 56.0), (44, 58.0),  # Smooth balance windmill -> dive-brace!
    ], f)
    r_arm_yaw = eval_pchip([
        (0, 8.0), (6, 20.0), (12, 28.0), (15, 26.0), (18, 26.0), (24, 20.0), (31, -8.0), (39, -4.0), (44, 0.0),
    ], f)
    r_arm_roll = eval_pchip([
        (0, -28.0), (6, -54.0), (12, -72.0), (15, -74.0),     # Wide crisp eagle-wing span in orthographic view!
        (18, -76.0), (23, -72.0), (29, -48.0), (37, -24.0), (44, -14.0),
    ], f)
    r_forearm_pitch = eval_pchip([
        (0, 38.0), (6, 26.0), (12, 20.0), (15, 24.0),         # Long clean extension (true ~20..39 deg elbow!)
        (18, 20.0), (22, 16.0), (28, 24.0), (37, 32.0), (44, 30.0),
    ], f)
    r_forearm_roll = eval_pchip([
        (0, 0.0), (12, -12.0), (18, 14.0), (27, 10.0), (39, 0.0), (44, 0.0),
    ], f)
    r_hand_pitch = eval_pchip([
        (0, -8.0), (12, -22.0), (18, -22.0), (23, -18.0), (30, 16.0), (39, 10.0), (44, 0.0),
    ], f)
    r_hand_roll = eval_pchip([
        (0, 0.0), (12, -10.0), (18, 12.0), (28, -10.0), (44, 0.0),
    ], f)

    # Smooth natural aerial pelvis arc -> monotonic descent into dive-brace (zero floor-clamp bounce!)
    hips_y = eval_pchip([
        (0, 0.560), (6, 0.585), (12, 0.605), (18, 0.610),
        (23, 0.585), (28, 0.545), (33, 0.508), (37, 0.478), (41, 0.425), (44, 0.385),
    ], f)

    hips_x = eval_pchip([
        (0, 0.006), (12, -0.024), (18, 0.028), (23, 0.018), (31, 0.004), (44, -0.0012),
    ], f)

    hips_z = eval_pchip([
        (0, 0.0), (12, 0.020), (18, -0.024), (30, -0.008), (44, 0.0),
    ], f)

    # Exact same root forward curve as alt variant so gameplay carry & timing match 1:1!
    root_fwd = eval_pchip([
        (0, 0.0), (7, 0.44), (11, 0.68), (18, 1.08), (25, 1.40), (34, 1.76), (44, 2.08),
    ], f)

    return {
        "hips_pitch": hips_pitch, "hips_roll": hips_roll, "hips_yaw": hips_yaw,
        "spine_pitch": spine_pitch, "spine_yaw": spine_yaw, "spine_roll": spine_roll,
        "head_pitch": head_pitch, "head_yaw": head_yaw,
        "r_hip_pitch": r_hip_pitch, "r_hip_roll": r_hip_roll, "r_knee_pitch": r_knee_pitch, "r_foot_pitch": r_foot_pitch,
        "l_hip_pitch": l_hip_pitch, "l_hip_roll": l_hip_roll, "l_knee_pitch": l_knee_pitch, "l_foot_pitch": l_foot_pitch,
        "l_sh_pitch": l_sh_pitch, "l_sh_roll": l_sh_roll,
        "r_sh_pitch": r_sh_pitch, "r_sh_roll": r_sh_roll,
        "l_arm_pitch": l_arm_pitch, "l_arm_yaw": l_arm_yaw, "l_arm_roll": l_arm_roll,
        "l_forearm_pitch": l_forearm_pitch, "l_forearm_roll": l_forearm_roll,
        "l_hand_pitch": l_hand_pitch, "l_hand_roll": l_hand_roll,
        "r_arm_pitch": r_arm_pitch, "r_arm_yaw": r_arm_yaw, "r_arm_roll": r_arm_roll,
        "r_forearm_pitch": r_forearm_pitch, "r_forearm_roll": r_forearm_roll,
        "r_hand_pitch": r_hand_pitch, "r_hand_roll": r_hand_roll,
        "hips_x": hips_x, "hips_y": hips_y, "hips_z": hips_z,
        "root_fwd": root_fwd,
    }


def sample_flip_kick_alt_channels(f):
    """
    Previous Mid-Air Aerial Bow-Draw / Scissor-Cock Volley variant (preserved verbatim as a second peer
    variant for 50/50 randomized Mid-Air Tornado Kick playback with identical length, beats, and output).
    Authored on `build_neutral_standing_base`.
    """
    hips_pitch = eval_pchip([
        (0, -8.0), (5, 10.0), (11, 18.0), (14, 16.0),         # HEROIC AERIAL BOW-DRAW ARCH (open & zero foreshortening in ortho!)
        (17, 16.0), (18, 20.0),                               # Snaps into HEROIC BANANA-ARCH VOLLEY IMPACT!
        (22, -28.0), (27, -68.0), (31, -58.0),                # Deep nose-down / belly-down aerial cartwheel whip!
        (37, -42.0), (44, -34.0),
    ], f)

    hips_roll = eval_pchip([
        (0, 0.0), (5, -8.0), (11, -18.0), (14, -44.0),        # Stays proud & readable in bow-draw, then lays out into whip!
        (17, -74.0), (18, -76.0),                             # Full horizontal lay-out at impact!
        (22, -86.0), (27, -64.0), (32, -28.0),
        (38, -8.0), (44, 0.0),
    ], f)

    # ZERO PRE-SPIN! Subtle -22 deg CW elastic counter-draw in bow-draw -> explosive CCW whip through impact (+94) -> +360 deg!
    hips_yaw = eval_pchip([
        (0, 0.0), (5, -14.0), (11, -22.0), (14, 12.0),        # Counter-loads hip right during bow-draw (NO pre-spin!)
        (16, 58.0), (18, 94.0),                               # Lightning scissor-whip straight into dead-center impact!
        (21, 142.0), (24, 200.0), (28, 268.0), (32, 322.0),   # Continuous unbroken CCW leg & hip follow-through!
        (36, 348.0), (40, 358.0), (44, 360.0),                # Exact +360 deg (== 0 deg) aligned with roll.json f4.5!
    ], f)

    spine_pitch = eval_pchip([
        (0, -2.0), (5, 18.0), (11, 28.0), (14, 22.0),         # PROUD TAUGHT BOW-DRAW BACK-ARCH (face & chest 100% readable!)
        (17, 26.0), (18, 32.0),                               # Heroic banana-arch impact!
        (22, -14.0), (27, -36.0), (34, -30.0), (44, -22.0),   # Deep forward C-curve through aerial cartwheel!
    ], f)

    spine_yaw = eval_pchip([
        (0, -6.0), (5, -24.0), (11, -38.0), (14, -18.0),      # Ribcage twists open right in bow-draw, storing huge torque!
        (17, -24.0), (18, -28.0),
        (22, 24.0), (27, 36.0), (35, 12.0), (44, 0.0),
    ], f)

    spine_roll = eval_pchip([
        (0, 0.0), (6, -6.0), (11, -10.0), (15, 18.0),         # Opens ribcage away during draw, then whips into +30 arch!
        (18, 30.0), (23, 22.0), (29, 10.0), (37, 2.0), (44, 0.0),
    ], f)

    head_pitch = eval_pchip([
        (0, 4.0), (5, -10.0), (11, -18.0), (15, -14.0),       # Eyes laser-locked straight ahead onto the ball!
        (18, -14.0), (23, 20.0), (29, 34.0), (38, 20.0), (44, 16.0),
    ], f)

    head_yaw = eval_pchip([
        (0, 6.0), (6, 26.0), (11, 40.0), (15, -24.0),         # Counter-rotates to keep face locked forward during bow-draw!
        (18, -56.0), (23, -14.0), (29, 16.0), (37, 6.0), (44, 0.0),
    ], f)

    # --- RIGHT LEG (DRAWS WAY BACK BEHIND ARCHED TORSO like a slingshot -> LIGHTNING SCISSOR WHIP TO DEAD-CENTER +Z!) ---
    r_hip_pitch = eval_pchip([
        (0, -10.0), (5, -52.0), (11, -74.0), (14, -56.0),     # DRAWN FAR BEHIND HIPS like a loaded bowstring!
        (17, -6.0), (18, 6.0),                                # SMASHES DEAD-CENTER FORWARD (+Z)!
        (21, 40.0), (24, 56.0), (28, 34.0),                   # Continues rotating CCW high-left -> back-left!
        (33, -8.0), (38, 8.0), (44, 18.0),
    ], f)

    r_hip_roll = eval_pchip([
        (0, -4.0), (6, -12.0), (11, -18.0), (15, -34.0),      # Clean open-hip draw -> sweeps wide horizontal into volley!
        (17, -52.0), (18, -56.0),
        (21, -56.0), (24, -48.0), (29, -24.0),
        (34, -8.0), (39, -2.0), (44, 0.0),
    ], f)

    r_knee_pitch = eval_pchip([
        (0, -68.0), (5, -104.0), (11, -118.0), (14, -120.0),  # Crisp readable cocked shin trailing far behind!
        (17, -1.0), (18, 0.0), (21, 0.0), (24, -3.0), (28, -10.0),
        (33, -38.0), (38, -60.0), (44, -64.0),
    ], f)

    r_foot_pitch = eval_pchip([
        (0, -22.0), (6, -38.0), (11, -48.0), (15, -46.0),     # Pointed toe through entire bow-draw & whip!
        (17, -52.0), (18, -56.0), (22, -50.0), (28, -34.0),
        (34, -16.0), (40, -10.0), (44, -8.0),
    ], f)

    # --- LEFT LEG (HIGH FORWARD SCISSOR-LIFT during bow-draw -> EXPLOSIVE SCISSOR-SWITCH DOWN/OUT on impact!) ---
    l_hip_pitch = eval_pchip([
        (0, 38.0), (5, 66.0), (11, 74.0), (14, 52.0),         # HIGH FORWARD SCISSOR KNEE (clean below chest, never blocks face!)
        (17, -14.0), (18, -18.0),                             # SCISSORS BACK/OUT for dramatic 170-deg split at impact!
        (22, -30.0), (28, -20.0), (33, 20.0), (38, 42.0), (44, 46.0),
    ], f)

    l_hip_roll = eval_pchip([
        (0, 4.0), (6, 10.0), (11, 14.0), (15, 36.0),
        (17, 56.0), (18, 60.0),
        (22, 44.0), (28, 22.0), (35, 8.0), (44, 4.0),
    ], f)

    l_knee_pitch = eval_pchip([
        (0, -68.0), (5, -84.0), (11, -86.0), (14, -70.0),     # Crisp athletic scissor tuck high in front!
        (17, -24.0), (18, -20.0),
        (23, -50.0), (29, -66.0), (36, -64.0), (44, -64.0),
    ], f)

    l_foot_pitch = eval_pchip([
        (0, -24.0), (11, -36.0), (18, -44.0), (23, -32.0), (31, -14.0), (44, -8.0),
    ], f)

    # --- LEFT ARM + SHOULDER + HAND (FORWARD-UP AIMING ARM pointing straight toward target -> RAZOR FLING @ f18 -> CARTWHEEL!) ---
    l_sh_pitch = eval_pchip([
        (0, 6.0), (6, 14.0), (11, 18.0), (15, 8.0), (18, -14.0), (24, 20.0), (31, 16.0), (44, 6.0),
    ], f)
    l_sh_roll = eval_pchip([
        (0, 6.0), (6, 14.0), (11, 18.0), (15, 14.0), (18, 22.0), (25, 18.0), (34, 8.0), (44, 0.0),
    ], f)
    l_arm_pitch = eval_pchip([
        (0, 42.0), (5, 56.0), (11, 62.0), (14, 42.0),         # STRAIGHT FORWARD-UP AIMING ARM toward the ball (front of bow!)
        (18, -58.0),                                          # EXPLOSIVE STRAIGHT-BACK COUNTER-FLING ON IMPACT!
        (22, 48.0), (27, 118.0), (32, 108.0),                 # HUGE CARTWHEEL WINDMILL REACHING STRAIGHT DOWN!
        (38, 82.0), (44, 68.0),
    ], f)
    l_arm_yaw = eval_pchip([
        (0, 6.0), (6, 12.0), (11, 16.0), (15, 6.0), (18, -34.0), (24, -18.0), (30, 14.0), (39, 6.0), (44, 0.0),
    ], f)
    l_arm_roll = eval_pchip([
        (0, 26.0), (6, 34.0), (11, 38.0), (15, 52.0),         # Clean open aiming arm (never hides head!)
        (18, 86.0), (23, 78.0), (29, 46.0), (37, 22.0), (44, 16.0),
    ], f)
    l_forearm_pitch = eval_pchip([
        (0, 28.0), (6, 16.0), (11, 14.0), (15, 22.0),         # Long heroic extended aiming line during bow-draw!
        (18, 4.0), (23, 6.0), (29, 10.0), (37, 22.0), (44, 28.0),
    ], f)
    l_forearm_roll = eval_pchip([
        (0, 0.0), (6, 12.0), (11, 16.0), (18, -22.0), (27, -14.0), (39, 0.0), (44, 0.0),
    ], f)
    l_hand_pitch = eval_pchip([
        (0, -12.0), (6, -24.0), (11, -30.0), (15, -18.0),     # Bladed expressive hand aiming out toward target!
        (18, -36.0), (23, -28.0), (29, 32.0), (38, 18.0), (44, 0.0),
    ], f)
    l_hand_roll = eval_pchip([
        (0, 0.0), (11, 16.0), (18, -18.0), (28, 16.0), (44, 0.0),
    ], f)

    # --- RIGHT ARM + SHOULDER + HAND (WIDE SWEPT-BACK EAGLE WING in bow-draw -> IMPACT FLING -> OVERHEAD WINDMILL!) ---
    r_sh_pitch = eval_pchip([
        (0, -4.0), (6, -14.0), (11, -18.0), (15, -8.0), (18, -12.0), (24, 22.0), (32, 12.0), (44, 6.0),
    ], f)
    r_sh_roll = eval_pchip([
        (0, -8.0), (6, -18.0), (11, -22.0), (15, -16.0), (18, -22.0), (25, -18.0), (34, -8.0), (44, 0.0),
    ], f)
    r_arm_pitch = eval_pchip([
        (0, -24.0), (5, -48.0), (11, -60.0), (14, -44.0),     # FLUNG WIDE BACK BEHIND CHEST like a drawn bow wing!
        (18, -44.0),                                          # Opposing wide wing at impact!
        (22, -96.0), (27, -42.0), (33, 38.0), (39, 64.0), (44, 62.0),  # HIGH OVERHEAD WINDMILL -> dive-brace!
    ], f)
    r_arm_yaw = eval_pchip([
        (0, 10.0), (6, 28.0), (11, 38.0), (15, 22.0), (18, 38.0), (24, 28.0), (31, -12.0), (39, -4.0), (44, 0.0),
    ], f)
    r_arm_roll = eval_pchip([
        (0, -34.0), (6, -66.0), (11, -78.0), (15, -76.0),     # Huge open wing span in orthographic view!
        (18, -84.0), (23, -86.0), (29, -58.0), (37, -24.0), (44, -14.0),
    ], f)
    r_forearm_pitch = eval_pchip([
        (0, 28.0), (6, 18.0), (11, 16.0), (15, 26.0),         # Long swept-back extension (zero cramped elbow!)
        (18, 18.0), (22, 8.0), (28, 16.0), (37, 26.0), (44, 26.0),
    ], f)
    r_forearm_roll = eval_pchip([
        (0, 0.0), (11, -18.0), (18, 22.0), (27, 14.0), (39, 0.0), (44, 0.0),
    ], f)
    r_hand_pitch = eval_pchip([
        (0, -12.0), (6, -24.0), (11, -32.0), (15, -24.0),     # Trailing open-wrist fan!
        (18, -34.0), (23, -30.0), (30, 24.0), (39, 16.0), (44, 0.0),
    ], f)
    r_hand_roll = eval_pchip([
        (0, 0.0), (11, -16.0), (18, 18.0), (28, -16.0), (44, 0.0),
    ], f)

    hips_y = eval_pchip([
        (0, 0.515), (6, 0.545), (11, 0.568), (18, 0.580), (23, 0.560), (28, 0.505),
        (35, 0.430), (41, 0.380), (44, 0.365),
    ], f)

    hips_x = eval_pchip([
        (0, 0.008), (11, -0.028), (18, 0.036), (23, 0.024), (31, 0.004), (44, -0.0012),
    ], f)

    hips_z = eval_pchip([
        (0, 0.0), (11, 0.024), (18, -0.028), (30, -0.010), (44, 0.0),
    ], f)

    root_fwd = eval_pchip([
        (0, 0.0), (7, 0.44), (11, 0.68), (18, 1.08), (25, 1.40), (34, 1.76), (44, 2.08),
    ], f)

    return {
        "hips_pitch": hips_pitch, "hips_roll": hips_roll, "hips_yaw": hips_yaw,
        "spine_pitch": spine_pitch, "spine_yaw": spine_yaw, "spine_roll": spine_roll,
        "head_pitch": head_pitch, "head_yaw": head_yaw,
        "r_hip_pitch": r_hip_pitch, "r_hip_roll": r_hip_roll, "r_knee_pitch": r_knee_pitch, "r_foot_pitch": r_foot_pitch,
        "l_hip_pitch": l_hip_pitch, "l_hip_roll": l_hip_roll, "l_knee_pitch": l_knee_pitch, "l_foot_pitch": l_foot_pitch,
        "l_sh_pitch": l_sh_pitch, "l_sh_roll": l_sh_roll,
        "r_sh_pitch": r_sh_pitch, "r_sh_roll": r_sh_roll,
        "l_arm_pitch": l_arm_pitch, "l_arm_yaw": l_arm_yaw, "l_arm_roll": l_arm_roll,
        "l_forearm_pitch": l_forearm_pitch, "l_forearm_roll": l_forearm_roll,
        "l_hand_pitch": l_hand_pitch, "l_hand_roll": l_hand_roll,
        "r_arm_pitch": r_arm_pitch, "r_arm_yaw": r_arm_yaw, "r_arm_roll": r_arm_roll,
        "r_forearm_pitch": r_forearm_pitch, "r_forearm_roll": r_forearm_roll,
        "r_hand_pitch": r_hand_pitch, "r_hand_roll": r_hand_roll,
        "hips_x": hips_x, "hips_y": hips_y, "hips_z": hips_z,
        "root_fwd": root_fwd,
    }


def sample_grounded_tornado_channels(f):
    """
    Biomechanically realistic + orthographically readable athletic curves at frame f in [0..67] (60fps, 1.117s)
    for the GROUNDED EVOLVED-SPRINT CCW TORNADO KICK (authored on `build_symmetric_athletic_base` where
    0 deg = truly straight leg/arm and every joint respects natural human anatomical limits!):

      - Phase 1 (f00..f10): Sprint entry -> RIGHT-foot check-step plant (RFoot grounded f02..f10) with athletic
                            forward lean (-16/-14 deg, NEVER faceplant!), initiating smooth CCW turn (0 -> +95 deg)
                            while Left leg swings cleanly forward around the outside to plant.
      - Phase 2 (f10..f21): LEFT-foot pivot plant (LFoot solidly grounded f10..f28) -> coiled athletic spring crouch
                            (L knee 68 deg, hipY ~0.82m) turning back to target (+95 -> +256 deg) while spotting
                            target cleanly over left shoulder (human cervical yaw <= 42 deg) and sweeping Right leg
                            upward into a crisp driving knee. Arms counter-rotate at chest/shoulder height!
      - Phase 3 (f21..f28): Explosive single-leg tornado takeoff off planted Left foot (L knee extends 68 -> 12 deg,
                            toe-off -36 deg) while Right knee drives high (+82 deg, natural 92 deg bend) and both arms
                            pump up into a wide athletic V-guard completely clear of the head/face!
      - Phase 4 (f28..f40): Smooth airborne hip lay-out & realistic chamber (R knee <= 106 deg, NEVER clipping thigh!)
                            -> smooth 4-frame whip extension into dead-center forward horizontal volley impact at f40
                            (+454 deg CCW, R knee truly straight ~8 deg, proud athletic arch, BOTH arms flung wide!).
      - Phase 5 (f40..f55): Unbroken CCW rotational leg sweep + athletic nose-down aerial twist (hips -42 deg, spine -20 deg)
                            with wide spotting/balance arms (ZERO fist-in-chin/chest clipping!).
      - Phase 6 (f55..f67): Smooth 65-bone slerp into authentic roll.json f4.5 dive-brace (+720 deg == 0 deg, <0.1 deg seam).
    """
    # --- PELVIS ORIENTATION ---
    hips_pitch = eval_pchip([
        (0, -14.0), (5, -18.0), (10, -21.0), (16, -22.0), (21, -14.0),   # Athletic sprint-to-pivot lean (no frog crawl!)
        (25, 0.0), (28, 8.0), (33, 6.0), (37, 12.0), (40, 16.0),         # Proud takeoff rise -> heroic volley arch!
        (44, -14.0), (48, -40.0), (52, -44.0),                           # Athletic aerial twist-dive (never upside-down!)
        (58, -36.0), (67, -32.0),
    ], f)

    hips_roll = eval_pchip([
        (0, 2.0), (6, 10.0), (13, 14.0), (20, 10.0), (24, 2.0),          # Natural athletic inward lean into CCW pivot
        (28, -8.0), (33, -40.0), (37, -64.0), (40, -72.0),               # Clean horizontal volley lay-out
        (44, -76.0), (48, -54.0), (52, -26.0),
        (58, -8.0), (67, 0.0),
    ], f)

    # Smooth monotonic CCW (+yaw) spin with natural human pivot pacing (max ~15 deg/frame, dead-center impact @ +446 deg!)
    hips_yaw = eval_pchip([
        (0, 0.0), (5, 42.0), (10, 95.0), (16, 178.0), (21, 256.0),       # Right-step check -> Left-foot CCW pivot
        (25, 312.0), (28, 350.0), (32, 388.0), (36, 420.0), (38, 435.0), (40, 446.0),  # Launch -> dead-center impact!
        (43, 492.0), (46, 550.0), (49, 614.0), (53, 668.0),              # Continuous unbroken CCW follow-through!
        (58, 704.0), (63, 716.0), (67, 720.0),                           # Exact +720 deg == 0 deg into roll.json f4.5!
    ], f)

    # --- SPINE & HEAD (Human lumbar/thoracic & cervical ranges!) ---
    spine_pitch = eval_pchip([
        (0, -14.0), (6, -16.0), (13, -18.0), (19, -14.0), (24, 2.0),     # Athletic forward coil, readable & human
        (28, 12.0), (34, 10.0), (38, 20.0), (40, 24.0),                  # Proud athletic chest-open arch at impact!
        (44, -4.0), (49, -22.0), (55, -22.0), (67, -18.0),               # Smooth tuck toward dive-brace
    ], f)

    spine_yaw = eval_pchip([
        (0, 8.0), (6, 22.0), (13, 34.0), (18, 38.0), (24, 26.0),         # Natural torso CCW lead spotting over shoulder
        (28, 16.0), (34, 4.0), (38, -16.0), (40, -22.0),                 # Counter-twists open on impact
        (44, 14.0), (49, 26.0), (56, 10.0), (67, 0.0),
    ], f)

    spine_roll = eval_pchip([
        (0, 0.0), (12, -10.0), (22, 2.0), (33, 14.0),
        (40, 22.0), (45, 16.0), (51, 8.0), (58, 2.0), (67, 0.0),
    ], f)

    head_pitch = eval_pchip([
        (0, 14.0), (10, 18.0), (18, 16.0), (24, 6.0), (28, -4.0),        # Eyes stay level looking toward target!
        (35, -8.0), (40, -10.0),
        (45, 12.0), (51, 22.0), (59, 16.0), (67, 14.0),
    ], f)

    head_yaw = eval_pchip([
        (0, 6.0), (8, 32.0), (16, 42.0), (22, 30.0), (28, 10.0),         # Realistic over-shoulder spotting (<=42 deg!)
        (34, -18.0), (38, -36.0), (40, -42.0),                           # Eyes locked squarely on ball at impact!
        (45, -12.0), (51, 12.0), (59, 4.0), (67, 0.0),
    ], f)

    # --- RIGHT LEG (Check-plant f00..f10 -> clean high driving knee f13..f28 [always above L!] -> smooth whip -> STRAIGHT volley!) ---
    r_hip_pitch = eval_pchip([
        (0, 40.0), (5, 28.0), (10, 14.0), (13, -10.0),                   # Solid check-step plant -> clean lift-off as L plants
        (16, 20.0), (19, 52.0), (23, 76.0), (28, 86.0),                  # Unbroken upward tornado knee drive (NEVER dips below L!)
        (32, 32.0), (35, -24.0), (37, -14.0),                            # Smooth hip chamber out to right-side
        (39, 1.0), (40, 6.0),                                            # Dead-center forward volley impact!
        (43, 42.0), (46, 56.0), (49, 38.0),                              # Continuous unbroken CCW leg sweep!
        (53, 8.0), (59, 14.0), (67, 18.0),
    ], f)

    r_hip_roll = eval_pchip([
        (0, -2.0), (10, -8.0), (18, -12.0), (24, -14.0), (28, -18.0),
        (33, -26.0), (36, -38.0), (39, -54.0), (40, -58.0),              # Clean hip abduction into horizontal volley
        (43, -56.0), (46, -46.0), (50, -24.0),
        (55, -8.0), (61, -2.0), (67, 0.0),
    ], f)

    # True anatomical knee angles on symmetric base (0 = ~7 deg straight, -95 = ~102 deg athletic bend; max step <= 32 deg/f!)
    r_knee_pitch = eval_pchip([
        (0, -38.0), (5, -42.0), (10, -52.0), (14, -76.0),                # Smooth check-step cushion -> crisp knee-lift flex
        (19, -92.0), (24, -96.0), (28, -96.0),                           # Clean driving knee (always high clear of floor!)
        (33, -102.0), (35, -102.0), (36, -84.0), (37, -56.0), (38, -26.0),  # Smooth 5-frame whip unfold (zero snap!)
        (39, -6.0), (40, -2.0), (43, -2.0), (46, -8.0), (49, -20.0),     # TRULY STRAIGHT EXTENDED KICKING LEG (~9 deg!)
        (53, -44.0), (59, -62.0), (67, -64.0),
    ], f)

    r_foot_pitch = eval_pchip([
        (0, -6.0), (5, 10.0), (10, 14.0), (16, -22.0), (24, -26.0), (28, -30.0),
        (35, -36.0), (39, -46.0), (40, -48.0), (44, -44.0), (49, -30.0),
        (55, -16.0), (61, -10.0), (67, -8.0),
    ], f)

    # --- LEFT LEG (Swings cleanly around f00..f10 -> SOLID CONTINUOUS PIVOT PLANT f10..f28 -> explosive push-off -> split!) ---
    l_hip_pitch = eval_pchip([
        (0, -26.0), (5, 14.0), (10, 38.0), (16, 48.0), (21, 38.0),       # Smooth step-through -> solid spring-crouch plant
        (25, 4.0), (28, -22.0),                                          # POWERFUL FULL-EXTENSION PUSH-OFF!
        (32, 34.0), (36, 18.0), (39, -12.0), (40, -18.0),                # Athletic airborne counterbalance tuck -> split
        (44, -26.0), (49, -16.0), (54, 18.0), (60, 38.0), (67, 42.0),
    ], f)

    l_hip_roll = eval_pchip([
        (0, 2.0), (10, 8.0), (18, 10.0), (24, 6.0), (28, 4.0),
        (34, 24.0), (39, 46.0), (40, 50.0), (44, 38.0), (49, 20.0), (56, 8.0), (67, 4.0),
    ], f)

    l_knee_pitch = eval_pchip([
        (0, -58.0), (5, -50.0), (10, -46.0), (16, -68.0), (21, -60.0),   # Smooth continuous cushion into spring crouch
        (25, -28.0), (28, -6.0),                                         # Clean straight leg push-off at takeoff!
        (32, -68.0), (36, -54.0), (39, -24.0), (40, -22.0),
        (45, -44.0), (50, -60.0), (57, -64.0), (67, -64.0),
    ], f)

    l_foot_pitch = eval_pchip([
        (0, -18.0), (5, -4.0), (10, 12.0), (17, 18.0), (22, 10.0),
        (28, -36.0),                                                     # Crisp explosive toe-off!
        (34, -24.0), (40, -38.0), (45, -28.0), (53, -14.0), (67, -8.0),
    ], f)

    # --- LEFT ARM + SHOULDER + HAND (Authentic asymmetric martial-arts torque: pulls back-low at ribs during launch,
    #     tucks tight during aerial spin chamber, then FLINGS WIDE STRAIGHT OUT at impact -> wide floor spot!) ---
    l_sh_pitch = eval_pchip([
        (0, -4.0), (10, -8.0), (19, -6.0), (28, 2.0), (35, 8.0), (40, -10.0), (47, 14.0), (56, 10.0), (67, 6.0),
    ], f)
    l_sh_roll = eval_pchip([
        (0, 4.0), (10, 12.0), (19, 10.0), (28, 10.0), (35, 8.0), (40, 18.0), (48, 12.0), (58, 6.0), (67, 0.0),
    ], f)
    l_arm_pitch = eval_pchip([
        (0, -32.0), (8, -36.0), (16, -24.0), (22, -10.0), (28, 14.0),    # Asymmetric martial-arts counter-pull at rib/guard height!
        (33, 28.0), (36, 8.0), (40, -46.0),                              # Tight spin-tuck -> CLEAN WIDE COUNTER-FLING ON IMPACT!
        (44, 10.0), (48, 62.0), (53, 76.0),                              # Wide athletic spotting arm toward landing (NO chin clip!)
        (60, 68.0), (67, 62.0),
    ], f)
    l_arm_yaw = eval_pchip([
        (0, -4.0), (10, -18.0), (19, 10.0), (28, 20.0),
        (35, 24.0), (40, -24.0), (46, -14.0), (53, 10.0), (67, 0.0),
    ], f)
    l_arm_roll = eval_pchip([
        (0, 16.0), (10, 44.0), (18, 48.0), (24, 42.0), (28, 38.0),       # Compact athletic guard (no "hands up!" silhouette!)
        (35, 34.0), (40, 74.0), (45, 66.0), (51, 44.0), (59, 24.0), (67, 16.0),
    ], f)
    l_forearm_pitch = eval_pchip([
        (0, 68.0), (10, 52.0), (18, 66.0), (24, 82.0), (28, 86.0),       # Fierce bent martial-arts guard elbow powering CCW spin!
        (35, 84.0), (40, 14.0), (45, 20.0), (51, 28.0), (59, 32.0), (67, 30.0),
    ], f)
    l_forearm_roll = eval_pchip([
        (0, 0.0), (12, -12.0), (28, 12.0), (35, 16.0), (40, -14.0), (49, -10.0), (67, 0.0),
    ], f)
    l_hand_pitch = eval_pchip([
        (0, -6.0), (10, -16.0), (20, 10.0), (28, 8.0),
        (35, 14.0), (40, -22.0), (45, -16.0), (52, 18.0), (60, 10.0), (67, 0.0),
    ], f)
    l_hand_roll = eval_pchip([
        (0, 0.0), (12, -10.0), (28, 10.0), (40, -12.0), (50, 10.0), (67, 0.0),
    ], f)

    # --- RIGHT ARM + SHOULDER + HAND (Leads CCW torque whip UP-AND-ACROSS at cheek/chest height during launch ->
    #     tight spin chamber -> CLEAN WIDE OPPOSING FLING at impact -> athletic balance windmill!) ---
    r_sh_pitch = eval_pchip([
        (0, 4.0), (10, 12.0), (19, 14.0), (28, 16.0), (35, 10.0), (40, -10.0), (47, 12.0), (56, 8.0), (67, 6.0),
    ], f)
    r_sh_roll = eval_pchip([
        (0, -4.0), (10, -12.0), (19, -10.0), (28, -14.0), (35, -8.0), (40, -18.0), (48, -14.0), (58, -6.0), (67, 0.0),
    ], f)
    r_arm_pitch = eval_pchip([
        (0, 44.0), (9, 58.0), (18, 46.0), (23, 62.0), (28, 68.0),        # Asymmetric lead guard arm driving CCW lift & spin!
        (33, 44.0), (36, 26.0), (40, -42.0),                             # Tight spin-tuck -> CLEAN WIDE COUNTER-FLING ON IMPACT!
        (44, -74.0), (49, -26.0), (55, 34.0), (61, 56.0), (67, 58.0),    # Natural balance arc into dive-brace
    ], f)
    r_arm_yaw = eval_pchip([
        (0, 4.0), (10, -24.0), (19, -24.0), (28, -22.0),
        (35, -28.0), (40, 26.0), (46, 20.0), (53, -8.0), (67, 0.0),
    ], f)
    r_arm_roll = eval_pchip([
        (0, -16.0), (10, -36.0), (18, -40.0), (24, -38.0), (28, -36.0),  # Athletic martial-arts lead guard (clear of head/face!)
        (35, -34.0), (40, -76.0), (45, -72.0), (51, -48.0), (59, -24.0), (67, -14.0),
    ], f)
    r_forearm_pitch = eval_pchip([
        (0, 74.0), (10, 62.0), (18, 72.0), (24, 76.0), (28, 72.0),       # Strong bent lead guard arm powering spin!
        (35, 84.0), (40, 20.0), (44, 16.0), (50, 24.0), (59, 32.0), (67, 30.0),
    ], f)
    r_forearm_roll = eval_pchip([
        (0, 0.0), (12, 12.0), (28, -12.0), (35, -16.0), (40, 14.0), (49, 10.0), (67, 0.0),
    ], f)
    r_hand_pitch = eval_pchip([
        (0, -6.0), (10, 14.0), (20, 16.0), (28, 10.0),
        (35, 14.0), (40, -22.0), (45, -18.0), (52, 16.0), (61, 10.0), (67, 0.0),
    ], f)
    r_hand_roll = eval_pchip([
        (0, 0.0), (12, 10.0), (28, -10.0), (40, 12.0), (50, -10.0), (67, 0.0),
    ], f)

    # Smooth natural pelvis height arc matching takeoff height (~1.29m) so hipY NEVER dips right after launch!
    hips_y = eval_pchip([
        (0, 0.510), (10, 0.480), (17, 0.440), (23, 0.525), (28, 0.600),
        (34, 0.608), (40, 0.610), (45, 0.580), (50, 0.520),
        (56, 0.455), (62, 0.410), (67, 0.385),
    ], f)

    hips_x = eval_pchip([
        (0, 0.008), (15, 0.006), (28, 0.010), (36, -0.028),
        (40, 0.028), (45, 0.018), (53, 0.004), (67, -0.0012),
    ], f)

    hips_z = eval_pchip([
        (0, 0.0), (15, 0.014), (28, 0.0), (36, -0.020), (40, -0.024), (52, -0.008), (67, 0.0),
    ], f)

    # Smooth sprint deceleration across the 0.467s grounded pivot -> explosive aerial carry!
    root_fwd = eval_pchip([
        (0, 0.0), (9, 0.56), (18, 1.02), (28, 1.44),
        (34, 1.84), (40, 2.26), (46, 2.56), (54, 2.90), (67, 3.42),
    ], f)

    return {
        "hips_pitch": hips_pitch, "hips_roll": hips_roll, "hips_yaw": hips_yaw,
        "spine_pitch": spine_pitch, "spine_yaw": spine_yaw, "spine_roll": spine_roll,
        "head_pitch": head_pitch, "head_yaw": head_yaw,
        "r_hip_pitch": r_hip_pitch, "r_hip_roll": r_hip_roll, "r_knee_pitch": r_knee_pitch, "r_foot_pitch": r_foot_pitch,
        "l_hip_pitch": l_hip_pitch, "l_hip_roll": l_hip_roll, "l_knee_pitch": l_knee_pitch, "l_foot_pitch": l_foot_pitch,
        "l_sh_pitch": l_sh_pitch, "l_sh_roll": l_sh_roll,
        "r_sh_pitch": r_sh_pitch, "r_sh_roll": r_sh_roll,
        "l_arm_pitch": l_arm_pitch, "l_arm_yaw": l_arm_yaw, "l_arm_roll": l_arm_roll,
        "l_forearm_pitch": l_forearm_pitch, "l_forearm_roll": l_forearm_roll,
        "l_hand_pitch": l_hand_pitch, "l_hand_roll": l_hand_roll,
        "r_arm_pitch": r_arm_pitch, "r_arm_yaw": r_arm_yaw, "r_arm_roll": r_arm_roll,
        "r_forearm_pitch": r_forearm_pitch, "r_forearm_roll": r_forearm_roll,
        "r_hand_pitch": r_hand_pitch, "r_hand_roll": r_hand_roll,
        "hips_x": hips_x, "hips_y": hips_y, "hips_z": hips_z,
        "root_fwd": root_fwd,
    }


def sample_grounded_tornado_alt_channels(f):
    """
    Previous dramatic low tiger-crouch Grounded Tornado Kick variant (exact same 68 frames / 1.117s /
    beats pivot=f10, takeoff=f28, contact=f40, followThrough=f48, land=f60, exported alongside the
    refined realistic variant for 50/50 random variation on Grounded Evolved Sprint Key.K!).
    """
    hips_pitch = eval_pchip([
        (0, -28.0), (8, -44.0), (16, -42.0), (22, -24.0),
        (28, 14.0), (33, 6.0), (37, 14.0), (40, 20.0),
        (44, -28.0), (48, -68.0), (52, -58.0),
        (58, -42.0), (67, -34.0),
    ], f)

    hips_roll = eval_pchip([
        (0, 0.0), (9, 18.0), (18, 20.0), (24, 8.0),
        (28, -8.0), (33, -38.0), (37, -66.0), (40, -76.0),
        (44, -86.0), (48, -64.0), (52, -30.0),
        (58, -10.0), (67, 0.0),
    ], f)

    hips_yaw = eval_pchip([
        (0, 0.0), (6, 62.0), (12, 142.0), (18, 228.0), (23, 294.0),
        (28, 352.0), (32, 394.0), (36, 426.0), (39, 444.0), (40, 454.0),
        (43, 502.0), (46, 560.0), (49, 626.0), (53, 678.0),
        (58, 710.0), (63, 718.0), (67, 720.0),
    ], f)

    spine_pitch = eval_pchip([
        (0, -22.0), (9, -40.0), (18, -38.0), (23, -16.0),
        (28, 20.0), (34, 12.0), (38, 26.0), (40, 32.0),
        (44, -14.0), (49, -36.0), (56, -30.0), (67, -22.0),
    ], f)

    spine_yaw = eval_pchip([
        (0, 10.0), (9, 42.0), (18, 52.0), (25, 36.0),
        (32, 18.0), (39, -22.0), (40, -28.0),
        (44, 24.0), (49, 36.0), (56, 12.0), (67, 0.0),
    ], f)

    spine_roll = eval_pchip([
        (0, 0.0), (12, -16.0), (22, 4.0), (34, 18.0),
        (40, 30.0), (45, 22.0), (51, 10.0), (58, 2.0), (67, 0.0),
    ], f)

    head_pitch = eval_pchip([
        (0, 22.0), (10, 30.0), (20, 18.0), (28, -8.0),
        (36, -8.0), (40, -14.0),
        (45, 20.0), (51, 34.0), (60, 20.0), (67, 16.0),
    ], f)

    head_yaw = eval_pchip([
        (0, 8.0), (9, 48.0), (18, 60.0), (25, 26.0),
        (34, -22.0), (39, -52.0), (40, -56.0),
        (45, -14.0), (51, 16.0), (59, 6.0), (67, 0.0),
    ], f)

    r_hip_pitch = eval_pchip([
        (0, 56.0), (8, 40.0), (14, -24.0),
        (22, 84.0), (28, 96.0),
        (32, 26.0), (35, -44.0), (37, -36.0),
        (39, -4.0), (40, 6.0),
        (43, 40.0), (46, 56.0), (49, 36.0),
        (53, -8.0), (59, 8.0), (67, 18.0),
    ], f)

    r_hip_roll = eval_pchip([
        (0, -2.0), (12, -10.0), (21, -16.0), (28, -18.0),
        (35, -28.0), (39, -52.0), (40, -56.0),
        (43, -56.0), (46, -48.0), (50, -24.0),
        (55, -8.0), (61, -2.0), (67, 0.0),
    ], f)

    r_knee_pitch = eval_pchip([
        (0, -52.0), (8, -60.0), (14, -72.0),
        (22, -120.0), (28, -122.0),
        (35, -130.0), (37, -120.0),
        (39, -1.0), (40, 0.0), (43, 0.0), (46, -3.0), (49, -10.0),
        (53, -38.0), (59, -60.0), (67, -64.0),
    ], f)

    r_foot_pitch = eval_pchip([
        (0, -8.0), (10, 8.0), (22, -28.0), (28, -32.0),
        (36, -40.0), (39, -52.0), (40, -56.0), (44, -50.0), (49, -34.0),
        (55, -16.0), (61, -10.0), (67, -8.0),
    ], f)

    l_hip_pitch = eval_pchip([
        (0, -38.0), (8, 32.0), (16, 62.0), (22, 46.0),
        (28, -34.0),
        (32, 52.0), (36, 22.0), (39, -14.0), (40, -18.0),
        (44, -30.0), (49, -20.0), (54, 20.0), (60, 42.0), (67, 46.0),
    ], f)

    l_hip_roll = eval_pchip([
        (0, 2.0), (12, 10.0), (21, 12.0), (28, 6.0),
        (35, 34.0), (39, 56.0), (40, 60.0), (44, 44.0), (49, 22.0), (56, 8.0), (67, 4.0),
    ], f)

    l_knee_pitch = eval_pchip([
        (0, -60.0), (8, -58.0), (16, -92.0), (22, -82.0),
        (28, -4.0),
        (32, -84.0), (36, -68.0), (39, -24.0), (40, -20.0),
        (45, -50.0), (50, -66.0), (57, -64.0), (67, -64.0),
    ], f)

    l_foot_pitch = eval_pchip([
        (0, -16.0), (9, 8.0), (18, 24.0), (23, 10.0),
        (28, -46.0),
        (34, -26.0), (40, -44.0), (45, -32.0), (53, -14.0), (67, -8.0),
    ], f)

    l_sh_pitch = eval_pchip([
        (0, 4.0), (12, -14.0), (21, 18.0), (28, 24.0), (36, 12.0), (40, -14.0), (47, 20.0), (55, 14.0), (67, 6.0),
    ], f)
    l_sh_roll = eval_pchip([
        (0, 4.0), (12, 22.0), (22, 16.0), (28, 20.0), (36, 8.0), (40, 22.0), (48, 18.0), (58, 6.0), (67, 0.0),
    ], f)
    l_arm_pitch = eval_pchip([
        (0, -46.0), (9, -74.0), (18, -32.0),
        (23, 92.0), (28, 128.0),
        (33, 56.0), (36, -12.0), (40, -58.0),
        (44, 48.0), (48, 118.0), (53, 108.0),
        (60, 82.0), (67, 68.0),
    ], f)
    l_arm_yaw = eval_pchip([
        (0, -8.0), (10, -42.0), (20, 32.0), (28, 18.0),
        (35, 42.0), (40, -34.0), (46, -18.0), (52, 14.0), (67, 0.0),
    ], f)
    l_arm_roll = eval_pchip([
        (0, 24.0), (10, 78.0), (19, 72.0), (28, 34.0),
        (35, 28.0), (40, 86.0), (45, 78.0), (51, 46.0), (59, 22.0), (67, 16.0),
    ], f)
    l_forearm_pitch = eval_pchip([
        (0, 62.0), (10, 12.0), (19, 44.0), (28, 22.0),
        (36, 92.0), (40, 4.0), (45, 6.0), (51, 10.0), (59, 22.0), (67, 28.0),
    ], f)
    l_forearm_roll = eval_pchip([
        (0, 0.0), (12, -18.0), (28, 18.0), (36, 24.0), (40, -22.0), (49, -14.0), (67, 0.0),
    ], f)
    l_hand_pitch = eval_pchip([
        (0, -10.0), (10, -32.0), (20, 26.0), (28, -36.0),
        (36, 28.0), (40, -36.0), (45, -28.0), (51, 32.0), (60, 18.0), (67, 0.0),
    ], f)
    l_hand_roll = eval_pchip([
        (0, 0.0), (12, -18.0), (28, 16.0), (40, -18.0), (50, 16.0), (67, 0.0),
    ], f)

    r_sh_pitch = eval_pchip([
        (0, 4.0), (12, 18.0), (21, 20.0), (28, 24.0), (36, 14.0), (40, -12.0), (47, 22.0), (56, 12.0), (67, 6.0),
    ], f)
    r_sh_roll = eval_pchip([
        (0, -4.0), (12, -20.0), (22, -16.0), (28, -20.0), (36, -8.0), (40, -22.0), (48, -18.0), (58, -6.0), (67, 0.0),
    ], f)
    r_arm_pitch = eval_pchip([
        (0, 56.0), (10, 92.0), (19, 36.0),
        (24, 114.0), (28, 132.0),
        (33, 52.0), (36, 54.0), (40, -44.0),
        (44, -96.0), (49, -42.0), (55, 38.0), (61, 64.0), (67, 62.0),
    ], f)
    r_arm_yaw = eval_pchip([
        (0, 8.0), (10, -46.0), (20, -34.0), (28, -16.0),
        (36, -46.0), (40, 38.0), (46, 28.0), (53, -12.0), (67, 0.0),
    ], f)
    r_arm_roll = eval_pchip([
        (0, -22.0), (10, -64.0), (19, -68.0), (28, -32.0),
        (36, -24.0), (40, -84.0), (45, -86.0), (51, -58.0), (59, -24.0), (67, -14.0),
    ], f)
    r_forearm_pitch = eval_pchip([
        (0, 72.0), (10, 28.0), (19, 72.0), (28, 20.0),
        (36, 106.0), (40, 18.0), (44, 8.0), (50, 16.0), (59, 26.0), (67, 26.0),
    ], f)
    r_forearm_roll = eval_pchip([
        (0, 0.0), (12, 18.0), (28, -18.0), (36, -24.0), (40, 22.0), (49, 14.0), (67, 0.0),
    ], f)
    r_hand_pitch = eval_pchip([
        (0, -10.0), (10, 26.0), (20, 30.0), (28, -36.0),
        (36, 30.0), (40, -34.0), (45, -30.0), (52, 24.0), (61, 16.0), (67, 0.0),
    ], f)
    r_hand_roll = eval_pchip([
        (0, 0.0), (12, 18.0), (28, -16.0), (40, 18.0), (50, -16.0), (67, 0.0),
    ], f)

    hips_y = eval_pchip([
        (0, 0.440), (9, 0.385), (18, 0.375), (24, 0.455), (28, 0.528),
        (34, 0.560), (40, 0.580), (45, 0.560), (50, 0.510),
        (57, 0.430), (63, 0.380), (67, 0.365),
    ], f)

    hips_x = eval_pchip([
        (0, 0.008), (15, 0.006), (28, 0.012), (36, -0.036),
        (40, 0.036), (45, 0.024), (53, 0.004), (67, -0.0012),
    ], f)

    hips_z = eval_pchip([
        (0, 0.0), (15, 0.016), (28, 0.0), (36, -0.024), (40, -0.028), (52, -0.010), (67, 0.0),
    ], f)

    root_fwd = eval_pchip([
        (0, 0.0), (9, 0.56), (18, 1.02), (28, 1.44),
        (34, 1.84), (40, 2.26), (46, 2.56), (54, 2.90), (67, 3.42),
    ], f)

    return {
        "hips_pitch": hips_pitch, "hips_roll": hips_roll, "hips_yaw": hips_yaw,
        "spine_pitch": spine_pitch, "spine_yaw": spine_yaw, "spine_roll": spine_roll,
        "head_pitch": head_pitch, "head_yaw": head_yaw,
        "r_hip_pitch": r_hip_pitch, "r_hip_roll": r_hip_roll, "r_knee_pitch": r_knee_pitch, "r_foot_pitch": r_foot_pitch,
        "l_hip_pitch": l_hip_pitch, "l_hip_roll": l_hip_roll, "l_knee_pitch": l_knee_pitch, "l_foot_pitch": l_foot_pitch,
        "l_sh_pitch": l_sh_pitch, "l_sh_roll": l_sh_roll,
        "r_sh_pitch": r_sh_pitch, "r_sh_roll": r_sh_roll,
        "l_arm_pitch": l_arm_pitch, "l_arm_yaw": l_arm_yaw, "l_arm_roll": l_arm_roll,
        "l_forearm_pitch": l_forearm_pitch, "l_forearm_roll": l_forearm_roll,
        "l_hand_pitch": l_hand_pitch, "l_hand_roll": l_hand_roll,
        "r_arm_pitch": r_arm_pitch, "r_arm_yaw": r_arm_yaw, "r_arm_roll": r_arm_roll,
        "r_forearm_pitch": r_forearm_pitch, "r_forearm_roll": r_forearm_roll,
        "r_hand_pitch": r_hand_pitch, "r_hand_roll": r_hand_roll,
        "hips_x": hips_x, "hips_y": hips_y, "hips_z": hips_z,
        "root_fwd": root_fwd,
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


def apply_pose_to_niko(arm, local_q, hips_pos_gltf, root_world_bl, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl):
    arm_rot_w = arm.matrix_world.to_quaternion().normalized()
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
    dh_bl = gltf_vec_to_bl(dh_gltf) + root_world_bl
    hips_local_delta = arm.matrix_world.to_3x3().inverted() @ dh_bl
    rest_m = arm.data.bones[deform_map["Hips"]].matrix_local.to_3x3()
    hips_pb.location = rest_m.inverted() @ hips_local_delta


def generate_flip_kick(
    out_path=OUT_JSON,
    clip_name="runningFlipKick",
    channel_fn=sample_flip_kick_channels,
    use_symmetric_base=True,
    tail_blend_start=32.0,
):
    """
    Exports a 45-frame (0.7333s @ 60fps) Mid-Air Evolved-Sprint Tornado Kick clip:
      - Primary variant (`running-flip-kick.json`): refined realistic human biomechanics on symmetric base.
      - Alternate variant (`running-flip-kick-alt.json`): previous dramatic aerial bow-draw variant.
    Both share exact duration, frame beats (takeoff=f4, flipApex=f11, contact=f18, followThrough=f27, land=f39),
    root forward curve, and 0.056-deg bone seam into flip-kick-recovery.json!
    """
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    idle_q0, idle_hips0 = load_clip_pose(SRC_IDLE_JSON, 0)
    roll_frames_q, roll_frames_hips = load_clip_all_frames(SRC_ROLL_JSON)
    entry_roll_q, entry_roll_hp = sample_clip_at_float(roll_frames_q, roll_frames_hips, ROLL_ENTRY_FRAME, order)
    base_local = (
        build_symmetric_athletic_base(idle_q0, rest_local, rest_world, order, parents)
        if use_symmetric_base
        else build_neutral_standing_base(idle_q0, rest_local, order)
    )

    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()

    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []
    root_track = []
    up_curve = []

    min_hip_y = 0.360
    max_hip_y = 0.590
    contact_foot_world_bl = None
    min_grounded_foot_z = 999.0

    # Blend the post-spin recovery tail smoothly into Niko's authentic falling-recovery /
    # parkour dive-brace pose (roll.json f4.5) so f44 is 100% anatomically natural AND 0.056-deg matched to recovery f00!
    TAIL_BLEND_START = tail_blend_start
    TAIL_BLEND_END = float(LAST_FRAME)

    for i in range(NUM_SAMPLES):
        ch = channel_fn(float(i))

        # Whole-body continuous flip + oblique corkscrew quaternion applied at Hips
        hips_world_delta = make_euler_gltf(
            pitch_deg=ch["hips_pitch"],
            yaw_deg=ch["hips_yaw"],
            roll_deg=ch["hips_roll"],
        )

        deltas = build_channel_deltas(ch)

        q_local = build_pose_from_deltas(base_local, rest_world, order, parents, deltas, hips_world_delta)
        hp = Vector((ch["hips_x"], ch["hips_y"], ch["hips_z"]))

        tail_w = smoothstep(TAIL_BLEND_START, TAIL_BLEND_END, float(i))
        if tail_w > 0.0:
            for name in order:
                qa = q_local[name]
                qb = entry_roll_q[name]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[name] = qa.slerp(qb, tail_w).normalized()
            hp = hp.lerp(entry_roll_hp, tail_w)

        # Evaluate on Niko's exact FBX armature to enforce ground clearance on recovery frames
        # and measure exact foot-to-ball contact position at CONTACT_FRAME!
        apply_pose_to_niko(arm, q_local, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()

        M = arm.matrix_world
        foot_zs = []
        for fn in ("LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase"):
            pb = arm.pose.bones[deform_map[fn]]
            foot_zs.append((M @ pb.head).z)
            foot_zs.append((M @ pb.tail).z)
        low_z = min(foot_zs)

        # Refined variant: continuously enforce floor clearance (Z >= 0.015m) across ALL frames (ZERO pop at f39!).
        # Alt variant: preserve original f39..f44 landing clearance verbatim.
        if use_symmetric_base or i >= LAND_FRAME:
            if low_z < 0.015:
                lift_model = (0.015 - low_z) / scale_factor
                hp.y += lift_model
                apply_pose_to_niko(arm, q_local, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
                deps.update()
                low_z = 0.015
            if i >= LAND_FRAME:
                min_grounded_foot_z = min(min_grounded_foot_z, low_z)

        if i in (0, 5, 11, 14, 16, 18, 21, 24, 28, 34):
            r_foot_pb = arm.pose.bones[deform_map["RightFoot"]]
            r_toe_pb = arm.pose.bones[deform_map["RightToeBase"]]
            p_bl = ((M @ r_foot_pb.head) + (M @ r_toe_pb.head)) * 0.5
            print(f"  FOOT_ARC[{clip_name}] f{i:02d} (Unity X=right,Y=up,Z=fwd): ({-p_bl.x:+.3f}, {p_bl.z:+.3f}, {-p_bl.y:+.3f})")

        if i == CONTACT_FRAME:
            r_foot_pb = arm.pose.bones[deform_map["RightFoot"]]
            r_toe_pb = arm.pose.bones[deform_map["RightToeBase"]]
            contact_foot_world_bl = ((M @ r_foot_pb.head) + (M @ r_toe_pb.head)) * 0.5

        for name in order:
            qn = q_local[name]
            if bone_tracks_q[name] and bone_tracks_q[name][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[name].append(qn)

        hips_pos_track.append(hp)
        root_track.extend([round(ch["root_fwd"], 5), 0.0])
        up_norm = clamp((hp.y - min_hip_y) / max(1e-4, max_hip_y - min_hip_y), 0.0, 1.0)
        up_curve.append(round(up_norm, 4))

    # Convert contact foot position from Blender (-Y fwd, +Z up, -X right) to Unity LH (+Z fwd, +Y up, +X right)
    contact_unity = [
        round(-contact_foot_world_bl.x, 4),
        round(contact_foot_world_bl.z, 4),
        round(-contact_foot_world_bl.y, 4),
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
        "name": clip_name,
        "duration": round(DURATION, 4),
        "fps": FPS,
        "lastFrame": LAST_FRAME,
        "takeoffFrame": TAKEOFF_FRAME,
        "flipApexFrame": FLIP_APEX_FRAME,
        "contactFrame": CONTACT_FRAME,
        "followThroughFrame": FOLLOW_THROUGH_FRAME,
        "landFrame": LAND_FRAME,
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

    print(f"EXPORTED {out_path} ({os.path.getsize(out_path)} bytes, dur={DURATION:.2f}s, frames={NUM_SAMPLES})")
    print(f"  takeoff=f{TAKEOFF_FRAME} flipApex=f{FLIP_APEX_FRAME} contact=f{CONTACT_FRAME} followThrough=f{FOLLOW_THROUGH_FRAME} land=f{LAND_FRAME}")
    print(f"  contactLocalOffset (Unity X,Y,Z)={contact_unity}  minGroundedFootZ={min_grounded_foot_z:.4f}m")
    return clip_json, order, parents, rest_world, rest_pos, scale_factor, contact_foot_world_bl


def generate_grounded_tornado_kick(
    out_path=OUT_GROUNDED_JSON,
    clip_name="groundedTornadoKick",
    channel_fn=sample_grounded_tornado_channels,
    use_symmetric_base=True,
    tail_blend_start=54.0,
):
    """
    Exports a 68-frame (1.1167s @ 60fps) Grounded Evolved-Sprint CCW Tornado Kick clip:
      - Primary variant (`grounded-tornado-kick.json`): refined realistic human biomechanics on symmetric base.
      - Alternate variant (`grounded-tornado-kick-alt.json`): previous dramatic low tiger-crouch variant.
    Both share exact duration, frame beats (pivot=f10, takeoff=f28, contact=f40, followThrough=f48, land=f60),
    root forward curve, and 0.056-deg bone seam into flip-kick-recovery.json!
    """
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    idle_q0, _ = load_clip_pose(SRC_IDLE_JSON, 0)
    roll_frames_q, roll_frames_hips = load_clip_all_frames(SRC_ROLL_JSON)
    entry_roll_q, entry_roll_hp = sample_clip_at_float(roll_frames_q, roll_frames_hips, ROLL_ENTRY_FRAME, order)
    base_local = (
        build_symmetric_athletic_base(idle_q0, rest_local, rest_world, order, parents)
        if use_symmetric_base
        else build_neutral_standing_base(idle_q0, rest_local, order)
    )

    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()

    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []
    root_track = []
    up_curve = []

    min_hip_y = 0.360
    max_hip_y = 0.590
    contact_foot_world_bl = None
    min_grounded_foot_z = 999.0
    takeoff_pin_offset = 0.0

    TAIL_BLEND_START = tail_blend_start
    TAIL_BLEND_END = float(GND_LAST_FRAME)

    for i in range(GND_NUM_SAMPLES):
        ch = channel_fn(float(i))
        hips_world_delta = make_euler_gltf(
            pitch_deg=ch["hips_pitch"],
            yaw_deg=ch["hips_yaw"],
            roll_deg=ch["hips_roll"],
        )
        deltas = build_channel_deltas(ch)

        q_local = build_pose_from_deltas(base_local, rest_world, order, parents, deltas, hips_world_delta)
        hp = Vector((ch["hips_x"], ch["hips_y"], ch["hips_z"]))

        tail_w = smoothstep(TAIL_BLEND_START, TAIL_BLEND_END, float(i))
        if tail_w > 0.0:
            for name in order:
                qa = q_local[name]
                qb = entry_roll_q[name]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[name] = qa.slerp(qb, tail_w).normalized()
            hp = hp.lerp(entry_roll_hp, tail_w)

        apply_pose_to_niko(arm, q_local, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()

        M = arm.matrix_world
        foot_zs = []
        for fn in ("LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase"):
            pb = arm.pose.bones[deform_map[fn]]
            foot_zs.append((M @ pb.head).z)
            foot_zs.append((M @ pb.tail).z)
        low_z = min(foot_zs)

        # Grounded wind-up phase (f00..f28): pin lowest planted foot solidly onto floor (Z = 0.006m),
        # then smoothly decay the takeoff pin offset across f28..f33 so hipY has ZERO abrupt pop at f29,
        # and continuously enforce floor clearance (Z >= 0.015m) on all airborne/landing frames (ZERO pop at f60!).
        if i <= GND_TAKEOFF_FRAME:
            pin_delta = (0.006 - low_z) / scale_factor
            hp.y += pin_delta
            if i == GND_TAKEOFF_FRAME:
                takeoff_pin_offset = pin_delta
            apply_pose_to_niko(arm, q_local, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
            deps.update()
            low_z = 0.006
            min_grounded_foot_z = min(min_grounded_foot_z, low_z)
        else:
            if i <= GND_TAKEOFF_FRAME + 5:
                decay = 1.0 - smoothstep(float(GND_TAKEOFF_FRAME), float(GND_TAKEOFF_FRAME + 5), float(i))
                hp.y += takeoff_pin_offset * decay
                apply_pose_to_niko(arm, q_local, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
                deps.update()
                foot_zs = []
                for fn in ("LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase"):
                    pb = arm.pose.bones[deform_map[fn]]
                    foot_zs.append((M @ pb.head).z)
                    foot_zs.append((M @ pb.tail).z)
                low_z = min(foot_zs)

            if low_z < 0.015:
                hp.y += (0.015 - low_z) / scale_factor
                apply_pose_to_niko(arm, q_local, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
                deps.update()
                low_z = 0.015
            if i >= GND_LAND_FRAME:
                min_grounded_foot_z = min(min_grounded_foot_z, low_z)

        if i in (35, 37, 39, 40, 42, 44, 46, 49, 53):
            r_foot_pb = arm.pose.bones[deform_map["RightFoot"]]
            r_toe_pb = arm.pose.bones[deform_map["RightToeBase"]]
            p_bl = ((M @ r_foot_pb.head) + (M @ r_toe_pb.head)) * 0.5
            print(f"  GND_FOOT_ARC f{i:02d} (Unity X=right,Y=up,Z=fwd): ({-p_bl.x:+.3f}, {p_bl.z:+.3f}, {-p_bl.y:+.3f})")

        if i == GND_CONTACT_FRAME:
            r_foot_pb = arm.pose.bones[deform_map["RightFoot"]]
            r_toe_pb = arm.pose.bones[deform_map["RightToeBase"]]
            contact_foot_world_bl = ((M @ r_foot_pb.head) + (M @ r_toe_pb.head)) * 0.5

        for name in order:
            qn = q_local[name]
            if bone_tracks_q[name] and bone_tracks_q[name][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[name].append(qn)

        hips_pos_track.append(hp)
        root_track.extend([round(ch["root_fwd"], 5), 0.0])
        up_norm = clamp((hp.y - min_hip_y) / max(1e-4, max_hip_y - min_hip_y), 0.0, 1.0)
        up_curve.append(round(up_norm, 4))

    contact_unity = [
        round(-contact_foot_world_bl.x, 4),
        round(contact_foot_world_bl.z, 4),
        round(-contact_foot_world_bl.y, 4),
    ]

    times = [round(i / FPS, 5) for i in range(GND_NUM_SAMPLES)]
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
        "duration": round(GND_DURATION, 4),
        "fps": FPS,
        "lastFrame": GND_LAST_FRAME,
        "pivotFrame": GND_PIVOT_FRAME,
        "takeoffFrame": GND_TAKEOFF_FRAME,
        "contactFrame": GND_CONTACT_FRAME,
        "followThroughFrame": GND_FOLLOW_FRAME,
        "landFrame": GND_LAND_FRAME,
        "contactFoot": "RightFoot",
        "contactLocalOffset": contact_unity,
        "authoredUpMax": round((max_hip_y - min_hip_y) * scale_factor, 4),
        "times": times,
        "root": root_track,
        "upCurve": up_curve,
        "bones": bones_out,
    }

    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(clip_json, f, separators=(",", ":"))

    print(f"EXPORTED {out_path} ({os.path.getsize(out_path)} bytes, dur={GND_DURATION:.2f}s, frames={GND_NUM_SAMPLES})")
    print(f"  pivot=f{GND_PIVOT_FRAME} takeoff=f{GND_TAKEOFF_FRAME} contact=f{GND_CONTACT_FRAME} followThrough=f{GND_FOLLOW_FRAME} land=f{GND_LAND_FRAME}")
    print(f"  contactLocalOffset (Unity X,Y,Z)={contact_unity}  minGroundedFootZ={min_grounded_foot_z:.4f}m")
    return clip_json, order, parents, rest_world, rest_pos, scale_factor, contact_foot_world_bl


def render_preview(clip_json, order, parents, rest_world, rest_pos, scale_factor, contact_foot_bl, out_png, key_frames=None, contact_frame=CONTACT_FRAME):
    """Renders an 8-frame x 2-angle (Side Profile + 3/4 Heroic Front-Right) contact sheet with a reference ball."""
    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.resolution_x = 340
    scene.render.resolution_y = 340
    scene.render.film_transparent = False
    scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.color = (0.14, 0.15, 0.18)

    # Subtle ground plane + bright reference soccer ball placed cleanly at the strike point!
    bpy.ops.mesh.primitive_plane_add(size=8.0, location=(0.0, 0.0, 0.0))
    ground = bpy.context.active_object
    ground.color = (0.24, 0.25, 0.29, 1.0)

    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.14, location=(0.0, 0.0, -5.0))
    ball = bpy.context.active_object
    ball.color = (0.98, 0.48, 0.14, 1.0)

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 45.0
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    bone_map = {b["name"]: b["q"] for b in clip_json["bones"]}
    hips_pos = next(b["pos"] for b in clip_json["bones"] if b["name"] == "Hips")

    if key_frames is None:
        key_frames = [8, 18, 21, 23, 26, 29, 32, 35, 39, 47]
    # Row 1: Level Side Profile (anatomy & line of action)
    # Row 2: Exact Pixel_Pass 45.71 deg Orthographic Gameplay Camera (initialYaw=225 deg front-right diagonal)
    # Row 3: Low 3/4 Perspective Hero View (depth overlap & rotational continuity)
    iso_target = Vector((0.0, -0.10, 1.05))
    iso_offset = Vector((-7.900, -7.900, 11.453))  # 16 m @ 45.710593 deg pitch, 45 deg front-right
    views = [
        ("side", Vector((-4.2, 0.0, 1.20)), Vector((0.0, -0.08, 1.10))),
        ("iso", iso_target + iso_offset, iso_target),
        ("hero", Vector((-2.8, -3.3, 1.55)), Vector((0.0, -0.10, 1.15))),
    ]

    # Position reference ball right in front of the striking RightFoot instep (along -Y = forward in Blender!)
    ball_impact_pos = contact_foot_bl + Vector((0.0, -0.16, 0.03))

    out_dir = os.path.dirname(out_png)
    os.makedirs(out_dir, exist_ok=True)
    tile_paths = []

    for vname, cam_pos, cam_tgt in views:
        if vname == "iso":
            cam_data.type = "ORTHO"
            cam_data.ortho_scale = 3.8
        else:
            cam_data.type = "PERSP"
            cam_data.lens = 45.0
        cam_obj.location = cam_pos
        direction = (cam_tgt - cam_pos).normalized()
        cam_obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        row_paths = []
        for fi in key_frames:
            q_local = {bn: gltf_arr_to_q(bone_map[bn][fi * 4 : fi * 4 + 4]) for bn in order}
            hp = Vector((hips_pos[fi * 3], hips_pos[fi * 3 + 1], hips_pos[fi * 3 + 2]))
            apply_pose_to_niko(arm, q_local, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)

            # Show incoming ball arriving toward impact, squarely struck at contact_frame, and rocketing forward after!
            if fi < contact_frame:
                t_in = (contact_frame - fi) / float(max(1, contact_frame))
                ball.location = ball_impact_pos + Vector((0.0, -1.8 * t_in, 0.35 * t_in))
            elif fi == contact_frame:
                ball.location = ball_impact_pos
            else:
                dt_after = (fi - contact_frame) / FPS
                ball.location = ball_impact_pos + Vector((0.0, -9.5 * dt_after, 1.8 * dt_after))

            deps.update()
            tp = os.path.join(out_dir, f"_rfk_{vname}_f{fi:02d}.png")
            scene.render.filepath = tp
            bpy.ops.render.render(write_still=True)
            row_paths.append(tp)
        tile_paths.append(row_paths)

    # Stitch 2 rows x 8 columns using Blender's image buffer
    imgs = [[bpy.data.images.load(p) for p in row] for row in tile_paths]
    w, h = imgs[0][0].size
    cols = len(key_frames)
    rows = len(views)
    W, H = w * cols, h * rows
    sheet = bpy.data.images.new("RFK_Sheet", width=W, height=H, alpha=False)
    buf = [0.0] * (W * H * 4)

    for r in range(rows):
        dst_row = (rows - 1 - r) * h
        for c in range(cols):
            px = list(imgs[r][c].pixels)
            for y in range(h):
                src_off = y * w * 4
                dst_off = ((dst_row + y) * W + c * w) * 4
                buf[dst_off : dst_off + w * 4] = px[src_off : src_off + w * 4]

    sheet.pixels.foreach_set(buf)
    sheet.filepath_raw = out_png
    sheet.file_format = "PNG"
    sheet.save()
    print(f"PREVIEW_SAVED: {out_png} ({W}x{H})")


def sample_recovery_channels(f):
    """
    Returns continuous scalar pose curves at frame f in [0..45] (60fps, 0.75s) for a
    STRETCHED, CLEAN, READABLE parkour shoulder-roll recovery with ZERO seam from kick f47
    and smooth direct blend (f28..f38) into Niko's standard authored sprint.json stride:
      Phase 1 (f00..f09): Long stretched touchdown lunge diving smoothly into diagonal shoulder-roll
      Phase 2 (f09..f28): Readable wide-arc parkour shoulder-roll with staggered sweeping legs (Ref f46..f52!)
      Phase 3 (f28..f45): Smoothly blends straight into Niko's real authored sprint.json pose!
    """
    hips_pitch = eval_pchip([
        (0, -28.0), (5, -58.0), (9, -94.0),                   # Long stretched momentum dive into shoulder tuck!
        (14, -166.0), (19, -242.0), (24, -322.0),             # Readable sweeping 360-deg diagonal shoulder-roll!
        (29, -384.0), (35, -392.0), (45, -384.0),             # Smoothly hands over into standard sprint.json!
    ], f)

    hips_roll = eval_pchip([
        (0, -10.0), (5, -24.0), (9, -36.0),
        (15, -40.0), (21, -28.0), (28, -12.0),
        (36, -4.0), (45, 0.0),
    ], f)

    hips_yaw = eval_pchip([
        (0, 12.0), (5, 24.0), (9, 34.0),
        (19, 26.0), (27, 10.0), (36, 0.0), (45, 0.0),
    ], f)

    spine_pitch = eval_pchip([
        (0, -16.0), (5, -28.0), (9, -38.0),
        (19, -40.0), (26, -28.0), (34, -12.0), (45, -10.0),
    ], f)

    spine_yaw = eval_pchip([
        (0, -8.0), (9, -18.0), (19, -14.0), (29, -4.0), (45, 0.0),
    ], f)

    spine_roll = eval_pchip([
        (0, 4.0), (9, 10.0), (19, 12.0), (29, 4.0), (45, 0.0),
    ], f)

    head_pitch = eval_pchip([
        (0, 26.0), (5, -6.0), (10, -30.0), (20, -28.0),
        (28, 22.0), (36, 28.0), (45, 22.0),
    ], f)

    head_yaw = eval_pchip([
        (0, -4.0), (9, -14.0), (19, -10.0), (32, -2.0), (45, 0.0),
    ], f)

    # --- LEFT LEG (Long forward stride on touchdown -> staggered sweeping whip over roll -> plants strongly forward!) ---
    l_hip_pitch = eval_pchip([
        (0, 64.0), (5, 84.0), (9, 112.0),                     # Long athletic touchdown lunge -> enters roll!
        (16, 118.0), (22, 106.0),                             # Slightly OPEN staggered tuck (reads clearly from isometric!)
        (28, 92.0), (36, 42.0), (45, -24.0),                  # Drives cleanly into standard sprint.json!
    ], f)

    l_hip_roll = eval_pchip([
        (0, 6.0), (9, 10.0), (19, 12.0), (29, 12.0), (45, 4.0),
    ], f)

    l_knee_pitch = eval_pchip([
        (0, -34.0), (5, -82.0), (9, -112.0),                  # Clean elongated entry -> athletic tuck
        (17, -110.0), (23, -104.0),                           # Slightly longer readable leg arc during roll!
        (29, -92.0), (37, -56.0), (45, -48.0),
    ], f)

    l_foot_pitch = eval_pchip([
        (0, 10.0), (5, 22.0), (16, -30.0), (29, 22.0), (45, -14.0),
    ], f)

    # --- RIGHT LEG (STRETCHED LONG BACK on touchdown -> trails & whips in a wide staggered scissor arc over the roll!) ---
    r_hip_pitch = eval_pchip([
        (0, -44.0), (5, -18.0), (9, 76.0),                    # Trails long behind during dive lunge -> whips over in staggered arc!
        (15, 114.0), (21, 78.0),                              # Staggered trailing arc makes the 360 roll 2x MORE readable!
        (28, -22.0), (36, 44.0), (45, 60.0),
    ], f)

    r_hip_roll = eval_pchip([
        (0, -4.0), (9, -10.0), (19, -14.0), (29, -8.0), (45, -3.0),
    ], f)

    r_knee_pitch = eval_pchip([
        (0, -38.0), (5, -56.0), (9, -92.0),                   # Long extended trailing sweep (matching @jankyanims f44-f48!)
        (16, -98.0), (22, -96.0),                             # Open athletic silhouette over the roll!
        (29, -84.0), (37, -64.0), (45, -50.0),
    ], f)

    r_foot_pitch = eval_pchip([
        (0, -16.0), (15, -32.0), (29, 24.0), (45, 4.0),
    ], f)

    # --- LEFT ARM (Long reach to ground -> clean tuck -> wide expressive swing out into sprint!) ---
    l_arm_pitch = eval_pchip([
        (0, 56.0), (5, 96.0), (9, 108.0),                     # Long stretched ground-guide arm!
        (16, 74.0), (23, 56.0),
        (30, -52.0), (38, 12.0), (45, 40.0),
    ], f)

    l_arm_roll = eval_pchip([
        (0, 36.0), (5, 24.0), (14, 20.0), (24, 28.0),
        (32, 54.0), (45, 16.0),
    ], f)

    l_forearm_pitch = eval_pchip([
        (0, 20.0), (5, 22.0), (14, 82.0), (24, 62.0),
        (32, 22.0), (45, 80.0),
    ], f)

    # --- RIGHT ARM (Long swept balance wing -> guides diagonal shoulder tuck -> smoothly swings into sprint!) ---
    r_arm_pitch = eval_pchip([
        (0, -34.0), (5, 58.0), (9, 102.0),
        (16, 80.0), (23, 70.0),
        (30, 62.0), (38, -22.0), (45, -38.0),
    ], f)

    r_arm_roll = eval_pchip([
        (0, -54.0), (6, -26.0), (15, -20.0), (25, -22.0),
        (33, -24.0), (45, -14.0),
    ], f)

    r_forearm_pitch = eval_pchip([
        (0, 24.0), (6, 44.0), (15, 86.0), (25, 54.0),
        (32, 20.0), (45, 80.0),
    ], f)

    hips_y = eval_pchip([
        (0, 0.435), (5, 0.340), (9, 0.255),
        (14, 0.245), (19, 0.270), (24, 0.255),
        (30, 0.325), (37, 0.440), (45, 0.455),
    ], f)

    hips_x = eval_pchip([
        (0, 0.018), (9, 0.028), (19, 0.012), (30, 0.024), (45, 0.005),
    ], f)

    hips_z = eval_pchip([
        (0, -0.010), (9, -0.024), (19, -0.020), (30, 0.008), (45, 0.0),
    ], f)

    # Generous athletic forward glide (~2.56 model units = ~5.5m world across 0.75s = ~7.3 m/s fluid momentum!)
    root_fwd = eval_pchip([
        (0, 0.0), (9, 0.52), (19, 1.12), (28, 1.62),
        (36, 2.08), (45, 2.56),
    ], f)

    return {
        "hips_pitch": hips_pitch, "hips_roll": hips_roll, "hips_yaw": hips_yaw,
        "spine_pitch": spine_pitch, "spine_yaw": spine_yaw, "spine_roll": spine_roll,
        "head_pitch": head_pitch, "head_yaw": head_yaw,
        "r_hip_pitch": r_hip_pitch, "r_hip_roll": r_hip_roll, "r_knee_pitch": r_knee_pitch, "r_foot_pitch": r_foot_pitch,
        "l_hip_pitch": l_hip_pitch, "l_hip_roll": l_hip_roll, "l_knee_pitch": l_knee_pitch, "l_foot_pitch": l_foot_pitch,
        "l_arm_pitch": l_arm_pitch, "l_arm_roll": l_arm_roll, "l_forearm_pitch": l_forearm_pitch,
        "r_arm_pitch": r_arm_pitch, "r_arm_roll": r_arm_roll, "r_forearm_pitch": r_forearm_pitch,
        "hips_x": hips_x, "hips_y": hips_y, "hips_z": hips_z,
        "root_fwd": root_fwd,
    }


def load_clip_all_frames(path):
    d = json.load(open(path, "r", encoding="utf-8"))
    n_frames = len(d["bones"][0]["q"]) // 4
    frames_q = []
    frames_hips = []
    bone_by_name = {b["name"]: b for b in d["bones"]}
    for fi in range(n_frames):
        quats = {}
        for name, b in bone_by_name.items():
            quats[name] = gltf_arr_to_q(b["q"][fi * 4 : fi * 4 + 4])
        hb = bone_by_name.get("Hips")
        hp = Vector((hb["pos"][fi * 3], hb["pos"][fi * 3 + 1], hb["pos"][fi * 3 + 2])) if (hb and hb.get("pos")) else Vector((0.0, 0.45, 0.0))
        frames_q.append(quats)
        frames_hips.append(hp)
    return frames_q, frames_hips


def sample_clip_at_float(frames_q, frames_hips, frame_f, order):
    n = len(frames_q)
    wrapped = frame_f % n
    i0 = int(math.floor(wrapped)) % n
    i1 = (i0 + 1) % n
    t = wrapped - math.floor(wrapped)
    out_q = {}
    for name in order:
        q0 = frames_q[i0][name]
        q1 = frames_q[i1][name]
        if q0.dot(q1) < 0.0:
            q1 = -q1
        out_q[name] = q0.slerp(q1, t).normalized()
    out_hp = frames_hips[i0].lerp(frames_hips[i1], t)
    return out_q, out_hp


def generate_flip_kick_recovery():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    roll_frames_q, roll_frames_hips = load_clip_all_frames(SRC_ROLL_JSON)
    sprint_frames_q, sprint_frames_hips = load_clip_all_frames(SRC_SPRINT_JSON)

    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()

    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []
    root_track = []
    min_any_bone_z = 999.0

    # Authentic parkour dive-and-shoulder-roll from roll.json (f4.5 -> f35.0) smoothly blended into
    # phase-matched standard sprint.json (roll f34 <-> sprint f20, only 16.9 deg avg err!).
    ROLL_END_FRAME = float(len(roll_frames_q) - 1)  # 35.0
    ROLL_PLAY_FRAMES = 37.0                         # maps recovery f00..f37 -> roll.json f4.5..f35.0
    BLEND_START = 30.0
    BLEND_END = 39.0
    SPRINT_MATCH_AT_35 = 20.0

    for i in range(REC_NUM_SAMPLES):
        ch = sample_recovery_channels(float(i))

        # Sample authentic roll.json continuously (clamped cleanly at ROLL_END_FRAME during final sprint tail)
        u_roll = clamp(float(i) / ROLL_PLAY_FRAMES, 0.0, 1.0)
        roll_f = ROLL_ENTRY_FRAME + u_roll * (ROLL_END_FRAME - ROLL_ENTRY_FRAME)
        q_local, hp = sample_clip_at_float(roll_frames_q, roll_frames_hips, roll_f, order)

        # Blend f30..f39 -> f45 directly into Niko's phase-matched standard sprint.json stride!
        blend_w = smoothstep(BLEND_START, BLEND_END, float(i))
        if blend_w > 0.0:
            # Advance sprint.json at 1:1 60fps -> 30fps rate (0.5 sprint frames per 60fps sample), phase-matched at f35 == sprint f20!
            sprint_f = SPRINT_MATCH_AT_35 + (float(i) - 35.0) * 0.5
            sq, shp = sample_clip_at_float(sprint_frames_q, sprint_frames_hips, sprint_f, order)
            for name in order:
                qa = q_local[name]
                qb = sq[name]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[name] = qa.slerp(qb, blend_w).normalized()
            hp = hp.lerp(shp, blend_w)

        apply_pose_to_niko(arm, q_local, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()

        # Keep f00 foot clearance identical to Kick f47 (Z >= 0.015m) and prevent any ground clipping during roll!
        M = arm.matrix_world
        foot_zs = []
        for fn in ("LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase"):
            pb = arm.pose.bones[deform_map[fn]]
            foot_zs.append((M @ pb.head).z)
            foot_zs.append((M @ pb.tail).z)
        low_z = min(foot_zs)
        if i == 0 and low_z < 0.015:
            hp.y += (0.015 - low_z) / scale_factor
            low_z = 0.015
        min_any_bone_z = min(min_any_bone_z, low_z)

        for name in order:
            qn = q_local[name]
            if bone_tracks_q[name] and bone_tracks_q[name][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[name].append(qn)

        hips_pos_track.append(hp)
        root_track.extend([round(ch["root_fwd"], 5), 0.0])

    times = [round(i / FPS, 5) for i in range(REC_NUM_SAMPLES)]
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

    rec_json = {
        "name": "flipKickRecovery",
        "duration": round(REC_DURATION, 4),
        "fps": FPS,
        "lastFrame": REC_LAST_FRAME,
        "rollStartFrame": REC_ROLL_START_FRAME,
        "rollApexFrame": REC_ROLL_APEX_FRAME,
        "handPushFrame": REC_HAND_PUSH_FRAME,
        "cancelFrame": REC_CANCEL_FRAME,
        "times": times,
        "root": root_track,
        "bones": bones_out,
    }

    with open(OUT_RECOVERY_JSON, "w", encoding="utf-8") as f:
        json.dump(rec_json, f, separators=(",", ":"))

    print(f"EXPORTED {OUT_RECOVERY_JSON} ({os.path.getsize(OUT_RECOVERY_JSON)} bytes, dur={REC_DURATION:.2f}s, frames={REC_NUM_SAMPLES}, minClearZ={min_any_bone_z:.4f}m)")
    return rec_json, order, parents, rest_world, rest_pos, scale_factor


def render_recovery_preview(rec_json, order, parents, rest_world, rest_pos, scale_factor, out_png):
    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.resolution_x = 340
    scene.render.resolution_y = 340
    scene.render.film_transparent = False
    scene.world = bpy.data.worlds.new("RecPreviewWorld")
    scene.world.color = (0.14, 0.15, 0.18)

    bpy.ops.mesh.primitive_plane_add(size=8.0, location=(0.0, 0.0, 0.0))
    ground = bpy.context.active_object
    ground.color = (0.24, 0.25, 0.29, 1.0)

    cam_data = bpy.data.cameras.new("RecCam")
    cam_data.lens = 45.0
    cam_obj = bpy.data.objects.new("RecCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    bone_map = {b["name"]: b["q"] for b in rec_json["bones"]}
    hips_pos = next(b["pos"] for b in rec_json["bones"] if b["name"] == "Hips")

    # 8 key beats spanning 0..45: Stretched Lunge, Dive, Staggered Roll, Roll Inverted, Roll Exit, Blend->Sprint, Real Sprint, Real Sprint
    key_frames = [0, 6, 12, 19, 26, 32, 38, 45]
    views = [
        ("side", Vector((-3.8, 0.0, 0.95)), Vector((0.0, -0.05, 0.72))),
        ("hero", Vector((-2.6, -2.9, 1.45)), Vector((0.0, -0.08, 0.72))),
    ]

    out_dir = os.path.dirname(out_png)
    os.makedirs(out_dir, exist_ok=True)
    tile_paths = []
    for vname, cam_pos, cam_tgt in views:
        if vname == "iso":
            cam_data.type = "ORTHO"
            cam_data.ortho_scale = 3.8
        else:
            cam_data.type = "PERSP"
            cam_data.lens = 45.0
        cam_obj.location = cam_pos
        cam_obj.rotation_euler = (cam_tgt - cam_pos).normalized().to_track_quat("-Z", "Y").to_euler()
        row_paths = []
        for fi in key_frames:
            q_local = {bn: gltf_arr_to_q(bone_map[bn][fi * 4 : fi * 4 + 4]) for bn in order}
            hp = Vector((hips_pos[fi * 3], hips_pos[fi * 3 + 1], hips_pos[fi * 3 + 2]))
            apply_pose_to_niko(arm, q_local, hp, Vector((0, 0, 0)), order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
            deps.update()
            tp = os.path.join(out_dir, f"_fkr_{vname}_f{fi:02d}.png")
            scene.render.filepath = tp
            bpy.ops.render.render(write_still=True)
            row_paths.append(tp)
        tile_paths.append(row_paths)

    imgs = [[bpy.data.images.load(p) for p in row] for row in tile_paths]
    w, h = imgs[0][0].size
    cols, rows = len(key_frames), len(views)
    W, H = w * cols, h * rows
    sheet = bpy.data.images.new("FKR_Sheet", width=W, height=H, alpha=False)
    buf = [0.0] * (W * H * 4)
    for r in range(rows):
        dst_row = (rows - 1 - r) * h
        for c in range(cols):
            px = list(imgs[r][c].pixels)
            for y in range(h):
                src_off = y * w * 4
                dst_off = ((dst_row + y) * W + c * w) * 4
                buf[dst_off : dst_off + w * 4] = px[src_off : src_off + w * 4]
    sheet.pixels.foreach_set(buf)
    sheet.filepath_raw = out_png
    sheet.file_format = "PNG"
    sheet.save()
    print(f"RECOVERY_PREVIEW_SAVED: {out_png} ({W}x{H})")


if __name__ == "__main__":
    clip_json, order, parents, rest_world, rest_pos, scale_factor, contact_bl = generate_flip_kick()
    clip_alt_json, _, _, _, _, _, _ = generate_flip_kick(
        out_path=OUT_ALT_JSON,
        clip_name="runningFlipKickAlt",
        channel_fn=sample_flip_kick_alt_channels,
        use_symmetric_base=False,
        tail_blend_start=34.0,
    )
    gnd_json, g_order, g_parents, g_rest_w, g_rest_p, g_scale, g_contact_bl = generate_grounded_tornado_kick()
    gnd_alt_json, _, _, _, _, _, _ = generate_grounded_tornado_kick(
        out_path=OUT_GROUNDED_ALT_JSON,
        clip_name="groundedTornadoKickAlt",
        channel_fn=sample_grounded_tornado_alt_channels,
        use_symmetric_base=False,
        tail_blend_start=56.0,
    )
    rec_json, r_order, r_parents, r_rest_w, r_rest_p, r_scale = generate_flip_kick_recovery()

    def check_seam(label, src_json, end_f):
        s_map = {b["name"]: b["q"] for b in src_json["bones"]}
        r_map = {b["name"]: b["q"] for b in rec_json["bones"]}
        max_e = 0.0
        wb = ""
        for bn in order:
            qe = gltf_arr_to_q(s_map[bn][end_f * 4 : end_f * 4 + 4])
            qb = gltf_arr_to_q(r_map[bn][0:4])
            err = math.degrees(2.0 * math.acos(min(1.0, abs(qe.dot(qb)))))
            if err > max_e:
                max_e = err
                wb = bn
        print(f"SEAM_CHECK ({label} f{end_f} -> Recovery f0): MAX_BONE_ERR={max_e:.3f} deg (worst={wb})")

    check_seam("MidAirKick", clip_json, LAST_FRAME)
    check_seam("MidAirKickAlt", clip_alt_json, LAST_FRAME)
    check_seam("GroundedKick", gnd_json, GND_LAST_FRAME)
    check_seam("GroundedKickAlt", gnd_alt_json, GND_LAST_FRAME)

    argv = sys.argv
    if "--preview" in argv:
        idx = argv.index("--preview")
        if idx + 1 < len(argv):
            render_preview(clip_json, order, parents, rest_world, rest_pos, scale_factor, contact_bl, argv[idx + 1],
                           key_frames=[0, 5, 11, 15, 18, 21, 25, 30, 37, 44], contact_frame=CONTACT_FRAME)
    if "--preview-grounded" in argv:
        idx = argv.index("--preview-grounded")
        if idx + 1 < len(argv):
            render_preview(gnd_json, g_order, g_parents, g_rest_w, g_rest_p, g_scale, g_contact_bl, argv[idx + 1],
                           key_frames=[0, 9, 18, 28, 36, 40, 43, 46, 50, 67], contact_frame=GND_CONTACT_FRAME)
    if "--preview-recovery" in argv:
        idx = argv.index("--preview-recovery")
        if idx + 1 < len(argv):
            render_recovery_preview(rec_json, r_order, r_parents, r_rest_w, r_rest_p, r_scale, argv[idx + 1])
