"""
Authors Niko's Neutral (Directionless) Matrix Lean-Back Perfect Dodge (`dodge-skid-fwd.json`,
79f / 1.3000s @ 60fps, cancelFrame=10) from `SourceFBX/dodge-lean-back.fbx`:
  - Preserves the exact approved pose (`media_1798788354800_d6ce5e52.png`): dual-foot flat ground
    lock (`Hips` pitch/roll = 0, both soles flat Z=0.006m via bisection knee leveling), sleek
    Matrix lean-back spine arch with forward chin-tuck glare, and purposeful asymmetric open-hand
    counterbalance arms.
  - Neutral Root-Motion Hygiene: Exclusively triggered on directionless (zero-WASD) Perfect Dodge
    alongside `dodge-duck.json` and `dodge-duck-alt.json`, so horizontal root drift is clamped to
    a tight in-place Cascadeur hip-shift (`<= 0.055` glTF / `~12 cm`, easing cleanly back to `(0, 0)`
    on stand-up) instead of sliding Niko 2.55 m forward out of position.
  - Exact `< 0.1 deg` `lock-idle.json[f00]` seams at `f00` and `f78`.

Usage (Blender 5.2 headless):
  blender --background --python-exit-code 1 --python Tools/export-dodge-skid-fwd.py
"""
import importlib.util
import json
import math
import os
from mathutils import Vector

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(SCRIPT_DIR, ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
SRC_FBX_DIR = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX")

LOCK_IDLE_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")
LEAN_BACK_FBX = os.path.join(SRC_FBX_DIR, "dodge-lean-back.fbx")
OUT_JSON = os.path.join(LOCAL_DATA, "dodge-skid-fwd.json")

_spec = importlib.util.spec_from_file_location("lean_back_helpers", os.path.join(SCRIPT_DIR, "export-dodge-lean-back.py"))
_mod = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_mod)

FPS = _mod.FPS
clamp = _mod.clamp
smoothstep = _mod.smoothstep
make_euler_gltf = _mod.make_euler_gltf
apply_world_overlays = _mod.apply_world_overlays
build_hand_finger_quats = _mod.build_hand_finger_quats
sample_cubic_so3 = _mod.sample_cubic_so3
q_to_gltf_arr = _mod.q_to_gltf_arr
slerp_q = _mod.slerp_q
load_rest_pose = _mod.load_rest_pose
load_clip_f0 = _mod.load_clip_f0
extract_source_fbx = _mod.extract_source_fbx
setup_niko_armature = _mod.setup_niko_armature
apply_pose_to_niko = _mod.apply_pose_to_niko
measure_soles = _mod.measure_soles


