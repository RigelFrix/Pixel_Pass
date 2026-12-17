"""
Retargets and converts `SourceFBX/Corkscrew Evade.fbx` (Mixamo 30fps, frames 15..33) into a
STANDING, non-falling anime Diagonal Forward Perfect Dodge (`dodge-step-fwd-diag.json`,
40f / 0.6500s @ 60fps, cancelFrame=20) on Niko's 65-bone refined all-quad rig (`Niko_Body.fbx`).

How it works:
  - Extracts the authentic Mixamo `Corkscrew Evade.fbx` corkscrew spin (`m15..m33`, chest-wrapped
    compact torso, pelvis-led slanted diagonal corkscrew rotation) via C1 cubic SO(3) splines.
  - Uses world-up swing-twist decomposition on Hips so the authentic fast 360-degree corkscrew
    yaw rotation is 100% preserved while the body slant is capped (~38 deg sleek bullet-graze lean)
    and smoothly uprighted across `f14..f22` instead of collapsing sideways onto the floor!
  - Transitions smoothly from the Mixamo airborne corkscrew legs into an athletic standing two-foot
    braking catch lunge (`f20..f26`, BOTH soles bisection-pinned flat at `Z=0.006 m`), then rises
    cleanly into exact `lock-idle.json[f00]` (`0.0000 deg` seam).
  - Native `Corkscrew Evade.fbx` leans/corkscrews Right (`+Z_g`), so `NikoJsonClipImporter` imports:
      * Unmirrored (`mirror: false`) -> `Niko_DodgeStepFwdDiagMirror` (Forward-Right `W+D+F`, curves Right away from left-flank bullet)
      * Sagittal mirror (`mirror: true`) -> `Niko_DodgeStepFwdDiag` (Forward-Left `W+A+F`, curves Left away from right-flank bullet)

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-dodge-step-fwd-diag.py
"""
import importlib.util
import math
import os
from mathutils import Quaternion, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(SCRIPT_DIR, ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
SRC_FBX_DIR = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX")

LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")
CORKSCREW_FBX = os.path.join(SRC_FBX_DIR, "Corkscrew Evade.fbx")
OUT_JSON = os.path.join(LOCAL_DATA, "dodge-step-fwd-diag.json")

_spec = importlib.util.spec_from_file_location("block_step_helpers", os.path.join(SCRIPT_DIR, "export-block-and-step.py"))
_mod = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_mod)

FPS = _mod.FPS
AX_YAW = _mod.AX_YAW
clamp = _mod.clamp
smoothstep = _mod.smoothstep
pchip_eval = _mod.pchip_eval
make_euler_gltf = _mod.make_euler_gltf
sample_cubic_so3 = _mod.sample_cubic_so3
slerp_q = _mod.slerp_q
load_rest_pose = _mod.load_rest_pose
load_clip_f0 = _mod.load_clip_f0
extract_mixamo_fbx = _mod.extract_mixamo_fbx
setup_niko_armature = _mod.setup_niko_armature
apply_pose_to_niko = _mod.apply_pose_to_niko
measure_soles = _mod.measure_soles
build_hand_finger_deltas = _mod.build_hand_finger_deltas
build_pose_from_deltas = _mod.build_pose_from_deltas
solve_dual_foot_knee = _mod.solve_dual_foot_knee
write_clip_json = _mod.write_clip_json


