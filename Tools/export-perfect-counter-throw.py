"""
Authors and exports Niko's stylistic Diagonal-Spin Aerial Perfect Counterattack animation
(`perfect-counter-throw.json`, 56f / 0.9167s @ 60fps, catchFrame=4, releaseFrame=34, cancelFrame=46)
on Niko's 65-bone refined all-quad rig (`Niko_Body.fbx`).

Zero-Magnetism Diagonal Accelerating Wind-Up Choreography:
  - Incoming bullet flies straight along `-X_g` past Niko's LEFT flank (`-Z_g`).
  - `f00..f04` (`catchFrame=4`): Continuous non-braking side-slip RIGHT (`+Z_g`) off the bullet's
    flight line, sweeping the cupped `SourceFBX/Restrain.fbx` f45 RightHand onto the bullet's
    INNER SIDE FACE at `f04` (`+154 deg`, already rotating at `21 deg/f` — ZERO stop on grab!).
  - `f04..f34` (30f / 0.500s): Accelerating 2.5+ turn (`940 deg`, `21 -> 41 deg/f`) CCW wind-up
    spin on a stylized **32-deg DIAGONAL** aerial plane (`q_tilt(roll +32 deg, pitch +12 deg)`):
    soaring high on the left swing and swooping low on the right swing while Niko counter-leans
    harder into the centrifugal pull as rotational speed builds toward the throw!
  - `f34..f36` (`releaseFrame=34` + 2f living emphasis): Explosive forehand whip-throw straight
    back down `+X_g` at peak wind-up velocity.
  - `f36..f55` (`cancelFrame=46`): Unified same-plane aerial kickback recoil (`f36..f44`) settling
    smoothly into suspended mid-air exit (`f44..f55`, zero overhead arms, zero standing pose).

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-perfect-counter-throw.py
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
RECOVERY_POSE_REF_JSON = os.path.join(LOCAL_DATA, "counter-recovery-pose-ref.json")
OUT_JSON = os.path.join(LOCAL_DATA, "perfect-counter-throw.json")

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

TOTAL_FRAMES = 50       # 49 intervals / 60fps = 0.8167s
CATCH_FRAME = 4         # Crisp high-contrast flank catch at +154 deg (-Z flank, moving -X)
RELEASE_FRAME = 28      # Readable accelerating 1.5-turn diagonal swing -> user's exact throwing pose!
CANCEL_FRAME = 40       # Early recovery cancel opens once recoil settles cleanly in mid-air
AIR_HIPS_MODEL_Y = 0.56 # 0.56 * 2.155 = 1.21m world (clean clearance for stylized diagonal swing)

RIGHT_HAND_AND_FINGERS = [
    "RightHand",
    "RightHandThumb1", "RightHandThumb2", "RightHandThumb3",
    "RightHandIndex1", "RightHandIndex2", "RightHandIndex3",
    "RightHandMiddle1", "RightHandMiddle2", "RightHandMiddle3",
    "RightHandRing1", "RightHandRing2", "RightHandRing3",
    "RightHandPinky1", "RightHandPinky2", "RightHandPinky3",
]

RIGHT_FINGERS_ONLY = RIGHT_HAND_AND_FINGERS[1:]


def smoothstep01(t):
    u = clamp(t, 0.0, 1.0)
    return u * u * (3.0 - 2.0 * u)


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


def rotate_pose_diagonal_spin(q_pose, yaw_deg, plane_roll_deg, plane_pitch_deg):
    """
    Rotates Hips around a tilted DIAGONAL spin axis (`q_plane @ q_yaw`):
      - `plane_roll_deg` (+32 deg around +X) tilts the spin plane diagonally (high on -Z left flank,
        swooping low on +Z right flank) while preserving EXACT horizontal +-X tangency at catch/release!
      - `plane_pitch_deg` (+12 deg around +Z) adds subtle 3D depth tilt (dipping behind, soaring in front)
        so the diagonal halo reads explosively from our 45.71-deg orthographic gameplay camera!
    """
    out = dict(q_pose)
    q_plane = make_euler_gltf(pitch_deg=plane_pitch_deg, roll_deg=plane_roll_deg)
    q_yaw = make_euler_gltf(yaw_deg=yaw_deg)
    out["Hips"] = (q_plane @ q_yaw @ q_pose["Hips"]).normalized()
    return out


def make_centrifugal_spin_local_pose(rest_local, order, parents, restrain_f45, spin_u, catch_blend=0.0):
    """
    Body-frame aerial slingshot pose (before diagonal spin rotation) that progressively tightens
    and leans deeper into the centrifugal pull as wind-up speed accelerates (`spin_u: 0 -> 1`):
      - Right arm extends straight outward radially along body +Z so the cupped `Restrain.fbx` f45
        palm rides flush on the projectile's INNER SIDE FACE across the full 2.5-turn diagonal halo!
      - Torso leans progressively harder opposite the orbiting projectile (`roll -20 -> -34 deg`)
        to sell the intensifying wind-up force!
      - Tucked/scissored airborne legs pull tighter & sleeker as angular velocity accelerates!
    """
    # Progressive wind-up intensification: starts open & readable on catch, tightens & leans harder into peak whip!
    wind = smoothstep01(spin_u)
    wave = math.sin(math.pi * 4.0 * spin_u)
    tilt_roll = -20.0 - 14.0 * wind + 4.0 * catch_blend
    tilt_pitch = -15.0 - 8.0 * wind - 4.0 * wave + 5.0 * catch_blend

    hips_d = make_euler_gltf(pitch_deg=tilt_pitch, yaw_deg=0.0, roll_deg=tilt_roll)
    wd = {
        # Torso counter-leans gracefully away from the heavy orbiting projectile and winds up tighter
        "Spine": make_euler_gltf(pitch_deg=-2.5 - 1.5 * wind, yaw_deg=4.0 + 4.0 * wind, roll_deg=-3.5 - 2.0 * wind),
        "Spine1": make_euler_gltf(pitch_deg=-2.5 - 1.5 * wind, yaw_deg=6.0 + 5.0 * wind, roll_deg=-3.5 - 2.0 * wind),
        "Spine2": make_euler_gltf(pitch_deg=-2.0 - 1.0 * wind, yaw_deg=7.0 + 5.0 * wind, roll_deg=-2.5 - 1.5 * wind),
        # Head tracks cleanly through the diagonal spin
        "Neck": make_euler_gltf(pitch_deg=10.0 + 4.0 * wind, yaw_deg=-8.0, roll_deg=10.0 + 4.0 * wind),
        "Head": make_euler_gltf(pitch_deg=10.0 + 4.0 * wind, yaw_deg=-10.0, roll_deg=10.0 + 4.0 * wind),
        # Stylistic aerodynamic mid-air legs (tuck tighter & sleeker as wind-up accelerates!)
        "RightUpLeg": make_euler_gltf(pitch_deg=56.0 + 16.0 * wind + 6.0 * wave, yaw_deg=-12.0, roll_deg=-14.0 - 6.0 * wind),
        "RightLeg": make_euler_gltf(pitch_deg=-90.0 - 14.0 * wind),
        "RightFoot": make_euler_gltf(pitch_deg=-34.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-12.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=-20.0 - 12.0 * wind - 6.0 * wave, yaw_deg=16.0, roll_deg=22.0 + 6.0 * wind),
        "LeftLeg": make_euler_gltf(pitch_deg=-60.0 - 20.0 * wind),
        "LeftFoot": make_euler_gltf(pitch_deg=-38.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-14.0),
        # Right arm extended FULL-LENGTH WIDE radially outward along the diagonal swing plane!
        # Wide open arm silhouette (+0.78m reach) makes catch -> swing unmistakably readable at 1x zoom!
        "RightShoulder": make_euler_gltf(pitch_deg=3.0, yaw_deg=4.0 + 4.0 * wind, roll_deg=4.0 + 2.0 * wind),
        "RightArm": make_euler_gltf(pitch_deg=6.0 + 6.0 * wind, yaw_deg=2.0 + 6.0 * catch_blend, roll_deg=28.0 + 12.0 * wind),
        "RightForeArm": make_euler_gltf(pitch_deg=2.0, yaw_deg=4.0 + 8.0 * catch_blend, roll_deg=2.0),
        # Left arm flared cleanly opposite on catch for wide readability, tucking tighter as swing accelerates!
        "LeftShoulder": make_euler_gltf(pitch_deg=-8.0, yaw_deg=-14.0 - 6.0 * wind),
        "LeftArm": make_euler_gltf(pitch_deg=-24.0 - 14.0 * wind, yaw_deg=-20.0 - 12.0 * wind, roll_deg=-22.0 - 16.0 * wind),
        "LeftForeArm": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-58.0 - 32.0 * wind, roll_deg=12.0),
    }
    wd.update(build_hand_finger_deltas("Left", fist_w=0.95, spread_w=0.0))
    pose = build_pose_from_deltas(rest_local, order, parents, wd, hips_d)
    pose = apply_bone_subset(pose, restrain_f45, RIGHT_HAND_AND_FINGERS, 1.0)
    return pose


def make_throw_release_pose(rest_local, order, parents):
    """
    Beat 3 (`f34` — EXPLOSIVE FOREHAND SLINGSHOT WHIP-THROW RELEASE!):
    Unleashes all 2.5 turns of diagonal wind-up momentum straight down `+X_g`!
    """
    hips_d = make_euler_gltf(pitch_deg=-28.0, yaw_deg=14.0, roll_deg=-14.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=-8.0, yaw_deg=12.0, roll_deg=-5.0),
        "Spine1": make_euler_gltf(pitch_deg=-10.0, yaw_deg=14.0, roll_deg=-5.0),
        "Spine2": make_euler_gltf(pitch_deg=-8.0, yaw_deg=14.0, roll_deg=-3.0),
        "Neck": make_euler_gltf(pitch_deg=20.0, yaw_deg=-24.0),
        "Head": make_euler_gltf(pitch_deg=22.0, yaw_deg=-26.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=62.0, yaw_deg=-12.0, roll_deg=-14.0),
        "RightLeg": make_euler_gltf(pitch_deg=-82.0),
        "RightFoot": make_euler_gltf(pitch_deg=-32.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-12.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=-34.0, yaw_deg=14.0, roll_deg=18.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-30.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-38.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-14.0),
        "RightShoulder": make_euler_gltf(pitch_deg=18.0, yaw_deg=28.0),
        "RightArm": make_euler_gltf(pitch_deg=84.0, yaw_deg=12.0, roll_deg=8.0),
        "RightForeArm": make_euler_gltf(pitch_deg=4.0, yaw_deg=8.0, roll_deg=-4.0),
        "RightHand": make_euler_gltf(pitch_deg=-16.0, yaw_deg=6.0, roll_deg=-6.0),
        "LeftShoulder": make_euler_gltf(pitch_deg=-14.0, yaw_deg=-22.0),
        "LeftArm": make_euler_gltf(pitch_deg=-44.0, yaw_deg=-34.0, roll_deg=-44.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-12.0, yaw_deg=-94.0, roll_deg=16.0),
    }
    wd.update(build_hand_finger_deltas("Right", fist_w=0.0, spread_w=1.0))
    wd.update(build_hand_finger_deltas("Left", fist_w=0.95, spread_w=0.0))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def make_throw_follow_recoil_pose(rest_local, order, parents):
    """
    Beat 4 (`f44` — COHERENT SAME-PLANE AERIAL RECOIL!):
    Directly evolves out of `make_throw_release_pose` in the same forward-angled aerial plane.
    """
    hips_d = make_euler_gltf(pitch_deg=-14.0, yaw_deg=26.0, roll_deg=-14.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=-2.0, yaw_deg=10.0, roll_deg=-3.0),
        "Spine1": make_euler_gltf(pitch_deg=-2.0, yaw_deg=12.0, roll_deg=-3.0),
        "Spine2": make_euler_gltf(pitch_deg=-1.0, yaw_deg=10.0, roll_deg=-2.0),
        "Neck": make_euler_gltf(pitch_deg=12.0, yaw_deg=-26.0),
        "Head": make_euler_gltf(pitch_deg=12.0, yaw_deg=-26.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=68.0, yaw_deg=-12.0, roll_deg=-14.0),
        "RightLeg": make_euler_gltf(pitch_deg=-94.0),
        "RightFoot": make_euler_gltf(pitch_deg=-32.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-12.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=-26.0, yaw_deg=14.0, roll_deg=18.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-52.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-38.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-14.0),
        "RightShoulder": make_euler_gltf(pitch_deg=10.0, yaw_deg=24.0),
        "RightArm": make_euler_gltf(pitch_deg=28.0, yaw_deg=34.0, roll_deg=44.0),
        "RightForeArm": make_euler_gltf(pitch_deg=12.0, yaw_deg=42.0, roll_deg=10.0),
        "RightHand": make_euler_gltf(pitch_deg=-10.0, yaw_deg=6.0, roll_deg=6.0),
        "LeftShoulder": make_euler_gltf(pitch_deg=-14.0, yaw_deg=-20.0),
        "LeftArm": make_euler_gltf(pitch_deg=-42.0, yaw_deg=-32.0, roll_deg=-42.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-12.0, yaw_deg=-84.0, roll_deg=14.0),
    }
    wd.update(build_hand_finger_deltas("Right", fist_w=0.05, spread_w=0.95))
    wd.update(build_hand_finger_deltas("Left", fist_w=0.85, spread_w=0.05))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def make_aerial_exit_pose(rest_local, order, parents):
    """
    Beat 5 (`f55` — COHERENT SUSPENDED AERIAL EXIT POSE!):
    Direct continuation of `make_throw_follow_recoil_pose` in the same forward-angled aerial plane.
    """
    hips_d = make_euler_gltf(pitch_deg=-16.0, yaw_deg=16.0, roll_deg=-10.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=-4.0, yaw_deg=6.0, roll_deg=-2.0),
        "Spine1": make_euler_gltf(pitch_deg=-4.0, yaw_deg=6.0, roll_deg=-2.0),
        "Spine2": make_euler_gltf(pitch_deg=-3.0, yaw_deg=6.0, roll_deg=-1.0),
        "Neck": make_euler_gltf(pitch_deg=14.0, yaw_deg=-16.0),
        "Head": make_euler_gltf(pitch_deg=14.0, yaw_deg=-16.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=62.0, yaw_deg=-12.0, roll_deg=-14.0),
        "RightLeg": make_euler_gltf(pitch_deg=-96.0),
        "RightFoot": make_euler_gltf(pitch_deg=-32.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-12.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=-22.0, yaw_deg=14.0, roll_deg=18.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-74.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-36.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-14.0),
        "RightShoulder": make_euler_gltf(pitch_deg=8.0, yaw_deg=16.0),
        "RightArm": make_euler_gltf(pitch_deg=38.0, yaw_deg=24.0, roll_deg=36.0),
        "RightForeArm": make_euler_gltf(pitch_deg=12.0, yaw_deg=34.0, roll_deg=8.0),
        "RightHand": make_euler_gltf(pitch_deg=-6.0, yaw_deg=4.0),
        "LeftShoulder": make_euler_gltf(pitch_deg=-12.0, yaw_deg=-16.0),
        "LeftArm": make_euler_gltf(pitch_deg=-34.0, yaw_deg=-26.0, roll_deg=-40.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-72.0, roll_deg=12.0),
    }
    wd.update(build_hand_finger_deltas("Right", fist_w=0.14, spread_w=0.75))
    wd.update(build_hand_finger_deltas("Left", fist_w=0.60, spread_w=0.25))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def eval_spin_angle_deg(f):
    """
    Single C2-continuous readable accelerating 1.5-turn (`580 deg`) diagonal swing across `f00..f28`:
      - `f00..f04`: Fast, crisp, readable side-catch entry (`+88 -> +154 deg`, `~16-17 deg/f`, ZERO stop!).
      - `f04..f14` (first half-turn, `17 -> 23 deg/f`): Crystal-clear wide diagonal catch-to-backswing so
        the player's eye unmistakably reads "caught on the side -> swinging it wide around!"
      - `f14..f28` (accelerating wind-up turn, `23 -> 32 deg/f`): Smoothly whips up to peak speed right
        into `+734 deg` (`+14 deg mod 360`) -> user's exact throwing pose at `f28`!
    """
    df = float(f) - float(CATCH_FRAME)
    span = float(RELEASE_FRAME - CATCH_FRAME)  # 24.0 frames
    # f=4 -> 154 deg (slope 17.5 deg/f), f=28 -> 734 deg (= +14 deg mod 360, slope 30.8 deg/f)
    return 154.0 + 17.5 * df + (160.0 / (span * span)) * (df * df)


def eval_diagonal_plane_tilt_deg(f):
    """
    Returns `(plane_roll_deg, plane_pitch_deg)` defining a clean, readable 26-deg diagonal swing plane:
      - Enters near level at `f00..f04` (`roll +5 deg, pitch +2 deg`) so the incoming horizontal
        bullet latches cleanly onto the outstretched palm with ZERO vertical snap!
      - Tilts cleanly into a bold, readable **26-deg DIAGONAL** swing plane (`roll +26 deg, pitch +10 deg`:
        high on the left swing, swooping low on the right swing) without inverting/blurring the silhouette!
      - Flattens cleanly out of the diagonal right into user's throwing pose at `f28`!
    """
    ramp_in = smoothstep01((float(f) - 1.5) / 6.5)
    ramp_out = 1.0 - smoothstep01((float(f) - 23.0) / 5.0)
    env = ramp_in * ramp_out
    plane_roll = 5.0 * (1.0 - env) + 26.0 * env
    plane_pitch = 2.0 * (1.0 - env) + 10.0 * env
    if f > 23:
        u_end = smoothstep01((float(f) - 23.0) / 5.0)
        plane_roll *= (1.0 - u_end)
        plane_pitch *= (1.0 - u_end)
    return plane_roll, plane_pitch


def write_counter_clip_json(path, name, order, frames_q, frames_hips_pos, frames_root):
    write_clip_json(
        path,
        name,
        order,
        frames_q,
        frames_hips_pos,
        frames_root,
        cancel_frame=CANCEL_FRAME,
    )
    with open(path, "r", encoding="utf-8") as fh:
        payload = json.load(fh)
    payload["catchFrame"] = CATCH_FRAME
    payload["releaseFrame"] = RELEASE_FRAME
    with open(path, "w", encoding="utf-8") as fh:
        json.dump(payload, fh, separators=(",", ":"))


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


def load_user_throw_pose(order, rest_local):
    """Loads the user's exact authored Blender throwing release pose from `counter-recovery-pose-ref.json`."""
    with open(RECOVERY_POSE_REF_JSON, "r", encoding="utf-8") as fh:
        data = json.load(fh)
    bones_q = data.get("bonesLocalQ", {})
    pose = {}
    for bn in order:
        arr = bones_q.get(bn)
        if arr is not None and len(arr) == 4:
            pose[bn] = Quaternion((arr[3], arr[0], arr[1], arr[2])).normalized()
        else:
            pose[bn] = rest_local[bn].copy()
    print(f"Loaded user throwing pose from {RECOVERY_POSE_REF_JSON} ({len(bones_q)} bones).")
    return pose


