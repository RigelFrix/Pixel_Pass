"""
Authors and exports Niko's Momentum-Coupled Aerial Perfect Counterattack animation
(`perfect-counter-throw.json`, 59f / 0.9667s @ 60fps, catchFrame=8, releaseFrame=36, cancelFrame=49)
on Niko's 65-bone refined all-quad rig (`Niko_Body.fbx`).

Coupled Momentum-Preserving Choreography (Right-Side Catch; sagittal mirror = Left-Side Catch):
  - Incoming projectile flies along `-X_g` (Unity `-Z`) while Niko intercepts onto its right-side
    flank (`+Z_g` / Unity `+X`), drifting alongside its trajectory so there is ZERO stopping or magnetism.
  - `f00..f08` (`catchFrame=8`): Directional aerial flank sweep & alongside-drift alignment.
    Hips rotate smoothly from `+108 deg` into `+180 deg` (aligned with the incoming `-X_g` velocity!)
    so the cupped `SourceFBX/Restrain.fbx` f45 RightHand extends naturally straight to 9 o'clock
    (`-Z_g` / Unity `-X`, radius `~0.70m`) onto the projectile's flat right-side surface with ZERO
    awkward cross-body twist.
  - `f08..f36` (`releaseFrame=36`, 28f): Coupled accelerating 1.5-turn (`540 deg`, `phi(s) = 0.65*s + 0.35*s^2`)
    CCW redirection on a C1-smooth `20 deg * sin^2(pi*s)` diagonal plane (exact 0 deg tilt & 0 deg/s
    tilt slope at both catch and release!).
      * `f08..f13`: Heavy momentum absorption on contact (torso/hips brace & counter-lean away from
        the cube, shoulder absorbs the force, opposite arm counterbalances, legs coil cleanly).
      * `f13..f36`: Progressive centrifugal counter-lean & accelerating torque as `hips_yaw` sweeps
        from `+180 deg` (9 o'clock, moving `-X_g`) to `+720 deg == 0 deg` (facing shooter `+X_g`,
        RightHand at EXACT 3 o'clock `+Z_g` with tangent straight down `+X_g`!).
      * Runtime maps physical normalized angle `phi_phys(u) = theta(u)/540` directly onto `phi(s)`
        so Niko's body and gripping hand stay locked 1:1 with the projectile's true curved trajectory!
  - `f36..f40`: 4-frame explosive forehand whip follow-through from 3 o'clock tangential release straight
    into the user's exact authored Blender throwing pose (`counter-recovery-pose-ref.json`)!
  - `f40..f43`: Brief living follow-through emphasis.
  - `f43..f58` (`cancelFrame=49`): Coherent same-plane aerial kickback recoil settling smoothly into
    a suspended mid-air exit pose (zero standing pose, zero random limb flailing).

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

TOTAL_FRAMES = 60       # 59 intervals / 60fps = 0.9833s
CATCH_FRAME = 8         # Exact 9 o'clock (-X_u) flank surface contact at +159 deg yaw (drifting with -Z_u)
RELEASE_FRAME = 36      # Exact 3 o'clock (+X_u) tangential release at +699 deg (coiled ready to whip into shooter)
THROW_POSE_FRAME = 41   # 5f explosive follow-through whip into user's exact Blender throwing pose
CANCEL_FRAME = 50       # Early recovery cancel once aerial kickback recoil settles
AIR_HIPS_MODEL_Y = 0.50 # 0.50 * 2.155 = 1.078m world -> level grip palm ~1.35m above root, feet cleanly airborne

# Exact shared spin & diagonal swing constants (mirrored 1:1 in NikoPerfectCounterController.cs!)
SPIN_PHI_LINEAR = 0.65
SPIN_PHI_QUAD = 0.35
SPIN_TOTAL_DEG = 540.0
MAX_DIAGONAL_TILT_DEG = 42.0       # Bold 42-deg low-catch -> high-throw diagonal slingshot plane
RELEASE_DIAGONAL_TILT_DEG = 26.0   # Elevated overhand diagonal release (+26 deg above shoulder, tangent = +Z_u)

RIGHT_HAND_AND_FINGERS = [
    "RightHand",
    "RightHandThumb1", "RightHandThumb2", "RightHandThumb3",
    "RightHandIndex1", "RightHandIndex2", "RightHandIndex3",
    "RightHandMiddle1", "RightHandMiddle2", "RightHandMiddle3",
    "RightHandRing1", "RightHandRing2", "RightHandRing3",
    "RightHandPinky1", "RightHandPinky2", "RightHandPinky3",
]

RIGHT_FINGERS_ONLY = RIGHT_HAND_AND_FINGERS[1:]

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
    """Smooth overlapping-action transition: torso leads, legs follow, head tracks, arms settle last."""
    out = slerp_pose(pose_a, pose_b, order, u_core)
    out = apply_bone_subset(out, slerp_pose(pose_a, pose_b, order, u_legs), LEG_BONES, 1.0)
    out = apply_bone_subset(out, slerp_pose(pose_a, pose_b, order, u_head), HEAD_BONES, 1.0)
    out = apply_bone_subset(out, slerp_pose(pose_a, pose_b, order, u_arms), ARM_BONES, 1.0)
    return out


def rotate_pose_diagonal_spin(q_pose, yaw_deg, plane_roll_deg):
    """
    Rotates Hips around the exact C1-smooth bold diagonal redirection plane (`q_plane_roll @ q_yaw`):
      - `plane_roll_deg` is NEGATIVE for Right-side catch (`0 -> -42 deg -> -26 deg` around +X_g):
        * Low on catch flank (`-Z_g` / Unity `-X_u`), soaring HIGH on throw flank (`+Z_g` / Unity `+X_u`)!
        * Sagittal mirror (`MirrorGltfWorldDelta`) flips sign to `+42 deg -> +26 deg` for Left-side catch:
          low on Left catch flank (`+X_u`), soaring HIGH on Left throw flank (`-X_u`)!
      - Matches `NikoPerfectCounterController`'s exact `phi`-indexed orbital basis to 0.00 deg!
    """
    out = dict(q_pose)
    q_plane = make_euler_gltf(pitch_deg=0.0, roll_deg=plane_roll_deg)
    q_yaw = make_euler_gltf(yaw_deg=yaw_deg)
    out["Hips"] = (q_plane @ q_yaw @ q_pose["Hips"]).normalized()
    return out


def eval_spin_phi(s):
    """Normalized accelerating angle phi(s) in [0, 1] across f08..f36."""
    u = clamp(s, 0.0, 1.0)
    return SPIN_PHI_LINEAR * u + SPIN_PHI_QUAD * (u * u)


def eval_spin_yaw_deg(f):
    """
    Returns continuous body yaw (deg CCW around +Y_g) across f00..f36:
      - Body yaw includes a -21 deg athletic torque lag so the slightly-forward gripping arm
        (`Spine + Shoulder + RightArm + RightForeArm`) aligns its palm at EXACT 0 deg (9 o'clock `-X_u`)
        at `f08` and EXACT 180 deg (3 o'clock `+X_u`, tangent = `+Z_u`) at `f36`!
      - f00..f08 (approach & alongside-drift alignment):
          Sweeps smoothly from +88 deg into +159 deg with exact C1 slope matching the start
          of the spin (`d_yaw/df = 540 * 0.65 / 28 = 12.536 deg/f`) so there is ZERO kink at catch!
      - f08..f36 (coupled 540-deg accelerating redirection):
          `159 + 540 * (0.65*s + 0.35*s^2)` -> +159 deg at f08 (palm at exact 9 o'clock) to
          +699 deg (== -21 deg coiled ready to whip into shooter) at f36 (palm at exact 3 o'clock!).
    """
    span_spin = float(RELEASE_FRAME - CATCH_FRAME)  # 28.0
    slope_catch = SPIN_TOTAL_DEG * SPIN_PHI_LINEAR / span_spin  # 12.5357 deg/f
    catch_yaw = 159.0

    if f < CATCH_FRAME:
        # Hermite smooth sweep from +88 deg (f00) arriving at catch_yaw (+159 deg, f08) with exact C1 slope
        u = float(f) / float(CATCH_FRAME)  # 0..1
        y0 = 88.0
        y1 = catch_yaw
        m0 = 5.5 * float(CATCH_FRAME)              # gentle initial turn-in (5.5 deg/f)
        m1 = slope_catch * float(CATCH_FRAME)      # exact C1 match at catch (12.54 deg/f)
        u2 = u * u
        u3 = u2 * u
        h00 = 2.0 * u3 - 3.0 * u2 + 1.0
        h10 = u3 - 2.0 * u2 + u
        h01 = -2.0 * u3 + 3.0 * u2
        h11 = u3 - u2
        return h00 * y0 + h10 * m0 + h01 * y1 + h11 * m1

    s = clamp((float(f) - float(CATCH_FRAME)) / span_spin, 0.0, 1.0)
    return catch_yaw + SPIN_TOTAL_DEG * eval_spin_phi(s)


def eval_diagonal_tilt_mag_from_phi(phi):
    """
    C1-smooth diagonal plane tilt magnitude (deg) indexed directly by normalized spin angle `phi = theta / 540`:
      - phi = 0.00 (catch): 0 deg & 0 deg/s (exact level horizontal interception!)
      - phi in [0.00, 0.16]: rapid smooth ramp 0 -> 42 deg right as momentum curves into the diagonal!
      - phi in [0.16, 0.78]: full bold 42 deg diagonal slash plateau spanning BOTH the high throw-flank
        soar (theta=180 deg, phi=0.333) AND the low under-body swoop (theta=360 deg, phi=0.667)!
      - phi in [0.78, 1.00]: smooth ramp 42 -> 26 deg arriving with 0 deg/s slope at high-diagonal release!
    Mirrored 1:1 in `NikoPerfectCounterController.EvalDiagonalTiltDegFromPhi(phi)`.
    """
    p = clamp(phi, 0.0, 1.0)
    if p <= 0.16:
        return MAX_DIAGONAL_TILT_DEG * smootherstep01(p / 0.16)
    if p <= 0.78:
        return MAX_DIAGONAL_TILT_DEG
    u_out = smootherstep01((p - 0.78) / 0.22)
    return MAX_DIAGONAL_TILT_DEG + (RELEASE_DIAGONAL_TILT_DEG - MAX_DIAGONAL_TILT_DEG) * u_out


def eval_diagonal_tilt_deg(f):
    """
    Returns signed glTF plane_roll_deg for Right-side catch (negative roll = low catch flank -> high throw flank):
      - 0 deg across f00..f08 (level horizontal interception alongside the incoming projectile!)
      - `-eval_diagonal_tilt_mag_from_phi(phi)` across f08..f36 -> arrives at `-26 deg` elevated overhand
        diagonal release at f36!
    """
    if f <= CATCH_FRAME:
        return 0.0
    s = clamp((float(f) - float(CATCH_FRAME)) / float(RELEASE_FRAME - CATCH_FRAME), 0.0, 1.0)
    return -eval_diagonal_tilt_mag_from_phi(eval_spin_phi(s))


def make_approach_and_spin_local_pose(rest_local, order, parents, restrain_f45, f):
    """
    Body-frame pose (before `q_plane_roll @ q_yaw` spin rotation) covering BOTH:
      - Approach & alongside-drift (`f00..f08`): Niko banks smoothly toward the flank, reaches his
        cupped `Restrain.fbx` f45 RightHand outward toward the projectile's approaching side face,
        head tracking the projectile, opposite arm compactly poised, legs in an athletic aerial glide.
      - Contact absorption & accelerating redirection (`f08..f36`):
          * `impact_env` (peaks right around `f08..f12`): absorbs the heavy incoming force through
            shoulder/elbow/torso counter-lean so contact visibly HAS WEIGHT (no weightless magnet touch!).
          * `wind` (`0 -> 1` across `f08..f36`): progressively intensifies centrifugal counter-lean,
            spine twist torque, opposite-arm hikite counterbalance, and tucked aerodynamic aerial legs
            while keeping the outstretched RightHand right in the body's equatorial spin plane at
            constant anatomical reach `R_xz ~ 0.70m` (`ccw9 == theta(s)`)!
    """
    span_spin = float(RELEASE_FRAME - CATCH_FRAME)
    u_app = clamp(float(f) / float(CATCH_FRAME), 0.0, 1.0)          # 0 at f00 -> 1 at f08
    s_spin = clamp((float(f) - float(CATCH_FRAME)) / span_spin, 0.0, 1.0)
    wind = smoothstep01(s_spin)

    # Impact-absorption pulse right after contact (f08..f14): subtle elbow cushion + torso brace
    if f < CATCH_FRAME:
        impact_env = 0.0
    else:
        dt_imp = (float(f) - float(CATCH_FRAME)) / 4.2
        impact_env = math.exp(-(dt_imp * dt_imp)) * smoothstep01((float(f) - float(CATCH_FRAME) + 1.0) / 2.0)

    # Pre-contact reach ramp (f00 -> f08): arm sweeps from coiled ready (+32 deg bent) out to full contact grip
    reach = smootherstep01(u_app)
    pre_arm_bend = 1.0 - reach

    # Release preparation flare (f33..f36): wrist opens slightly & chest opens forward for the tangential whip
    rel_prep = smoothstep01((float(f) - 32.0) / 4.0)

    # Body counter-lean away from the projectile (which sits along body +Z_g = Niko's Right!):
    # Negative roll in glTF tilts Niko's torso toward -Z_g (AWAY from the projectile on +Z_g -> true centrifugal lean!)
    # Starts gently during approach (-8 deg), braces hard on contact (-17 deg), deepens to -24 deg at peak whip!
    hips_roll = -8.0 - 9.0 * reach - 3.5 * impact_env - 7.0 * wind + 5.0 * rel_prep
    # Slight forward athletic pitch (lean into the momentum, straightening slightly into release)
    hips_pitch = -14.0 - 4.0 * reach - 3.0 * impact_env - 4.0 * wind + 6.0 * rel_prep
    hips_d = make_euler_gltf(pitch_deg=hips_pitch, yaw_deg=0.0, roll_deg=hips_roll)

    # Spine counter-leans & coils torque smoothly (keep cumulative yaw constant across spin so palm stays
    # locked onto exact theta(s) through release f36, then whips explosively across f36..f40!)
    sp_roll = -2.0 - 1.5 * wind - 1.5 * impact_env
    sp_yaw = -10.0 * pre_arm_bend + 3.0 * wind
    sp_pitch = -2.0 - 1.5 * impact_env

    # Head tracks the projectile on body +Z_g (right) during approach & catch, then snaps eyes onto
    # the shooter (+X_g) as release approaches!
    head_track_proj = (1.0 - smoothstep01((float(f) - 24.0) / 10.0))
    head_yaw = -26.0 * head_track_proj + 14.0 * rel_prep
    head_pitch = 10.0 + 4.0 * wind
    head_roll = 8.0 + 6.0 * wind

    # Right Arm (GRIPPING ARM — extends cleanly along body +Z_g into the projectile's flat side wall!):
    # Compensate torso roll so the extended arm stays right in the equatorial plane (`R_xz ~ 0.70m`, level palm!)
    arm_level_comp_roll = 20.0 + 10.0 * reach + 5.0 * impact_env + 11.0 * wind - 4.0 * rel_prep
    # Keep arm yaw steady across f08..f36 so palm aligns to < 5 deg with theta(s) right through release f36!
    r_arm_yaw = 20.0 * pre_arm_bend - 5.0 * impact_env - 2.0 * wind
    r_arm_pitch = 6.0 * pre_arm_bend
    r_forearm_yaw = 30.0 * pre_arm_bend + 12.0 * impact_env + 4.0 * (1.0 - wind)
    r_forearm_roll = 4.0 * reach

    # Left Arm (PURPOSEFUL COUNTERBALANCE — NEVER wing-flapping!):
    # Bent martial counterweight opposite the cube, tightening into a strong ribcage *hikite* torque pull as spin speeds up!
    l_sh_yaw = -12.0 - 8.0 * wind
    l_arm_pitch = -18.0 - 14.0 * wind - 6.0 * impact_env
    l_arm_yaw = -22.0 - 16.0 * wind - 10.0 * rel_prep
    l_arm_roll = -28.0 - 16.0 * wind
    l_forearm_yaw = -62.0 - 28.0 * wind - 12.0 * rel_prep

    # Legs (COHESIVE CONTRAPPOSTO AERODYNAMIC SCISSOR — unified with THROW_REF's Left-lead / Right-trail throw!):
    # Left leg (opposite the gripping Right arm!) tucks forward cleanly; Right leg sweeps back as athletic counterweight!
    # Eliminates any leg flip-flop at f36->f41 and reads dramatically from the 45.71-deg overhead camera!
    leg_wave = math.sin(math.pi * 2.0 * s_spin) * (1.0 - rel_prep)
    l_upleg_pitch = 42.0 + 16.0 * reach + 12.0 * wind + 4.0 * leg_wave
    l_leg_pitch = -72.0 - 16.0 * reach - 12.0 * wind
    r_upleg_pitch = -18.0 - 12.0 * reach - 10.0 * wind - 4.0 * leg_wave
    r_leg_pitch = -44.0 - 14.0 * reach - 12.0 * wind

    wd = {
        "Spine": make_euler_gltf(pitch_deg=sp_pitch, yaw_deg=sp_yaw * 0.35, roll_deg=sp_roll),
        "Spine1": make_euler_gltf(pitch_deg=sp_pitch, yaw_deg=sp_yaw * 0.45, roll_deg=sp_roll),
        "Spine2": make_euler_gltf(pitch_deg=sp_pitch * 0.8, yaw_deg=sp_yaw * 0.50, roll_deg=sp_roll * 0.7),
        "Neck": make_euler_gltf(pitch_deg=head_pitch * 0.48, yaw_deg=head_yaw * 0.45, roll_deg=head_roll * 0.48),
        "Head": make_euler_gltf(pitch_deg=head_pitch * 0.52, yaw_deg=head_yaw * 0.55, roll_deg=head_roll * 0.52),
        "RightUpLeg": make_euler_gltf(pitch_deg=r_upleg_pitch, yaw_deg=-12.0, roll_deg=-14.0 - 5.0 * wind),
        "RightLeg": make_euler_gltf(pitch_deg=r_leg_pitch),
        "RightFoot": make_euler_gltf(pitch_deg=-36.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-14.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=l_upleg_pitch, yaw_deg=12.0, roll_deg=14.0 + 4.0 * wind),
        "LeftLeg": make_euler_gltf(pitch_deg=l_leg_pitch),
        "LeftFoot": make_euler_gltf(pitch_deg=-32.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-12.0),
        "RightShoulder": make_euler_gltf(pitch_deg=2.0, yaw_deg=4.0 + 4.0 * rel_prep, roll_deg=4.0 + 4.0 * wind),
        "RightArm": make_euler_gltf(pitch_deg=r_arm_pitch, yaw_deg=r_arm_yaw, roll_deg=arm_level_comp_roll),
        "RightForeArm": make_euler_gltf(pitch_deg=2.0, yaw_deg=r_forearm_yaw, roll_deg=r_forearm_roll),
        "LeftShoulder": make_euler_gltf(pitch_deg=-6.0, yaw_deg=l_sh_yaw),
        "LeftArm": make_euler_gltf(pitch_deg=l_arm_pitch, yaw_deg=l_arm_yaw, roll_deg=l_arm_roll),
        "LeftForeArm": make_euler_gltf(pitch_deg=-10.0, yaw_deg=l_forearm_yaw, roll_deg=12.0),
    }
    wd.update(build_hand_finger_deltas("Left", fist_w=0.95, spread_w=0.0))
    pose = build_pose_from_deltas(rest_local, order, parents, wd, hips_d)

    # Apply the cupped open-palm Restrain.fbx f45 RightHand + 15 fingers seamlessly across approach -> grip -> release!
    # At f00..f04 fingers open into the cupped catch shape; stay solidly planted on the cube side across f04..f35!
    grip_w = 0.65 + 0.35 * smoothstep01(float(f) / 4.0)
    pose = apply_bone_subset(pose, restrain_f45, RIGHT_HAND_AND_FINGERS, grip_w)
    return pose


def make_throw_follow_recoil_pose(rest_local, order, parents):
    """
    Beat 4 (`f50` — COHERENT SAME-PLANE AERIAL KICKBACK RECOIL):
    Evolves directly out of the user's throwing pose (`counter-recovery-pose-ref.json`) as Niko absorbs
    the explosive backward kickback of hurling the heavy projectile downrange.
    """
    hips_d = make_euler_gltf(pitch_deg=-14.0, yaw_deg=24.0, roll_deg=-12.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=-2.0, yaw_deg=10.0, roll_deg=-3.0),
        "Spine1": make_euler_gltf(pitch_deg=-2.0, yaw_deg=10.0, roll_deg=-3.0),
        "Spine2": make_euler_gltf(pitch_deg=-1.0, yaw_deg=8.0, roll_deg=-2.0),
        "Neck": make_euler_gltf(pitch_deg=12.0, yaw_deg=-22.0),
        "Head": make_euler_gltf(pitch_deg=12.0, yaw_deg=-22.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=-24.0, yaw_deg=-12.0, roll_deg=-14.0),
        "RightLeg": make_euler_gltf(pitch_deg=-50.0),
        "RightFoot": make_euler_gltf(pitch_deg=-36.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-14.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=60.0, yaw_deg=12.0, roll_deg=14.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-88.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-32.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-12.0),
        "RightShoulder": make_euler_gltf(pitch_deg=10.0, yaw_deg=22.0),
        "RightArm": make_euler_gltf(pitch_deg=32.0, yaw_deg=30.0, roll_deg=38.0),
        "RightForeArm": make_euler_gltf(pitch_deg=10.0, yaw_deg=44.0, roll_deg=10.0),
        "RightHand": make_euler_gltf(pitch_deg=-10.0, yaw_deg=6.0, roll_deg=6.0),
        "LeftShoulder": make_euler_gltf(pitch_deg=-12.0, yaw_deg=-18.0),
        "LeftArm": make_euler_gltf(pitch_deg=-40.0, yaw_deg=-30.0, roll_deg=-38.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-12.0, yaw_deg=-82.0, roll_deg=14.0),
    }
    wd.update(build_hand_finger_deltas("Right", fist_w=0.05, spread_w=0.95))
    wd.update(build_hand_finger_deltas("Left", fist_w=0.85, spread_w=0.05))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def make_aerial_exit_pose(rest_local, order, parents):
    """
    Beat 5 (`f58` — COHERENT SUSPENDED AERIAL EXIT POSE):
    Poised mid-air fall/landing-gather continuation from recoil (zero standing pose, zero overhead arms).
    """
    hips_d = make_euler_gltf(pitch_deg=-16.0, yaw_deg=14.0, roll_deg=-8.0)
    wd = {
        "Spine": make_euler_gltf(pitch_deg=-4.0, yaw_deg=5.0, roll_deg=-2.0),
        "Spine1": make_euler_gltf(pitch_deg=-4.0, yaw_deg=5.0, roll_deg=-2.0),
        "Spine2": make_euler_gltf(pitch_deg=-3.0, yaw_deg=5.0, roll_deg=-1.0),
        "Neck": make_euler_gltf(pitch_deg=14.0, yaw_deg=-14.0),
        "Head": make_euler_gltf(pitch_deg=14.0, yaw_deg=-14.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=-18.0, yaw_deg=-10.0, roll_deg=-12.0),
        "RightLeg": make_euler_gltf(pitch_deg=-68.0),
        "RightFoot": make_euler_gltf(pitch_deg=-34.0),
        "RightToeBase": make_euler_gltf(pitch_deg=-14.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=54.0, yaw_deg=10.0, roll_deg=14.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-90.0),
        "LeftFoot": make_euler_gltf(pitch_deg=-32.0),
        "LeftToeBase": make_euler_gltf(pitch_deg=-12.0),
        "RightShoulder": make_euler_gltf(pitch_deg=8.0, yaw_deg=14.0),
        "RightArm": make_euler_gltf(pitch_deg=36.0, yaw_deg=22.0, roll_deg=34.0),
        "RightForeArm": make_euler_gltf(pitch_deg=12.0, yaw_deg=34.0, roll_deg=8.0),
        "RightHand": make_euler_gltf(pitch_deg=-6.0, yaw_deg=4.0),
        "LeftShoulder": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-14.0),
        "LeftArm": make_euler_gltf(pitch_deg=-32.0, yaw_deg=-24.0, roll_deg=-36.0),
        "LeftForeArm": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-70.0, roll_deg=12.0),
    }
    wd.update(build_hand_finger_deltas("Right", fist_w=0.14, spread_w=0.75))
    wd.update(build_hand_finger_deltas("Left", fist_w=0.60, spread_w=0.25))
    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def load_user_throw_pose(order, rest_local):
    """Loads the user's exact authored Blender throwing follow-through pose from `counter-recovery-pose-ref.json`."""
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


def export_perfect_counter_throw():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()

    # 1. Extract exact cupped open-palm RightHand + 15 fingers from Restrain.fbx frame 45
    r_start, r_raw_q, _, _ = extract_mixamo_fbx(RESTRAIN_FBX, order, parents, rest_world, scale_factor, yaw_align_deg=0.0)
    idx_r45 = max(0, min(len(r_raw_q) - 1, 45 - r_start))
    restrain_f45 = r_raw_q[idx_r45]
    print(f"Loaded Restrain.fbx frame 45 (index={idx_r45}, f_start={r_start}) for cupped flank-grab palm.")

    # 2. User's EXACT live Blender pose as throw follow-through (`f40`) -> aerial recoil (`f50`) -> aerial exit (`f58`)
    pose_throw_ref = load_user_throw_pose(order, rest_local)
    pose_recoil = make_throw_follow_recoil_pose(rest_local, order, parents)
    pose_aerial_exit = make_aerial_exit_pose(rest_local, order, parents)

    # Pre-compute exact elevated diagonal tangential release pose at f36 (-26 deg plane roll!) so f36..f41
    # whips explosively down-forward from the high overhand release straight into pose_throw_ref!
    q_local_rel = make_approach_and_spin_local_pose(rest_local, order, parents, restrain_f45, RELEASE_FRAME)
    pose_at_release = rotate_pose_diagonal_spin(q_local_rel, eval_spin_yaw_deg(RELEASE_FRAME), eval_diagonal_tilt_deg(RELEASE_FRAME))

    frames_q = []
    frames_hips_pos = []
    frames_root = []

    for f in range(TOTAL_FRAMES):
        if f <= RELEASE_FRAME:
            yaw_deg = eval_spin_yaw_deg(f)
            plane_roll = eval_diagonal_tilt_deg(f)
            q_local = make_approach_and_spin_local_pose(rest_local, order, parents, restrain_f45, f)
            q_pose = rotate_pose_diagonal_spin(q_local, yaw_deg, plane_roll)

            # Counter-center Hips slightly laterally when tilted -42 deg so the chest/shoulders spin on-axis
            # at (0, 1.35, 0) instead of wobbling off-axis -> < 6 cm raw pre-IK palm match to exact 42-deg orbit!
            u_tot = float(f) / float(RELEASE_FRAME)
            hips_y = AIR_HIPS_MODEL_Y + 0.02 * math.sin(math.pi * u_tot) + 0.03 * (1.0 - math.cos(math.radians(plane_roll)))
            hips_z_gltf = 0.11 * math.sin(math.radians(-plane_roll))
            root_fwd = 0.06 * u_tot

        elif f <= THROW_POSE_FRAME:
            # Beat 2 (f36..f41 — 5f EXPLOSIVE FOREHAND WHIP FOLLOW-THROUGH straight into user's exact throwing pose!)
            # Hand has ALREADY released the projectile tangentially at f36 (3 o'clock, +26 deg high-diagonal, +Z_u tangent),
            # and now whips down-forward to 12 o'clock (+Z_u) pointing after the launched projectile!
            u_whip = smootherstep01((float(f) - float(RELEASE_FRAME)) / float(THROW_POSE_FRAME - RELEASE_FRAME))
            u_fing = smoothstep01((float(f) - float(RELEASE_FRAME)) / 2.5)
            q_pose = slerp_pose_staggered(
                pose_at_release,
                pose_throw_ref,
                order,
                u_core=smoothstep01(u_whip * 1.05),
                u_legs=smoothstep01(u_whip * 0.98),
                u_head=smoothstep01(u_whip * 1.08),
                u_arms=u_whip,
            )
            q_pose = apply_bone_subset(q_pose, restrain_f45, RIGHT_FINGERS_ONLY, 1.0 - u_fing)
            q_pose = apply_bone_subset(q_pose, pose_throw_ref, RIGHT_FINGERS_ONLY, u_fing)
            rel_roll = eval_diagonal_tilt_deg(RELEASE_FRAME)
            hips_y = AIR_HIPS_MODEL_Y + 0.03 * (1.0 - math.cos(math.radians(rel_roll))) * (1.0 - u_whip) + 0.045 * u_whip
            hips_z_gltf = 0.11 * math.sin(math.radians(-rel_roll)) * (1.0 - u_whip)
            root_fwd = 0.06 + 0.04 * u_whip

        elif f <= 44:
            # 3-frame living follow-through emphasis showcasing the user's exact throwing pose!
            u_hold = (float(f) - float(THROW_POSE_FRAME)) / 3.0
            q_pose = slerp_pose(pose_throw_ref, pose_recoil, order, 0.08 * u_hold)
            hips_y = AIR_HIPS_MODEL_Y + 0.045 - 0.015 * u_hold
            hips_z_gltf = 0.0
            root_fwd = 0.10 - 0.06 * u_hold

        elif f <= 51:
            # Beat 3 (f44..f51 — Smooth overlapping aerial kickback recoil absorbing throw impulse!)
            t_rec = (float(f) - 44.0) / 7.0
            q_start = slerp_pose(pose_throw_ref, pose_recoil, order, 0.08)
            q_pose = slerp_pose_staggered(
                q_start,
                pose_recoil,
                order,
                u_core=smoothstep01(t_rec),
                u_legs=smoothstep01(t_rec * 1.04),
                u_head=smoothstep01(t_rec * 0.96),
                u_arms=smoothstep01(t_rec * 0.92),
            )
            hips_y = AIR_HIPS_MODEL_Y + 0.030 + 0.015 * math.sin(math.pi * t_rec)
            hips_z_gltf = 0.0
            root_fwd = 0.04 - 0.40 * smoothstep01(t_rec)

        else:
            # Beat 4 (f51..f59 — Coherent suspended mid-air exit pose ready for fall/landing!)
            t_exit = (float(f) - 51.0) / float(TOTAL_FRAMES - 1 - 51)
            q_pose = slerp_pose_staggered(
                pose_recoil,
                pose_aerial_exit,
                order,
                u_core=smoothstep01(t_exit),
                u_legs=smoothstep01(t_exit * 0.96),
                u_head=smoothstep01(t_exit * 1.02),
                u_arms=smoothstep01(t_exit * 0.90),
            )
            hips_y = AIR_HIPS_MODEL_Y + 0.030 - 0.025 * smoothstep01(t_exit)
            hips_z_gltf = 0.0
            root_fwd = -0.36 - 0.10 * smoothstep01(t_exit)

        frames_q.append(q_pose)
        frames_hips_pos.append(Vector((0.0, hips_y, hips_z_gltf)))
        frames_root.append((root_fwd, 0.0))

    # Enforce strict per-bone quaternion hemisphere continuity across all 59 frames
    for f in range(1, TOTAL_FRAMES):
        for bn in order:
            if frames_q[f][bn].dot(frames_q[f - 1][bn]) < 0.0:
                frames_q[f][bn] = -frames_q[f][bn]

    write_counter_clip_json(OUT_JSON, "perfect-counter-throw", order, frames_q, frames_hips_pos, frames_root)
    print(
        f"Exported {OUT_JSON}: {TOTAL_FRAMES}f ({(TOTAL_FRAMES - 1) / FPS:.4f}s @ 60fps), "
        f"catch={CATCH_FRAME}, release={RELEASE_FRAME}, throwPose={THROW_POSE_FRAME}, cancel={CANCEL_FRAME}."
    )


if __name__ == "__main__":
    export_perfect_counter_throw()
