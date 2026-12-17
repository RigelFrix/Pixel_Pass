"""
Authors Niko's stylized Perfect Skid variant (`dodge-skid-alt.json`, 79f / 1.3000s @ 60fps,
cancelFrame=10) built directly from the user's live Blender pose (`user-skid-alt-pose.json`),
with controlled anime exaggeration, staggered whip entry, living friction-brake settle,
dual-foot flat ground lock (Z=0.006m), and exact `lock-idle.json[f00]` seams.

Matches `dodge-skid.json` duration (1.3000s), cancelFrame (10), and explosive 2.55 m
ground-skid root travel curve so `MoveDodgeController` can randomly select between
`DodgeSkid` (one-hand-down low skid) and `DodgeSkidAlt` (lean-back drift skid) + mirrors!

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-dodge-skid-alt.py
"""
import importlib.util
import json
import math
import os
from mathutils import Quaternion, Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(SCRIPT_DIR, ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")

LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")
USER_POSE_JSON = os.path.join(LOCAL_DATA, "user-skid-alt-pose.json")
OUT_JSON = os.path.join(LOCAL_DATA, "dodge-skid-alt.json")

_spec = importlib.util.spec_from_file_location("lean_back_helpers", os.path.join(SCRIPT_DIR, "export-dodge-lean-back.py"))
_mod = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_mod)

FPS = _mod.FPS
clamp = _mod.clamp
smoothstep = _mod.smoothstep
make_euler_gltf = _mod.make_euler_gltf
apply_world_overlays = _mod.apply_world_overlays
build_hand_finger_quats = _mod.build_hand_finger_quats
bl_q_to_gltf = _mod.bl_q_to_gltf
q_to_gltf_arr = _mod.q_to_gltf_arr
slerp_q = _mod.slerp_q
load_rest_pose = _mod.load_rest_pose
load_clip_f0 = _mod.load_clip_f0
setup_niko_armature = _mod.setup_niko_armature
apply_pose_to_niko = _mod.apply_pose_to_niko
measure_soles = _mod.measure_soles


def load_user_blender_pose_as_gltf(order, parents, rest_world):
    with open(USER_POSE_JSON, "r", encoding="utf-8") as f:
        data = json.load(f)
    rest_w = data["rest_w"]
    pose_w = data["pose_w"]

    gltf_w = {}
    for cn in order:
        if cn in pose_w and cn in rest_w:
            rw = Quaternion(rest_w[cn]).normalized()
            pw = Quaternion(pose_w[cn]).normalized()
            d_bl = (pw @ rw.inverted()).normalized()
            d_gltf = bl_q_to_gltf(d_bl)
            gltf_w[cn] = (d_gltf @ rest_world[cn]).normalized()
        else:
            gltf_w[cn] = rest_world[cn].copy()

    q_loc = {}
    for cn in order:
        p = parents[cn]
        q_loc[cn] = (gltf_w[p].inverted() @ gltf_w[cn]).normalized() if (p and p in gltf_w) else gltf_w[cn].copy()
    return q_loc


