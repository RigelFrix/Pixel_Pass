"""
Authors and exports Niko's Aerial Perfect Counterattack Grip-Slip / Off-Balance Reaction animation
(`perfect-counter-slip.json`, 40f / 0.6500s @ 60fps, cancelFrame=30)
on Niko's 65-bone refined all-quad rig (`Niko_Body.fbx`).

Played when the player MISSES the timed LMB release window during the accelerating counter spin:
  - Right-side catch slip (sagittal mirror = Left-side catch slip).
  - Begins seamlessly from the over-spun high-strain grip pose (Niko leaning hard against
    centrifugal pull, fingers straining on the projectile side wall):
      * Beat 1 (`f00..f06` — Grip Wrench & Break Loose):
        The accelerating projectile rips out of Niko's RightHand! His gripping arm is yanked sharply
        outward-upward as fingers wrench wide open; right shoulder snaps high, chest arches back-left
        and head whips after the escaping projectile!
      * Beat 2 (`f06..f17` — Centrifugal Back-Slingshot & Off-Balance Spin-Out):
        Without the counter-load holding him in orbit, Niko's counter-lean slingshots his upper body
        backward-left off-balance! Torso recoils with an awkward twist, RightArm trails high from
        the wrench, LeftArm reaches out urgently across/down for mid-air balance (deliberate
        asymmetric recovery reach, never symmetric T-pose), legs uncoil unevenly in mid-air.
      * Beat 3 (`f17..f29` — Mid-Air Scramble to Spot Ground):
        Niko fights to pull his chest upright and eyes down toward the floor, drawing knees back
        under hips while still visibly shaken and crooked.
      * Beat 4 (`f29..f39`, `cancelFrame=30` — Unsettled Aerial Drop):
        Transitions into a slightly off-balance airborne fall stance ready for either a last-second
        timed landing roll ukemi or a Hard Landing impact!

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-perfect-counter-slip.py
"""
import importlib.util
import json
import math
import os
from mathutils import Quaternion, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(SCRIPT_DIR, ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
RESTRAIN_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX", "Restrain.fbx")
OUT_JSON = os.path.join(LOCAL_DATA, "perfect-counter-slip.json")

_spec = importlib.util.spec_from_file_location("block_step_helpers", os.path.join(SCRIPT_DIR, "export-block-and-step.py"))
_mod = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_mod)

FPS = _mod.FPS  # 60.0
clamp = _mod.clamp
make_euler_gltf = _mod.make_euler_gltf
load_rest_pose = _mod.load_rest_pose
extract_mixamo_fbx = _mod.extract_mixamo_fbx
build_hand_finger_deltas = _mod.build_hand_finger_deltas
write_clip_json = _mod.write_clip_json

TOTAL_FRAMES = 40       # 39 intervals / 60fps = 0.6500s
YANK_PEAK_FRAME = 6     # Peak arm wrench as projectile tears free
SLINGSHOT_FRAME = 16    # Peak off-balance centrifugal back-twist
SCRAMBLE_FRAME = 28     # Chest twists back upright spotting the ground
CANCEL_FRAME = 30       # Ready for aerial fall / landing roll recovery
AIR_HIPS_MODEL_Y = 0.55

RIGHT_HAND_AND_FINGERS = [
    "RightHand",
    "RightHandThumb1", "RightHandThumb2", "RightHandThumb3",
    "RightHandIndex1", "RightHandIndex2", "RightHandIndex3",
    "RightHandMiddle1", "RightHandMiddle2", "RightHandMiddle3",
    "RightHandRing1", "RightHandRing2", "RightHandRing3",
    "RightHandPinky1", "RightHandPinky2", "RightHandPinky3",
]