def cap_and_right_hips_tilt(q_hips, rest_hips_q, max_tilt_deg, upright_blend):
    """
    Decomposes Hips world-delta `d = q_hips @ rest_hips_q^-1` into world-up yaw twist + swing tilt:
      d = q_swing @ q_yaw
    Preserves 100% of the authentic corkscrew yaw spin (`q_yaw`), caps swing tilt to `max_tilt_deg`,
    and scales tilt by `(1 - upright_blend)` so Niko stays standing-slanted and rights cleanly onto
    his feet instead of falling sideways onto the ground!
    """
    d = (q_hips @ rest_hips_q.inverted()).normalized()
    # In glTF space, AX_YAW = (0, 1, 0) is world UP.
    # For d = q_swing @ q_yaw, twist around world UP is extracted from d's (w, y) components:
    # Actually `d = q_swing @ q_twist`: check `d_up = d @ (0,1,0) = q_swing @ (0,1,0)`.
    up_now = (d @ AX_YAW).normalized()
    dot_up = clamp(AX_YAW.dot(up_now), -1.0, 1.0)
    tilt_rad = math.acos(dot_up)
    if tilt_rad < 1e-5:
        return q_hips.copy()

    # Exact shortest-arc swing from world UP to up_now
    swing_axis = AX_YAW.cross(up_now)
    if swing_axis.length < 1e-6:
        swing_axis = Vector((1.0, 0.0, 0.0))
    else:
        swing_axis.normalize()

    q_swing = Quaternion(swing_axis, tilt_rad).normalized()
    q_yaw = (q_swing.inverted() @ d).normalized()

    target_tilt = min(tilt_rad, math.radians(max_tilt_deg)) * (1.0 - clamp(upright_blend, 0.0, 1.0))
    q_swing_new = Quaternion(swing_axis, target_tilt).normalized()
    d_new = (q_swing_new @ q_yaw).normalized()
    return (d_new @ rest_hips_q).normalized()


def extract_yaw_deg(q_hips, rest_hips_q):
    d = (q_hips @ rest_hips_q.inverted()).normalized()
    # Forward in glTF space is +X = (1, 0, 0)
    fwd = d @ Vector((1.0, 0.0, 0.0))
    return math.degrees(math.atan2(-fwd.z, fwd.x))