def export_dodge_skid_fwd():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    lock_idle_q, lock_idle_hp = load_clip_f0(LOCK_IDLE_JSON, order, rest_local, rest_pos["Hips"])

    src_fps, f_start, f_end, raw_q, raw_hips_bl = extract_source_fbx(
        LEAN_BACK_FBX, order, parents, rest_world, scale_factor
    )
    hp0 = raw_hips_bl[0]
    src_span = f_end - f_start
    dur = src_span / src_fps  # 1.3000 s
    n_out = int(round(dur * FPS)) + 1  # 79 samples (0..78)
    cancel_frame = int(round((5.0 / src_fps) * FPS))  # 10 (0.1667s)

    per_bone = {bn: [fq[bn] for fq in raw_q] for bn in order}
    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    open_l = build_hand_finger_quats(rest_local, order, parents, "Left", fist_w=0.0, spread_w=0.95)
    open_r = build_hand_finger_quats(rest_local, order, parents, "Right", fist_w=0.0, spread_w=0.96)

    # Pre-solve RightLeg knee compensation at peak skid (f12) so BOTH soles stay dead-level at Z=0.006m!
    def build_skid_frame(f, rk_comp_deg):
        tf = float(f)
        src_idx = clamp((tf / FPS) * src_fps, 0.0, float(len(raw_q) - 1))
        q_sample = {bn: sample_cubic_so3(per_bone[bn], src_idx) for bn in order}

        # Main skid envelope (snaps explosively f01..f08, holds deep power-skid f08..f26, rises f26..f58)
        ex_w = smoothstep(1.0, 8.0, tf) * (1.0 - smoothstep(26.0, 58.0, tf))
        # Extra high-friction braking surge during the active 2.55 m forward slide (f01..f32)
        slide_w = smoothstep(1.0, 7.0, tf) * (1.0 - smoothstep(16.0, 34.0, tf))
        if ex_w > 1e-4 or slide_w > 1e-4:
            ov = {
                # Yaw-only Hips twist (0 pitch/roll -> rock-solid dual-foot skid!)
                "Hips": make_euler_gltf(pitch_deg=0.0, yaw_deg=(11.0 * ex_w + 5.0 * slide_w), roll_deg=0.0),
                # Controlled anime Matrix lean-back skid exaggeration (+16 deg on top of dodge-lean-back.fbx -> ~58 deg sleek arch, NEVER crab-bridging!)
                "Spine": make_euler_gltf(pitch_deg=(4.5 * ex_w + 2.0 * slide_w), yaw_deg=4.0 * ex_w, roll_deg=(-3.0 * ex_w - 1.5 * slide_w)),
                "Spine1": make_euler_gltf(pitch_deg=(5.0 * ex_w + 2.0 * slide_w), yaw_deg=4.5 * ex_w, roll_deg=(-3.0 * ex_w - 1.5 * slide_w)),
                "Spine2": make_euler_gltf(pitch_deg=(4.0 * ex_w + 1.5 * slide_w), yaw_deg=4.0 * ex_w, roll_deg=(-2.0 * ex_w)),
                # Sharp forward chin-tuck keeping eyes fiercely locked straight ahead on the enemy!
                "Neck": make_euler_gltf(pitch_deg=(-10.0 * ex_w - 3.5 * slide_w), yaw_deg=-6.5 * ex_w, roll_deg=3.5 * ex_w),
                "Head": make_euler_gltf(pitch_deg=(-13.0 * ex_w - 4.5 * slide_w), yaw_deg=-8.5 * ex_w, roll_deg=4.0 * ex_w),
                # Wide athletic forward heel-skid stance (hipY ~0.76 m): lead Left leg shoots forward to brake,
                # Right rear leg braced deep & wide with bisection-leveled soles!
                "LeftUpLeg": make_euler_gltf(pitch_deg=(12.0 * ex_w + 4.0 * slide_w), roll_deg=(11.0 * ex_w + 3.0 * slide_w)),
                "LeftLeg": make_euler_gltf(pitch_deg=(-11.0 * ex_w - 3.0 * slide_w)),
                "LeftFoot": make_euler_gltf(pitch_deg=(5.0 * ex_w + 2.0 * slide_w), roll_deg=-9.0 * ex_w),
                "RightUpLeg": make_euler_gltf(pitch_deg=(6.0 * ex_w + 2.0 * slide_w), roll_deg=(-12.0 * ex_w - 3.0 * slide_w)),
                "RightLeg": make_euler_gltf(pitch_deg=(-10.0 * ex_w - 2.0 * slide_w + rk_comp_deg * ex_w)),
                "RightFoot": make_euler_gltf(pitch_deg=(5.0 * ex_w - 0.5 * rk_comp_deg * ex_w), roll_deg=10.0 * ex_w),
                # Purposeful asymmetric forward-skid arms:
                # - Right arm sweeps back & down as a low trailing skid counterbalance (clear of the floor!)
                # - Left arm sweeps wide-forward-up balancing the deep backward arch for crisp ortho silhouette!
                "RightShoulder": make_euler_gltf(pitch_deg=-8.0 * ex_w, yaw_deg=-12.0 * ex_w, roll_deg=12.0 * ex_w),
                "RightArm": make_euler_gltf(pitch_deg=(-14.0 * ex_w - 5.0 * slide_w), yaw_deg=(-22.0 * ex_w - 6.0 * slide_w), roll_deg=(-22.0 * ex_w)),
                "RightForeArm": make_euler_gltf(yaw_deg=-18.0 * ex_w),
                "LeftShoulder": make_euler_gltf(pitch_deg=6.0 * ex_w, yaw_deg=12.0 * ex_w, roll_deg=-10.0 * ex_w),
                "LeftArm": make_euler_gltf(pitch_deg=(12.0 * ex_w + 4.0 * slide_w), yaw_deg=(20.0 * ex_w + 6.0 * slide_w), roll_deg=(22.0 * ex_w + 6.0 * slide_w)),
                "LeftForeArm": make_euler_gltf(yaw_deg=(22.0 * ex_w + 5.0 * slide_w)),
            }
            q_sample = apply_world_overlays(q_sample, order, parents, ov)
            for k, fq in open_l.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.95 * ex_w)
            for k, fq in open_r.items():
                q_sample[k] = slerp_q(q_sample[k], fq, 0.96 * ex_w)

        w_in = smoothstep(0.0, 1.5, tf)
        w_out = 1.0 - smoothstep(float(n_out - 7), float(n_out - 1), tf)
        w_clip = clamp(w_in * w_out, 0.0, 1.0)
        return {bn: slerp_q(lock_idle_q[bn], q_sample[bn], w_clip) for bn in order}

    # Bisection solve rk_comp_deg at peak skid frame f12 so LeftFoot & RightFoot both sit flat on Z=0.006m!
    lo, hi = -25.0, 25.0
    for _ in range(18):
        mid = 0.5 * (lo + hi)
        q_try = build_skid_frame(12, mid)
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_try, order, parents, 0.90, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        if rf_z < lf_z:
            hi = mid
        else:
            lo = mid
    rk_comp = 0.5 * (lo + hi)
    q_chk = build_skid_frame(12, rk_comp)
    apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_chk, order, parents, 0.90, deps)
    lf_p, rf_p, _ = measure_soles(arm, bmap)
    print(f"Forward lean-back skid peak f12 (rk_comp={rk_comp:.1f}deg): LFootZ={lf_p:.4f}, RFootZ={rf_p:.4f}, diff={abs(lf_p-rf_p):.4f}m")

    frames_q, frames_hp, frames_root = [], [], []
    for f in range(n_out):
        q_final = build_skid_frame(f, rk_comp)
        nom_z = lock_idle_hp.y * scale_factor
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_final, order, parents, nom_z, deps)
        lf_z, rf_z, _ = measure_soles(arm, bmap)
        pin_z = nom_z + (0.0060 - min(lf_z, rf_z))
        if f == 0 or f == n_out - 1:
            pin_z = lock_idle_hp.y * scale_factor

        # Tight in-place neutral Perfect Dodge slip matching `dodge-duck.json` / `dodge-duck-alt.json`
        # (authentic scaled Cascadeur hip weight shift clamped strictly <= 0.055 glTF / ~12 cm and
        # returning cleanly to (0, 0) at f00 & f78 so zero-WASD Perfect Dodge never slides Niko forward!)
        t_sec = f / FPS
        src_idx = clamp(t_sec * src_fps, 0.0, float(len(raw_hips_bl) - 1))
        i0 = int(math.floor(src_idx))
        i1 = min(len(raw_hips_bl) - 1, i0 + 1)
        alpha = src_idx - i0
        dh_bl = raw_hips_bl[i0].lerp(raw_hips_bl[i1], alpha) - hp0
        w_in = smoothstep(0.0, 1.5, float(f))
        w_out = 1.0 - smoothstep(float(n_out - 7), float(n_out - 1), float(f))
        w_clip = clamp(w_in * w_out, 0.0, 1.0)
        root_fwd_gltf = clamp((-dh_bl.y / scale_factor) * 0.65 * w_clip, -0.055, 0.055)
        root_right_gltf = clamp((-dh_bl.x / scale_factor) * 0.65 * w_clip, -0.055, 0.055)

        frames_q.append(q_final)
        frames_hp.append(Vector((lock_idle_hp.x, pin_z / scale_factor, lock_idle_hp.z)))
        frames_root.append((root_fwd_gltf, root_right_gltf))

    # Permanent neutral-dodge hygiene gate: flat dual-foot peak soles, tight in-place root, <0.1 deg LockIdle seams!
    max_rfwd = max(abs(rx) for rx, _ in frames_root)
    max_rlat = max(abs(ry) for _, ry in frames_root)
    seam_err = max(
        math.degrees(2.0 * math.acos(clamp(abs(frames_q[fi][bn].dot(lock_idle_q[bn])), 0.0, 1.0)))
        for fi in (0, n_out - 1) for bn in order
    )
    if max_rfwd > 0.060 or max_rlat > 0.060:
        raise RuntimeError(f"Neutral dodge-skid-fwd root drift too large: ({max_rfwd:.4f}, {max_rlat:.4f})")
    if abs(frames_root[-1][0]) > 1e-4 or abs(frames_root[-1][1]) > 1e-4:
        raise RuntimeError(f"Neutral dodge-skid-fwd failed to return to origin at last frame: {frames_root[-1]}")
    if seam_err > 0.1:
        raise RuntimeError(f"dodge-skid-fwd lock-idle seam error {seam_err:.4f}deg (>0.1deg)")
    print(f"[AUDIT dodgeSkidFwd neutral] {n_out}f maxRoot=({max_rfwd:.4f},{max_rlat:.4f}) endRoot={frames_root[-1]} peakSoles=({lf_p:.4f},{rf_p:.4f}) seam={seam_err:.4f}deg | violations=0")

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
        "name": "dodgeSkidFwd",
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
    export_dodge_skid_fwd()