CORE_BONES = ["Hips", "Spine", "Spine1", "Spine2"]
HEAD_BONES = ["Neck", "Head"]
LEG_BONES = [
    "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase",
    "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase",
]
ARM_BONES = [
    "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand",
    "LeftHandThumb1", "LeftHandThumb2", "LeftHandThumb3",
    "LeftHandIndex1", "LeftHandIndex2", "LeftHandIndex3",
    "LeftHandMiddle1", "LeftHandMiddle2", "LeftHandMiddle3",
    "LeftHandRing1", "LeftHandRing2", "LeftHandRing3",
    "LeftHandPinky1", "LeftHandPinky2", "LeftHandPinky3",
    "RightShoulder", "RightArm", "RightForeArm", "RightHand",
    "RightHandThumb1", "RightHandThumb2", "RightHandThumb3",
    "RightHandIndex1", "RightHandIndex2", "RightHandIndex3",
    "RightHandMiddle1", "RightHandMiddle2", "RightHandMiddle3",
    "RightHandRing1", "RightHandRing2", "RightHandRing3",
    "RightHandPinky1", "RightHandPinky2", "RightHandPinky3",
]


def smoothstep01(t):
    u = clamp(t, 0.0, 1.0)
    return u * u * (3.0 - 2.0 * u)


def smootherstep01(t):
    u = clamp(t, 0.0, 1.0)
    return u * u * u * (u * (u * 6.0 - 15.0) + 10.0)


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


def build_pose_from_deltas(rest_local, order, parents, wd, hips_d=None):
    q_base = dict(rest_local)
    if hips_d is not None:
        q_base["Hips"] = (hips_d @ rest_local["Hips"]).normalized()
    return apply_world_overlays(q_base, order, parents, wd)


def slerp_q(qa, qb, t):
    u = clamp(t, 0.0, 1.0)
    a = qa.normalized()
    b = qb.normalized()
    if a.dot(b) < 0.0:
        b = -b
    return a.slerp(b, u).normalized()


def slerp_pose(pose_a, pose_b, order, t):
    u = clamp(t, 0.0, 1.0)
    return {bn: slerp_q(pose_a[bn], pose_b[bn], u) for bn in order}


def apply_bone_subset(dst_pose, src_pose, bone_names, weight):
    w = clamp(weight, 0.0, 1.0)
    if w <= 1e-5:
        return dst_pose
    out = dict(dst_pose)
    for bn in bone_names:
        if bn in out and bn in src_pose:
            out[bn] = slerp_q(out[bn], src_pose[bn], w)
    return out


def slerp_pose_staggered(pose_a, pose_b, order, u_core, u_legs, u_head, u_arms):
    out = slerp_pose(pose_a, pose_b, order, u_core)
    out = apply_bone_subset(out, slerp_pose(pose_a, pose_b, order, u_legs), LEG_BONES, 1.0)
    out = apply_bone_subset(out, slerp_pose(pose_a, pose_b, order, u_head), HEAD_BONES, 1.0)
    out = apply_bone_subset(out, slerp_pose(pose_a, pose_b, order, u_arms), ARM_BONES, 1.0)
    return out


def make_strain_break_pose(rest_local, order, parents, restrain_f45):
    """
    Beat 0 (`f00`): Peak over-spin centrifugal strain the instant the projectile tears free!
    Body is tilted hard away from the gripping right side, RightArm stretched level-outward
    along +Z_g at full reach, fingers still open-cupped on the slipping surface.
    """
    hips_d = make_euler_gltf(pitch_deg=-10.0, yaw_deg=14.0, roll_deg=-26.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=-2.0, yaw_deg=4.0, roll_deg=-4.0),
        "Spine1": make_euler_gltf(pitch_deg=-2.0, yaw_deg=4.0, roll_deg=-4.0),
        "Spine2": make_euler_gltf(pitch_deg=-1.0, yaw_deg=6.0, roll_deg=-3.0),
        "Neck": make_euler_gltf(pitch_deg=8.0, yaw_deg=-16.0, roll_deg=10.0),
        "Head": make_euler_gltf(pitch_deg=10.0, yaw_deg=-18.0, roll_deg=12.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=-22.0, yaw_deg=-14.0, roll_deg=-18.0),
        "RightLeg": make_euler_gltf(pitch_deg=-58.0),
        "RightFoot": make_euler_gltf(pitch_deg=-34.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-14.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=64.0, yaw_deg=14.0, roll_deg=18.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-94.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-32.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-12.0),
        # RightArm stretched outward horizontally (+Z_g); negative roll lifts arm UP from rest!
        "RightShoulder": make_euler_gltf(pitch_deg=4.0, yaw_deg=10.0, roll_deg=-6.0),
        "RightArm": make_euler_gltf(pitch_deg=-4.0, yaw_deg=10.0, roll_deg=-12.0),
        "RightForeArm": make_euler_gltf(pitch_deg=2.0, yaw_deg=8.0, roll_deg=4.0),
        "LeftShoulder": make_euler_gltf(pitch_deg=-8.0, yaw_deg=-16.0, roll_deg=8.0),
        "LeftArm": make_euler_gltf(pitch_deg=-24.0, yaw_deg=-30.0, roll_deg=10.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-72.0, roll_deg=12.0),
    }
    wd.update(build_hand_finger_deltas("Left", fist_w=0.85, spread_w=0.10))
    pose = build_pose_from_deltas(rest_local, order, parents, wd, hips_d)
    return apply_bone_subset(pose, restrain_f45, RIGHT_HAND_AND_FINGERS, 0.90)