def export_standing_corkscrew_evade():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    lock_idle_q, lock_idle_hp = load_clip_f0(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])

    # Measure natural start heading of Corkscrew Evade.fbx around m17 so we yaw-align cleanly to 0 deg (+X_g)!
    f_start, raw_probe, _, _ = extract_mixamo_fbx(CORKSCREW_FBX, order, parents, rest_world, scale_factor, yaw_align_deg=0.0)
    # m17 is index (17 - f_start)
    idx17 = max(0, min(len(raw_probe) - 1, 17 - f_start))
    idx33 = max(0, min(len(raw_probe) - 1, 33 - f_start))
    y17 = extract_yaw_deg(raw_probe[idx17]["Hips"], rest_local["Hips"])
    y33 = extract_yaw_deg(raw_probe[idx33]["Hips"], rest_local["Hips"])
    # Align m17/m33 average heading dead-on 0 deg (+X_g) so entry and exit face squarely at the target!
    yaw_align = -0.5 * (y17 + y33)
    print(f"Corkscrew Evade raw heading: m17={y17:.1f}deg, m33={y33:.1f}deg -> yaw_align={yaw_align:.1f}deg")

    f_start, raw_q, _, raw_foot_z = extract_mixamo_fbx(CORKSCREW_FBX, order, parents, rest_world, scale_factor, yaw_align_deg=yaw_align)
    per_bone = {bn: [fq[bn] for fq in raw_q] for bn in order}

    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    # Standing two-foot athletic catch lunge (facing target 0 deg, slightly coiled right-leaning landing catch
    # matching the native Right-side Corkscrew Evade direction!)
    def pose_standing_catch(left_knee_deg):
        hips_d = make_euler_gltf(pitch_deg=-13.0, yaw_deg=-12.0, roll_deg=4.0)
        wd = {
            "Spine": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-4.0, roll_deg=2.0),
            "Spine1": make_euler_gltf(pitch_deg=-9.0, yaw_deg=-4.0, roll_deg=2.0),
            "Spine2": make_euler_gltf(pitch_deg=-8.0, yaw_deg=-3.0),
            "Neck": make_euler_gltf(pitch_deg=19.0, yaw_deg=10.0),
            "Head": make_euler_gltf(pitch_deg=21.0, yaw_deg=11.0),
            # Right lead catch leg planted forward-right; Left rear leg bisection-solved flat at Z=0.006m!
            "RightUpLeg": make_euler_gltf(pitch_deg=60.0, yaw_deg=-12.0, roll_deg=-16.0),
            "RightLeg": make_euler_gltf(pitch_deg=-74.0),
            "RightFoot": make_euler_gltf(pitch_deg=24.0, roll_deg=12.0),
            "RightToeBase": make_euler_gltf(pitch_deg=8.0),
            "LeftUpLeg": make_euler_gltf(pitch_deg=-18.0, yaw_deg=14.0, roll_deg=14.0),
            "LeftLeg": make_euler_gltf(pitch_deg=left_knee_deg),
            "LeftFoot": make_euler_gltf(pitch_deg=max(14.0, 26.0 - left_knee_deg * 0.50), roll_deg=-12.0),
            "LeftToeBase": make_euler_gltf(pitch_deg=10.0),
            # Compact counter-ready guard fists opening cleanly out of the chest-wrap corkscrew!
            "RightShoulder": make_euler_gltf(pitch_deg=12.0, yaw_deg=16.0),
            "RightArm": make_euler_gltf(pitch_deg=52.0, yaw_deg=40.0, roll_deg=36.0),
            "RightForeArm": make_euler_gltf(pitch_deg=14.0, yaw_deg=96.0, roll_deg=-18.0),
            "LeftShoulder": make_euler_gltf(pitch_deg=8.0, yaw_deg=12.0, roll_deg=-10.0),
            "LeftArm": make_euler_gltf(pitch_deg=20.0, yaw_deg=22.0, roll_deg=-48.0),
            "LeftForeArm": make_euler_gltf(pitch_deg=10.0, yaw_deg=-78.0, roll_deg=8.0),
        }
        wd.update(build_hand_finger_deltas("Right", fist_w=0.95))
        wd.update(build_hand_finger_deltas("Left", fist_w=0.92))
        return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)

    # Bisection solve LeftLeg knee flexion so LeftFoot and RightFoot touch the floor simultaneously!
    lo, hi = -85.0, -8.0
    for _ in range(18):
        mid = 0.5 * (lo + hi)
        q_try = pose_standing_catch(mid)
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_try, order, parents, 1.0, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        if lf_z < rf_z:
            hi = mid
        else:
            lo = mid
    lk_catch = 0.5 * (lo + hi)
    q_catch = pose_standing_catch(lk_catch)
    print(f"Standing corkscrew catch dual-foot solved LeftLeg knee={lk_catch:.1f}deg")

    # Intermediate "feet-whip-under" touchdown pose (f18..f22) so legs never kick skyward for a ground fall!
    def pose_standing_prep():
        hips_d = make_euler_gltf(pitch_deg=-18.0, yaw_deg=0.0, roll_deg=10.0)
        wd = {
            "Spine": make_euler_gltf(pitch_deg=-11.0, yaw_deg=0.0, roll_deg=5.0),
            "Spine1": make_euler_gltf(pitch_deg=-10.0, yaw_deg=0.0, roll_deg=4.0),
            "Spine2": make_euler_gltf(pitch_deg=-8.0, yaw_deg=0.0, roll_deg=3.0),
            "Neck": make_euler_gltf(pitch_deg=18.0, yaw_deg=0.0, roll_deg=-6.0),
            "Head": make_euler_gltf(pitch_deg=20.0, yaw_deg=0.0, roll_deg=-6.0),
            "RightUpLeg": make_euler_gltf(pitch_deg=52.0, yaw_deg=-10.0, roll_deg=-14.0),
            "RightLeg": make_euler_gltf(pitch_deg=-68.0),
            "RightFoot": make_euler_gltf(pitch_deg=12.0, roll_deg=10.0),
            "LeftUpLeg": make_euler_gltf(pitch_deg=-14.0, yaw_deg=10.0, roll_deg=12.0),
            "LeftLeg": make_euler_gltf(pitch_deg=-48.0),
            "LeftFoot": make_euler_gltf(pitch_deg=10.0, roll_deg=-10.0),
            # Still compact chest-wrapped guard unwinding into catch!
            "RightShoulder": make_euler_gltf(pitch_deg=10.0, yaw_deg=14.0),
            "RightArm": make_euler_gltf(pitch_deg=44.0, yaw_deg=44.0, roll_deg=36.0),
            "RightForeArm": make_euler_gltf(pitch_deg=12.0, yaw_deg=106.0, roll_deg=-14.0),
            "LeftShoulder": make_euler_gltf(pitch_deg=8.0, yaw_deg=-14.0),
            "LeftArm": make_euler_gltf(pitch_deg=34.0, yaw_deg=-36.0, roll_deg=-38.0),
            "LeftForeArm": make_euler_gltf(pitch_deg=10.0, yaw_deg=-98.0, roll_deg=12.0),
        }
        wd.update(build_hand_finger_deltas("Right", fist_w=0.95))
        wd.update(build_hand_finger_deltas("Left", fist_w=0.95))
        return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)

    q_prep = pose_standing_prep()

    # Non-linear time map from output 60fps frames (0..39) to Mixamo 30fps source indices (0-indexed from f_start=1):
    #   f00..f04: snappy coil launch (m15..m19)
    #   f04..f21: BLAZING FAST authentic Mixamo slanted corkscrew spin (m19..m33 = 14 source frames in 17 out frames / 0.283s!)
    #   f21..f26: crisp standing two-foot catch lunge (`q_catch`)
    #   f26..f39: smooth coiled rise back to `lock-idle.json[f00]`
    src_map_keys = [
        (0.0,  15.0 - f_start),
        (3.5,  18.5 - f_start),
        (7.5,  22.5 - f_start),
        (12.0, 26.5 - f_start),
        (16.5, 30.2 - f_start),
        (20.5, 33.0 - f_start),
        (39.0, 33.0 - f_start),
    ]

    # Forward diagonal travel (~2.60 m = 1.20 glTF units along StepDir), concentrated across airborne corkscrew f03..f22
    fwd_dist_gltf = 1.20
    travel_keys = [
        (0.0,  0.000),
        (3.0,  0.040),
        (8.0,  0.420),
        (13.5, 0.770),
        (19.0, 0.945),
        (23.5, 1.000),
        (39.0, 1.000),
    ]

    # Low athletic corkscrew hover (0.145 m peak, lands squarely on feet at f20!)
    air_keys = [
        (0.0,  0.000),
        (3.5,  0.000),
        (7.5,  0.115),
        (11.5, 0.145),
        (16.0, 0.090),
        (20.0, 0.000),
        (39.0, 0.000),
    ]

    # Smooth ballistic airborne hipY curve (meters) during f05..f19 so hipY never dips when feet tuck/cross!
    air_hip_keys = [
        (0.0,  1.102),
        (3.0,  0.975),
        (6.5,  1.215),
        (10.5, 1.255),
        (14.5, 1.205),
        (18.0, 1.115),
        (21.0, 0.995),
        (23.5, 0.935),
    ]

    # Legs & upper-body groups for progressive standing-landing takeover so Niko NEVER falls!
    leg_bones = {
        "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase",
        "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase",
    }

    n_out = 40  # lastFrame=39 / 0.6500s @ 60fps
    frames_q, frames_hp, frames_root = [], [], []
    prev_hips_q = lock_idle_q["Hips"].copy()

    for f in range(n_out):
        t = float(f)
        src_idx = clamp(pchip_eval(src_map_keys, t), 0.0, float(len(raw_q) - 1))
        q_mocap = {bn: sample_cubic_so3(per_bone[bn], src_idx) for bn in order}

        # 1. Keep the corkscrew STANDING: cap Hips swing tilt to <= 36 deg during peak spin,
        #    and smoothly right the body upright across f11..f20 so Niko lands cleanly standing on his feet!
        upright_t = smoothstep(11.0, 19.5, t)
        q_mocap["Hips"] = cap_and_right_hips_tilt(
            q_mocap["Hips"], rest_local["Hips"], max_tilt_deg=36.0, upright_blend=upright_t * 0.78
        )

        # 2. Prevent raw Mixamo legs from kicking skyward at m28..m33 (f12..f20):
        #    smoothly guide legs from the Mixamo airborne tuck -> q_prep (feet whipping under hips) -> q_catch!
        leg_prep_w = smoothstep(11.5, 17.0, t) * (1.0 - smoothstep(18.0, 22.0, t))
        if leg_prep_w > 1e-4:
            for bn in leg_bones:
                q_mocap[bn] = slerp_q(q_mocap[bn], q_prep[bn], 0.88 * leg_prep_w)

        # 3. Blend cleanly across the full animation lifecycle (zero flat-hold pause at catch!):
        #    - f00..f03: LockIdle -> Mocap corkscrew launch
        #    - f03..f17: Pure upright-capped Mixamo Corkscrew Evade (pelvis-led slanted 360 spin!)
        #    - f17..f23.5: Smooth blend into grounded dual-foot standing catch lunge (`q_catch`)
        #    - f23.5..f39: Smooth living coiled rise from `q_catch` -> `lock-idle.json[f00]`
        if t <= 23.5:
            w_in = smoothstep(0.0, 3.0, t)
            w_catch = smoothstep(16.5, 23.5, t)
            q_f = {}
            for bn in order:
                q_stage = slerp_q(lock_idle_q[bn], q_mocap[bn], w_in)
                if bn == "Hips" and w_catch > 1e-4:
                    qc = q_catch[bn].copy()
                    if prev_hips_q.dot(qc) < 0.0:
                        qc = -qc
                    qs = q_stage.copy()
                    if prev_hips_q.dot(qs) < 0.0:
                        qs = -qs
                    q_f[bn] = qs.slerp(qc, w_catch).normalized()
                else:
                    q_f[bn] = slerp_q(q_stage, q_catch[bn], w_catch)
        else:
            w_idle = smoothstep(23.5, float(n_out - 1), t)
            q_f = {}
            for bn in order:
                if bn == "Hips":
                    qc = q_catch[bn].copy()
                    qi = lock_idle_q[bn].copy()
                    if prev_hips_q.dot(qc) < 0.0:
                        qc = -qc
                    if qc.dot(qi) < 0.0:
                        qi = -qi
                    q_f[bn] = qc.slerp(qi, w_idle).normalized()
                else:
                    q_f[bn] = slerp_q(q_catch[bn], lock_idle_q[bn], w_idle)

        if prev_hips_q.dot(q_f["Hips"]) < 0.0:
            q_f["Hips"] = -q_f["Hips"]
        prev_hips_q = q_f["Hips"].copy()

        # Grounded frames (f00..f04 and f20..f39) pin lowest sole flat at Z=0.006 m;
        # Airborne corkscrew frames (f04..f20) follow smooth ballistic hipY parabola (with >= 0.025 m sole clearance)!
        air_blend = smoothstep(3.5, 6.0, t) * (1.0 - smoothstep(18.0, 21.0, t))
        nom_z = lock_idle_hp.y * scale_factor
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_f, order, parents, nom_z, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        sole_pin_z = nom_z + (0.0060 - min(lf_z, rf_z))
        ballistic_z = max(pchip_eval(air_hip_keys, t), sole_pin_z + 0.025)
        pin_z = sole_pin_z * (1.0 - air_blend) + ballistic_z * air_blend
        if f == 0 or f == n_out - 1:
            pin_z = lock_idle_hp.y * scale_factor

        prog = pchip_eval(travel_keys, t)
        frames_q.append(q_f)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((fwd_dist_gltf * prog, 0.0))

    write_clip_json(OUT_JSON, "dodgeStepFwdDiag", order, frames_q, frames_hp, frames_root, cancel_frame=20)


if __name__ == "__main__":
    export_standing_corkscrew_evade()