def slerp_pose_staggered(pose_a, pose_b, order, u_core, u_legs, u_head, u_arms):
    """Smooth overlapping-action transition: torso leads, legs follow, head tracks, arms settle last."""
    out = slerp_pose(pose_a, pose_b, order, u_core)
    out = apply_bone_subset(out, slerp_pose(pose_a, pose_b, order, u_legs), LEG_BONES, 1.0)
    out = apply_bone_subset(out, slerp_pose(pose_a, pose_b, order, u_head), HEAD_BONES, 1.0)
    out = apply_bone_subset(out, slerp_pose(pose_a, pose_b, order, u_arms), ARM_BONES, 1.0)
    return out


def export_perfect_counter_throw():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()

    # 1. Extract exact cupped open-palm RightHand + 15 fingers from Restrain.fbx frame 45
    r_start, r_raw_q, _, _ = extract_mixamo_fbx(RESTRAIN_FBX, order, parents, rest_world, scale_factor, yaw_align_deg=0.0)
    idx_r45 = max(0, min(len(r_raw_q) - 1, 45 - r_start))
    restrain_f45 = r_raw_q[idx_r45]
    print(f"Loaded Restrain.fbx frame 45 (index={idx_r45}, f_start={r_start}) for cupped flank-grab palm.")

    # 2. User's EXACT live Blender pose as throw release (`f34`) -> same-plane aerial recoil (`f44`) -> aerial exit (`f55`)
    pose_release = load_user_throw_pose(order, rest_local)
    pose_recoil = make_throw_follow_recoil_pose(rest_local, order, parents)
    pose_aerial_exit = make_aerial_exit_pose(rest_local, order, parents)

    frames_q = []
    frames_hips_pos = []
    frames_root = []

    for f in range(TOTAL_FRAMES):
        if f <= RELEASE_FRAME:
            yaw_deg = eval_spin_angle_deg(f)
            plane_roll, plane_pitch = eval_diagonal_plane_tilt_deg(f)
            u_spin = clamp((f - float(CATCH_FRAME)) / float(RELEASE_FRAME - CATCH_FRAME), 0.0, 1.0)
            catch_blend = 1.0 - smoothstep01((f - 2.0) / 5.0)

            q_local_spin = make_centrifugal_spin_local_pose(rest_local, order, parents, restrain_f45, u_spin, catch_blend)
            q_pose = rotate_pose_diagonal_spin(q_local_spin, yaw_deg, plane_roll, plane_pitch)

            if f >= 23:
                # Smooth 5-frame explosive diagonal whip-out straight into user's EXACT throwing pose at f28!
                u_rel = smoothstep01((f - 23.0) / 5.0)
                u_fing = smoothstep01((f - 26.0) / 2.0)
                q_pose = slerp_pose(q_pose, pose_release, order, u_rel)
                q_pose = apply_bone_subset(q_pose, restrain_f45, RIGHT_FINGERS_ONLY, 1.0 - u_fing)
                q_pose = apply_bone_subset(q_pose, pose_release, RIGHT_FINGERS_ONLY, u_fing)

            hips_y = AIR_HIPS_MODEL_Y + 0.03 * math.sin(math.pi * (f / float(RELEASE_FRAME)))
            root_fwd = 0.08 * (f / float(RELEASE_FRAME))

        elif f <= 30:
            # 2-frame living throw-release emphasis (f28..f30) showcasing user's exact throwing pose!
            u_hold = (f - 28.0) / 2.0
            q_pose = slerp_pose(pose_release, pose_recoil, order, 0.08 * u_hold)
            hips_y = AIR_HIPS_MODEL_Y + 0.005 * u_hold
            root_fwd = 0.08 - 0.04 * u_hold

        elif f <= 38:
            # Smooth overlapping aerial kickback recoil (f30..f38) absorbing the throw force!
            t_rec = (f - 30.0) / 8.0
            q_start = slerp_pose(pose_release, pose_recoil, order, 0.08)
            q_pose = slerp_pose_staggered(
                q_start,
                pose_recoil,
                order,
                u_core=smoothstep01(t_rec),
                u_legs=smoothstep01(t_rec * 1.06),
                u_head=smoothstep01(t_rec * 0.96),
                u_arms=smoothstep01(t_rec * 0.92),
            )
            hips_y = AIR_HIPS_MODEL_Y + 0.005 + 0.025 * math.sin(math.pi * t_rec)
            root_fwd = 0.04 - 0.42 * smoothstep01(t_rec)

        else:
            # Smooth staggered settle (f38..f49) into matching suspended aerial exit pose!
            t_set = (f - 38.0) / 11.0
            q_pose = slerp_pose_staggered(
                pose_recoil,
                pose_aerial_exit,
                order,
                u_core=smoothstep01(t_set * 1.10),
                u_legs=smoothstep01((t_set - 0.04) / 0.90),
                u_head=smoothstep01((t_set - 0.04) / 0.92),
                u_arms=smoothstep01((t_set - 0.08) / 0.92),
            )
            hips_y = AIR_HIPS_MODEL_Y + 0.005 * (1.0 - smoothstep01(t_set)) - 0.015 * smoothstep01(t_set)
            root_fwd = -0.38 - 0.12 * smoothstep01(t_set)

        frames_q.append(q_pose)
        frames_hips_pos.append(Vector((0.0, hips_y, 0.0)))
        frames_root.append([round(root_fwd, 4), 0.0])

    write_counter_clip_json(
        OUT_JSON,
        "Niko_PerfectCounterThrow",
        order,
        frames_q,
        frames_hips_pos,
        frames_root,
    )
    print(f"Done! Exported {OUT_JSON} ({TOTAL_FRAMES}f / {(TOTAL_FRAMES - 1) / FPS:.4f}s @ 60fps, catch={CATCH_FRAME}, release={RELEASE_FRAME}, cancel={CANCEL_FRAME})")


if __name__ == "__main__":
    export_perfect_counter_throw()