def make_grip_yank_pose(rest_local, order, parents):
    """
    Beat 1 (`f06`): The projectile rips violently out of Niko's hand!
    Right shoulder & arm are wrenched HIGH outward-forward (negative roll = UP) with fingers splayed
    wide open in shock; chest arches back-left and LeftArm throws back-left in instinctive counterweight!
    """
    hips_d = make_euler_gltf(pitch_deg=10.0, yaw_deg=-18.0, roll_deg=-26.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=6.0, yaw_deg=-8.0, roll_deg=-6.0),
        "Spine1": make_euler_gltf(pitch_deg=7.0, yaw_deg=-10.0, roll_deg=-6.0),
        "Spine2": make_euler_gltf(pitch_deg=6.0, yaw_deg=-12.0, roll_deg=-4.0),
        "Neck": make_euler_gltf(pitch_deg=-6.0, yaw_deg=-14.0, roll_deg=10.0),
        "Head": make_euler_gltf(pitch_deg=-8.0, yaw_deg=-18.0, roll_deg=12.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=-20.0, yaw_deg=-16.0, roll_deg=-20.0),
        "RightLeg": make_euler_gltf(pitch_deg=-52.0),
        "RightFoot": make_euler_gltf(pitch_deg=-26.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-10.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=62.0, yaw_deg=18.0, roll_deg=22.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-92.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-28.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-10.0),
        # Right arm wrenched HIGH outward-forward with open splayed shock hand!
        "RightShoulder": make_euler_gltf(pitch_deg=10.0, yaw_deg=18.0, roll_deg=-16.0),
        "RightArm": make_euler_gltf(pitch_deg=-16.0, yaw_deg=24.0, roll_deg=-46.0),
        "RightForeArm": make_euler_gltf(pitch_deg=-6.0, yaw_deg=18.0, roll_deg=-8.0),
        "RightHand": make_euler_gltf(pitch_deg=-22.0, yaw_deg=12.0, roll_deg=-14.0),
        # Left arm flung out-back-left in shock counterweight (positive roll lifts LeftArm outward/up!)
        "LeftShoulder": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-20.0, roll_deg=12.0),
        "LeftArm": make_euler_gltf(pitch_deg=-16.0, yaw_deg=-44.0, roll_deg=20.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-8.0, yaw_deg=-38.0, roll_deg=10.0),
        "LeftHand": make_euler_gltf(pitch_deg=-12.0, yaw_deg=-10.0, roll_deg=10.0),
    }
    wd.update(build_hand_finger_deltas("Right", fist_w=0.0, spread_w=1.0))
    wd.update(build_hand_finger_deltas("Left", fist_w=0.10, spread_w=0.85))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def make_offbalance_slingshot_pose(rest_local, order, parents):
    """
    Beat 2 (`f16`): Sudden loss of centrifugal load slingshots Niko backward-left off balance!
    Bold, unmistakable gameplay-camera silhouette: torso pitched back (+26 deg) and twisted left (-46 deg),
    RightArm flung high-upward-back from the violent breakaway yank, LeftArm reaching wide-down-left
    scrambling for mid-air balance, uneven airborne leg scissor!
    """
    hips_d = make_euler_gltf(pitch_deg=26.0, yaw_deg=-46.0, roll_deg=-20.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=8.0, yaw_deg=-10.0, roll_deg=-5.0),
        "Spine1": make_euler_gltf(pitch_deg=9.0, yaw_deg=-12.0, roll_deg=-5.0),
        "Spine2": make_euler_gltf(pitch_deg=7.0, yaw_deg=-10.0, roll_deg=-4.0),
        "Neck": make_euler_gltf(pitch_deg=-10.0, yaw_deg=22.0, roll_deg=10.0),
        "Head": make_euler_gltf(pitch_deg=-12.0, yaw_deg=28.0, roll_deg=12.0),
        # Dramatic uneven airborne scissor: Left knee high tucked, Right leg kicked out-forward awkwardly
        "LeftUpLeg": make_euler_gltf(pitch_deg=74.0, yaw_deg=22.0, roll_deg=22.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-106.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-30.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-12.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=34.0, yaw_deg=-18.0, roll_deg=-22.0),
        "RightLeg": make_euler_gltf(pitch_deg=-42.0),
        "RightFoot": make_euler_gltf(pitch_deg=-20.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-8.0),
        # Right arm flung HIGH upward-back from the failed grip yank!
        "RightShoulder": make_euler_gltf(pitch_deg=8.0, yaw_deg=16.0, roll_deg=-20.0),
        "RightArm": make_euler_gltf(pitch_deg=-26.0, yaw_deg=34.0, roll_deg=-64.0),
        "RightForeArm": make_euler_gltf(pitch_deg=-10.0, yaw_deg=44.0, roll_deg=-10.0),
        "RightHand": make_euler_gltf(pitch_deg=-16.0, yaw_deg=10.0, roll_deg=-12.0),
        # Left arm reaching wide-outward for balance (asymmetric mid-air scramble!)
        "LeftShoulder": make_euler_gltf(pitch_deg=-6.0, yaw_deg=-18.0, roll_deg=14.0),
        "LeftArm": make_euler_gltf(pitch_deg=14.0, yaw_deg=-36.0, roll_deg=28.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-8.0, yaw_deg=-32.0, roll_deg=8.0),
        "LeftHand": make_euler_gltf(pitch_deg=-14.0, yaw_deg=-12.0, roll_deg=10.0),
    }
    wd.update(build_hand_finger_deltas("Right", fist_w=0.05, spread_w=0.95))
    wd.update(build_hand_finger_deltas("Left", fist_w=0.05, spread_w=0.95))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def make_air_scramble_pose(rest_local, order, parents):
    """
    Beat 3 (`f28`): Niko twists his chest back toward the ground to regain orientation mid-fall.
    """
    hips_d = make_euler_gltf(pitch_deg=-6.0, yaw_deg=-16.0, roll_deg=-8.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=-2.0, yaw_deg=-4.0, roll_deg=-2.0),
        "Spine1": make_euler_gltf(pitch_deg=-2.0, yaw_deg=-4.0, roll_deg=-2.0),
        "Spine2": make_euler_gltf(pitch_deg=-2.0, yaw_deg=-3.0, roll_deg=-2.0),
        "Neck": make_euler_gltf(pitch_deg=16.0, yaw_deg=10.0, roll_deg=4.0),
        "Head": make_euler_gltf(pitch_deg=18.0, yaw_deg=12.0, roll_deg=4.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=56.0, yaw_deg=12.0, roll_deg=16.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-94.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-28.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-10.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=-4.0, yaw_deg=-12.0, roll_deg=-14.0),
        "RightLeg": make_euler_gltf(pitch_deg=-68.0),
        "RightFoot": make_euler_gltf(pitch_deg=-30.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-12.0),
        # Arms pull forward-outward to brace & spot the ground
        "RightShoulder": make_euler_gltf(pitch_deg=6.0, yaw_deg=14.0, roll_deg=-6.0),
        "RightArm": make_euler_gltf(pitch_deg=12.0, yaw_deg=30.0, roll_deg=-16.0),
        "RightForeArm": make_euler_gltf(pitch_deg=8.0, yaw_deg=54.0, roll_deg=6.0),
        "RightHand": make_euler_gltf(pitch_deg=-8.0, yaw_deg=6.0),
        "LeftShoulder": make_euler_gltf(pitch_deg=-6.0, yaw_deg=-14.0, roll_deg=6.0),
        "LeftArm": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-28.0, roll_deg=14.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-8.0, yaw_deg=-58.0, roll_deg=-6.0),
        "LeftHand": make_euler_gltf(pitch_deg=-8.0, yaw_deg=-6.0),
    }
    wd.update(build_hand_finger_deltas("Right", fist_w=0.20, spread_w=0.70))
    wd.update(build_hand_finger_deltas("Left", fist_w=0.20, spread_w=0.70))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def make_unsettled_fall_exit_pose(rest_local, order, parents):
    """
    Beat 4 (`f39`): Hasty, slightly crooked airborne fall stance ready for landing roll ukemi or HardLand!
    """
    hips_d = make_euler_gltf(pitch_deg=-14.0, yaw_deg=-4.0, roll_deg=-5.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=-4.0, yaw_deg=-2.0, roll_deg=-1.0),
        "Spine1": make_euler_gltf(pitch_deg=-4.0, yaw_deg=-2.0, roll_deg=-1.0),
        "Spine2": make_euler_gltf(pitch_deg=-3.0, yaw_deg=-1.0, roll_deg=-1.0),
        "Neck": make_euler_gltf(pitch_deg=18.0, yaw_deg=4.0),
        "Head": make_euler_gltf(pitch_deg=18.0, yaw_deg=4.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=48.0, yaw_deg=10.0, roll_deg=14.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-90.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-28.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-10.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-10.0, roll_deg=-12.0),
        "RightLeg": make_euler_gltf(pitch_deg=-72.0),
        "RightFoot": make_euler_gltf(pitch_deg=-30.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-12.0),
        "RightShoulder": make_euler_gltf(pitch_deg=6.0, yaw_deg=12.0, roll_deg=-4.0),
        "RightArm": make_euler_gltf(pitch_deg=18.0, yaw_deg=24.0, roll_deg=-8.0),
        "RightForeArm": make_euler_gltf(pitch_deg=8.0, yaw_deg=48.0, roll_deg=4.0),
        "RightHand": make_euler_gltf(pitch_deg=-6.0, yaw_deg=4.0),
        "LeftShoulder": make_euler_gltf(pitch_deg=-6.0, yaw_deg=-12.0, roll_deg=4.0),
        "LeftArm": make_euler_gltf(pitch_deg=-14.0, yaw_deg=-22.0, roll_deg=8.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-6.0, yaw_deg=-52.0, roll_deg=-4.0),
        "LeftHand": make_euler_gltf(pitch_deg=-6.0, yaw_deg=-4.0),
    }
    wd.update(build_hand_finger_deltas("Right", fist_w=0.25, spread_w=0.60))
    wd.update(build_hand_finger_deltas("Left", fist_w=0.25, spread_w=0.60))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def export_perfect_counter_slip():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()

    r_start, r_raw_q, _, _ = extract_mixamo_fbx(RESTRAIN_FBX, order, parents, rest_world, scale_factor, yaw_align_deg=0.0)
    idx_r45 = max(0, min(len(r_raw_q) - 1, 45 - r_start))
    restrain_f45 = r_raw_q[idx_r45]

    pose_strain = make_strain_break_pose(rest_local, order, parents, restrain_f45)
    pose_yank = make_grip_yank_pose(rest_local, order, parents)
    pose_slingshot = make_offbalance_slingshot_pose(rest_local, order, parents)
    pose_scramble = make_air_scramble_pose(rest_local, order, parents)
    pose_exit = make_unsettled_fall_exit_pose(rest_local, order, parents)

    frames_q = []
    frames_hips_pos = []
    frames_root = []

    for f in range(TOTAL_FRAMES):
        if f <= YANK_PEAK_FRAME:
            u = smootherstep01(float(f) / float(YANK_PEAK_FRAME))
            q_pose = slerp_pose_staggered(
                pose_strain,
                pose_yank,
                order,
                u_core=smoothstep01(u * 0.92),
                u_legs=smoothstep01(u * 0.85),
                u_head=smoothstep01(u * 1.05),
                u_arms=smoothstep01(u * 1.15),  # gripping arm snaps loose FIRST!
            )
            hips_y = AIR_HIPS_MODEL_Y + 0.035 * u
            hips_z = 0.04 * (1.0 - u)
            root_fwd = -0.05 * u
        elif f <= SLINGSHOT_FRAME:
            t = float(f - YANK_PEAK_FRAME) / float(SLINGSHOT_FRAME - YANK_PEAK_FRAME)
            u = smootherstep01(t)
            q_pose = slerp_pose_staggered(
                pose_yank,
                pose_slingshot,
                order,
                u_core=smoothstep01(u * 1.04),
                u_legs=smoothstep01(u * 0.96),
                u_head=smoothstep01(u * 0.90),
                u_arms=smoothstep01(u * 0.98),
            )
            hips_y = AIR_HIPS_MODEL_Y + 0.035 + 0.025 * math.sin(math.pi * t)
            hips_z = -0.03 * u
            root_fwd = -0.05 - 0.34 * u
        elif f <= SCRAMBLE_FRAME:
            t = float(f - SLINGSHOT_FRAME) / float(SCRAMBLE_FRAME - SLINGSHOT_FRAME)
            u = smootherstep01(t)
            q_pose = slerp_pose_staggered(
                pose_slingshot,
                pose_scramble,
                order,
                u_core=smoothstep01(u),
                u_legs=smoothstep01(u * 0.94),
                u_head=smoothstep01(u * 1.08),
                u_arms=smoothstep01(u * 0.96),
            )
            hips_y = AIR_HIPS_MODEL_Y + 0.035 - 0.020 * u
            hips_z = -0.03 * (1.0 - u)
            root_fwd = -0.39 - 0.14 * u
        else:
            t = float(f - SCRAMBLE_FRAME) / float(TOTAL_FRAMES - 1 - SCRAMBLE_FRAME)
            u = smootherstep01(t)
            q_pose = slerp_pose_staggered(
                pose_scramble,
                pose_exit,
                order,
                u_core=smoothstep01(u),
                u_legs=smoothstep01(u * 0.96),
                u_head=smoothstep01(u * 1.04),
                u_arms=smoothstep01(u * 0.94),
            )
            hips_y = AIR_HIPS_MODEL_Y + 0.015 - 0.015 * u
            hips_z = 0.0
            root_fwd = -0.53 - 0.08 * u

        frames_q.append(q_pose)
        frames_hips_pos.append(Vector((0.0, hips_y, hips_z)))
        frames_root.append((root_fwd, 0.0))

    # Strict per-bone quaternion hemisphere continuity
    for f in range(1, TOTAL_FRAMES):
        for bn in order:
            if frames_q[f][bn].dot(frames_q[f - 1][bn]) < 0.0:
                frames_q[f][bn] = -frames_q[f][bn]

    write_clip_json(
        OUT_JSON,
        "perfect-counter-slip",
        order,
        frames_q,
        frames_hips_pos,
        frames_root,
        cancel_frame=CANCEL_FRAME,
    )
    print(f"Exported {OUT_JSON}: {TOTAL_FRAMES}f ({(TOTAL_FRAMES - 1) / FPS:.4f}s @ 60fps), cancel={CANCEL_FRAME}.")


if __name__ == "__main__":
    export_perfect_counter_slip()