def export_dodge_skid_alt():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    lock_idle_q, lock_idle_hp = load_clip_f0(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])
    q_user = load_user_blender_pose_as_gltf(order, parents, rest_world)

    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    # Check base user pose sole heights
    apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_user, order, parents, 0.90, deps)
    lf0, rf0, hz0 = measure_soles(arm, bmap)
    print(f"Base user pose on Niko rig: LFootZ={lf0:.4f}, RFootZ={rf0:.4f}, diff={abs(lf0-rf0):.4f}m")

    # Stylized splayed surfing/brake fingers for anime readability (without breaking the user's hand angles)
    open_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.0, spread_w=0.92)
    open_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.0, spread_w=0.92)
    fist_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.60, spread_w=0.20)
    fist_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.60, spread_w=0.20)

    # Build the exaggerated peak skid pose directly on top of q_user:
    # - Keeps BOTH soles dead-flat on the floor (Hips pitch/roll = 0!)
    # - Deepens the signature Matrix lean-back spine arch (+21 deg extra!) & fierce chin-tuck glare
    # - Slightly widens/lowers the staggered skid legs for extra power & orthographic weight
    # - Slightly boosts the wide counterbalance drift-surfing arms for crisp 45.7-deg overhead silhouette!
    ov_peak = {
        "Hips": make_euler_gltf(pitch_deg=0.0, yaw_deg=7.5, roll_deg=0.0),
        "Spine": make_euler_gltf(pitch_deg=7.0, yaw_deg=3.5, roll_deg=-3.0),
        "Spine1": make_euler_gltf(pitch_deg=7.5, yaw_deg=3.5, roll_deg=-3.0),
        "Spine2": make_euler_gltf(pitch_deg=6.5, yaw_deg=3.0, roll_deg=-2.5),
        "Neck": make_euler_gltf(pitch_deg=-11.5, yaw_deg=-5.0, roll_deg=3.5),
        "Head": make_euler_gltf(pitch_deg=-14.0, yaw_deg=-6.5, roll_deg=4.0),
        # Deeper, wider braced staggered skid knees (feet counter-angled so BOTH soles remain flat!)
        "LeftUpLeg": make_euler_gltf(pitch_deg=10.0, roll_deg=7.5),
        "LeftLeg": make_euler_gltf(pitch_deg=-14.0),
        "LeftFoot": make_euler_gltf(pitch_deg=4.0, roll_deg=-6.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=7.5, roll_deg=-8.5),
        "RightLeg": make_euler_gltf(pitch_deg=-11.0),
        "RightFoot": make_euler_gltf(pitch_deg=3.5, roll_deg=7.0),
        # Expressive exaggerated wide counterbalance drift-surfing arms (preserving user's bent-up hand shape!)
        "LeftShoulder": make_euler_gltf(pitch_deg=3.5, yaw_deg=8.0, roll_deg=-8.0),
        "LeftArm": make_euler_gltf(pitch_deg=6.0, yaw_deg=13.0, roll_deg=14.0),
        "LeftForeArm": make_euler_gltf(yaw_deg=12.0),
        "RightShoulder": make_euler_gltf(pitch_deg=-4.5, yaw_deg=-9.5, roll_deg=9.5),
        "RightArm": make_euler_gltf(pitch_deg=-7.0, yaw_deg=-15.0, roll_deg=-15.0),
        "RightForeArm": make_euler_gltf(yaw_deg=-12.0),
    }
    q_peak = apply_world_overlays(q_user, order, parents, ov_peak)

    # Bisection fine-tune RightLeg knee by +-12 deg so LeftFoot & RightFoot touch Z=0.006m simultaneously!
    lo, hi = -16.0, 12.0
    for _ in range(16):
        mid = 0.5 * (lo + hi)
        q_try = apply_world_overlays(q_peak, order, parents, {
            "RightLeg": make_euler_gltf(pitch_deg=mid),
            "RightFoot": make_euler_gltf(pitch_deg=-0.5 * mid),
        })
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_try, order, parents, 0.90, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        if rf_z < lf_z:
            hi = mid
        else:
            lo = mid
    rk_fix = 0.5 * (lo + hi)
    q_peak = apply_world_overlays(q_peak, order, parents, {
        "RightLeg": make_euler_gltf(pitch_deg=rk_fix),
        "RightFoot": make_euler_gltf(pitch_deg=-0.5 * rk_fix),
    })
    for k, fq in open_l.items():
        q_peak[k] = slerp_q(q_peak[k], fq, 0.92)
    for k, fq in open_r.items():
        q_peak[k] = slerp_q(q_peak[k], fq, 0.92)

    apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_peak, order, parents, 0.90, deps)
    lf_p, rf_p, _ = measure_soles(arm, bmap)
    print(f"Exaggerated peak skid pose (rk_fix={rk_fix:.1f}deg): LFootZ={lf_p:.4f}, RFootZ={rf_p:.4f}, diff={abs(lf_p-rf_p):.4f}m")

    # Living brake-stop settle pose (f24..f34): as the 2.55m skid grinds to a halt, momentum slightly rocks
    # the chest forward out of the peak back-arch into a coiled ready-spring before standing cleanly up!
    ov_settle = {
        "Hips": make_euler_gltf(pitch_deg=0.0, yaw_deg=2.0, roll_deg=0.0),
        "Spine": make_euler_gltf(pitch_deg=-7.0, yaw_deg=-2.0, roll_deg=1.5),
        "Spine1": make_euler_gltf(pitch_deg=-7.0, yaw_deg=-2.0, roll_deg=1.5),
        "Spine2": make_euler_gltf(pitch_deg=-6.0, yaw_deg=-1.5, roll_deg=1.0),
        "Neck": make_euler_gltf(pitch_deg=9.0, yaw_deg=2.5),
        "Head": make_euler_gltf(pitch_deg=11.0, yaw_deg=3.0),
        "LeftUpLeg": make_euler_gltf(pitch_deg=4.0),
        "LeftLeg": make_euler_gltf(pitch_deg=-6.0),
        "LeftFoot": make_euler_gltf(pitch_deg=2.0),
        "RightUpLeg": make_euler_gltf(pitch_deg=4.0),
        "RightLeg": make_euler_gltf(pitch_deg=-6.0),
        "RightFoot": make_euler_gltf(pitch_deg=2.0),
        "LeftArm": make_euler_gltf(pitch_deg=-10.0, yaw_deg=-8.0, roll_deg=-14.0),
        "LeftForeArm": make_euler_gltf(yaw_deg=-16.0),
        "RightArm": make_euler_gltf(pitch_deg=-10.0, yaw_deg=8.0, roll_deg=14.0),
        "RightForeArm": make_euler_gltf(yaw_deg=16.0),
    }
    q_settle = apply_world_overlays(q_peak, order, parents, ov_settle)
    for k, fq in fist_l.items():
        q_settle[k] = slerp_q(q_settle[k], fq, 0.75)
    for k, fq in fist_r.items():
        q_settle[k] = slerp_q(q_settle[k], fq, 0.75)

    # Bone groups for staggered overlapping action (legs/hips snap first, torso whips back +2f, arms flare +3f!)
    spine_bones = {"Spine", "Spine1", "Spine2", "Neck", "Head"}
    arm_bones = {
        "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand",
        "RightShoulder", "RightArm", "RightForeArm", "RightHand",
    }
    finger_bones = {bn for bn in order if any(x in bn for x in ("Thumb", "Index", "Middle", "Ring", "Pinky"))}

    n_out = 79          # lastFrame=78 / 1.3000s @ 60fps (exact parity with dodge-skid.json!)
    cancel_frame = 10   # 0.1667s (exact parity with dodge-skid.json!)

    frames_q, frames_hp, frames_root = [], [], []
    for f in range(n_out):
        tf = float(f)

        def stage_pose(bn, t_shift_in, t_shift_settle, t_shift_out):
            # Entry: explosive snap into user's base skid pose (f00..f06), then living overshoot into
            # peak exaggerated arch (f05..f13), followed immediately by brake-stop settle (f12..f29) -> stand-up!
            w_in = smoothstep(0.0 + t_shift_in, 7.0 + t_shift_in, tf)
            w_ex = smoothstep(3.5 + t_shift_in, 12.5 + t_shift_in, tf)
            w_settle = smoothstep(11.0 + t_shift_settle, 29.0 + t_shift_settle, tf)
            w_out = smoothstep(28.5 + t_shift_out, 76.0 + min(2.0, t_shift_out), tf)

            q_drive = slerp_q(q_user[bn], q_peak[bn], w_ex)
            q_active = slerp_q(q_drive, q_settle[bn], w_settle)
            q_entered = slerp_q(lock_idle_q[bn], q_active, w_in)
            return slerp_q(q_entered, lock_idle_q[bn], w_out)

        q_f = {}
        for bn in order:
            if bn in spine_bones:
                q_f[bn] = stage_pose(bn, t_shift_in=1.2, t_shift_settle=1.5, t_shift_out=2.0)
            elif bn in arm_bones or bn in finger_bones:
                q_f[bn] = stage_pose(bn, t_shift_in=1.8, t_shift_settle=2.5, t_shift_out=3.5)
            else:
                q_f[bn] = stage_pose(bn, t_shift_in=0.0, t_shift_settle=0.0, t_shift_out=0.0)

        # Ensure exact 0.0000 deg lock-idle seam at f00 and f78
        if f == 0 or f == n_out - 1:
            q_f = {bn: lock_idle_q[bn].copy() for bn in order}

        nom_z = lock_idle_hp.y * scale_factor
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_f, order, parents, nom_z, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        pin_z = nom_z + (0.0060 - min(lf_z, rf_z))
        if f == 0 or f == n_out - 1:
            pin_z = lock_idle_hp.y * scale_factor

        # Exact dodge-skid.json explosive 2.55 m ground-skid root travel (bursts f01..f10, brakes to halt at f28!)
        if f <= 1:
            skid_u = 0.0
        elif f >= 28:
            skid_u = 1.0
        else:
            u = (f - 1.0) / 27.0
            skid_u = 1.0 - pow(1.0 - u, 2.5)
        root_fwd_gltf = 1.18 * skid_u

        frames_q.append(q_f)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((root_fwd_gltf, 0.0))

    times = [round(f / FPS, 5) for f in range(n_out)]
    bones_out = []
    for bn in order:
        q_flat = []
        prev = None
        for f in range(n_out):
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
        "name": "dodgeSkidAlt",
        "fps": FPS,
        "duration": round((n_out - 1) / FPS, 5),
        "lastFrame": n_out - 1,
        "cancelFrame": cancel_frame,
        "times": times,
        "root": flat_root,
        "bones": bones_out,
    }
    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump(payload, f, separators=(",", ":"))
    print(f"Exported {OUT_JSON} ({n_out}f / {payload['duration']:.4f}s @ {FPS:.0f}fps, cancelFrame={cancel_frame})")


if __name__ == "__main__":
    export_dodge_skid_alt()
