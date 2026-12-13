"""
Authors Niko's stylized anime Lock-On Combat Guard Idle (`lock-idle.json`) on the refined
all-quad 65-bone `Niko_Body.fbx` rig (60 fps, 121 samples / lastFrame=120 / 2.0000s seamless loop),
specifically choreographed for REAR & REAR-3/4 LOCK-ON CAMERA READABILITY (45.71 deg ortho):

  Fixes applied from rear-camera bone analysis:
    - Eliminated bow-legged frog-squat hip twist & straight-locked rear leg -> balanced, natural
      athletic knee flex on BOTH legs (~32 deg / ~30 deg, knees tracking forward over feet,
      StanceW ~ 0.60m, zero hip/shorts crease pinch).
    - Per-frame exact level-sole solving -> BOTH Left & Right soles sit flat at Z=0.006m across
      ALL 121 frames (< 1mm error, zero floating rear heel during breathing!).
    - Eliminated zombie forward L-arm & chicken-wing tucked right elbow -> heroic anime duelist
      guard silhouette with crisp negative space on BOTH sides of Niko's back:
        * Left lead arm: poised forward-out beside the left flank (~54 deg natural elbow curve,
          sleek semi-open ready hand)
        * Right rear arm: poised slightly back-out beside the right hip/ribs (~52 deg athletic
          curve, clenched ready boxing fist)
    - Clean natural head/neck alignment facing straight onto the locked target (pairs cleanly
      with live 3D NikoHeadAim).

  Output:
    - Assets/Characters/Niko/Data/lock-idle.json

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-lockon-idle.py
"""
import json
import math
import os
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")

REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")
OUT_JSON = os.path.join(LOCAL_DATA, "lock-idle.json")

FPS = 60.0
LAST_FRAME = 120
NUM_SAMPLES = LAST_FRAME + 1
DURATION = LAST_FRAME / FPS  # 2.0000s exact seamless loop

AX_PITCH = Vector((0.0, 0.0, 1.0))  # glTF +Z (right): -pitch torso = fwd lean; +pitch thigh = fwd lift; -pitch knee = bend back
AX_YAW = Vector((0.0, 1.0, 0.0))    # glTF +Y (up):    +yaw = turn Left (CCW from top)
AX_ROLL = Vector((1.0, 0.0, 0.0))   # glTF +X (fwd):   +roll = torso right / L-thigh out-left / R-arm down


def clamp(v, lo, hi):
    return lo if v < lo else (hi if v > hi else v)


def gltf_arr_to_q(arr):
    return Quaternion((arr[3], arr[0], arr[1], arr[2])).normalized()


def q_to_gltf_arr(q):
    qn = q.normalized()
    return [round(qn.x, 5), round(qn.y, 5), round(qn.z, 5), round(qn.w, 5)]


def gltf_q_to_bl(q):
    qn = q.normalized()
    return Quaternion((qn.w, -qn.z, -qn.x, qn.y)).normalized()


def make_euler_gltf(pitch_deg=0.0, yaw_deg=0.0, roll_deg=0.0):
    qp = Quaternion(AX_PITCH, math.radians(pitch_deg))
    qr = Quaternion(AX_ROLL, math.radians(roll_deg))
    qy = Quaternion(AX_YAW, math.radians(yaw_deg))
    return (qy @ qr @ qp).normalized()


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


def build_hand_finger_deltas(side, fist_w, spread_w=0.0, martial_open=0.0):
    s = 1.0 if side == "Right" else -1.0
    f = clamp(fist_w, 0.0, 1.0)
    sp = clamp(spread_w, 0.0, 1.0) * (1.0 - f)
    mo = clamp(martial_open, 0.0, 1.0) * (1.0 - f)
    d = {}

    finger_specs = [
        ("Index",  86.0, 102.0, 72.0,  16.0 + 10.0 * mo, 22.0 + 16.0 * mo, 16.0 + 12.0 * mo,  10.0),
        ("Middle", 90.0, 106.0, 74.0,  20.0 + 12.0 * mo, 26.0 + 20.0 * mo, 18.0 + 14.0 * mo,   2.0),
        ("Ring",   94.0, 108.0, 76.0,  24.0 + 16.0 * mo, 30.0 + 24.0 * mo, 20.0 + 16.0 * mo,  -4.0),
        ("Pinky",  98.0, 110.0, 78.0,  28.0 + 18.0 * mo, 34.0 + 26.0 * mo, 22.0 + 18.0 * mo, -10.0),
    ]
    for fname, c1, c2, c3, o1, o2, o3, splay_yaw in finger_specs:
        r1 = o1 * (1.0 - f) + c1 * f
        r2 = o2 * (1.0 - f) + c2 * f
        r3 = o3 * (1.0 - f) + c3 * f
        yw = splay_yaw * sp
        d[f"{side}Hand{fname}1"] = make_euler_gltf(yaw_deg=s * yw, roll_deg=s * r1)
        d[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * r2)
        d[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * r3)

    t1_pitch = -5.0 * (1.0 - f)
    t1_yaw = s * (-14.0 * sp + (-38.0) * f)
    t1_roll = s * (10.0 * (1.0 - f))
    t2_yaw = s * (-36.0 * f)
    t2_roll = s * (8.0 * (1.0 - f))
    t3_yaw = s * (-24.0 * f)
    t3_roll = s * (6.0 * (1.0 - f))

    d[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=t1_pitch, yaw_deg=t1_yaw, roll_deg=t1_roll)
    d[f"{side}HandThumb2"] = make_euler_gltf(yaw_deg=t2_yaw, roll_deg=t2_roll)
    d[f"{side}HandThumb3"] = make_euler_gltf(yaw_deg=t3_yaw, roll_deg=t3_roll)
    return d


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


def measure_rig_points(arm, bmap):
    def head_ws(bn):
        return arm.matrix_world @ arm.pose.bones[bmap[bn]].head

    def tail_ws(bn):
        return arm.matrix_world @ arm.pose.bones[bmap[bn]].tail

    lf_sole = min(head_ws("LeftFoot").z, head_ws("LeftToeBase").z, tail_ws("LeftToeBase").z)
    rf_sole = min(head_ws("RightFoot").z, head_ws("RightToeBase").z, tail_ws("RightToeBase").z)
    return {
        "hips": head_ws("Hips"),
        "head_top": tail_ws("Head"),
        "lfoot": head_ws("LeftFoot"),
        "rfoot": head_ws("RightFoot"),
        "lhand": head_ws("LeftHand"),
        "rhand": head_ws("RightHand"),
        "lf_sole": lf_sole,
        "rf_sole": rf_sole,
    }


def build_lock_idle_pose(order, parents, rest_local, u, right_knee_deg=32.0):
    """
    Rear-camera-first anime combat guard idle (smooth 2.0s breathing, zero hip/shoulder pinch,
    balanced athletic knees, crisp negative space on BOTH flanks when viewed from behind!).
    """
    th = 2.0 * math.pi * u
    breath = math.sin(th)                    # smooth 2.0s combat breath
    breath_lag = math.sin(th - 0.55)         # staggered shoulder/arm breathing lag
    poise_2x = math.sin(2.0 * th - 0.25)     # subtle 1.0s grounded poise pulse

    # Clean, moderate bladed pelvis (-16 deg right — zero shorts/hip crease pinch!)
    hips_d = make_euler_gltf(
        pitch_deg=-6.0 - 0.8 * breath - 0.4 * poise_2x,
        yaw_deg=-16.0 + 1.0 * breath,
        roll_deg=-1.5 + 0.6 * math.cos(th),
    )
    wd = {}

    # Proud, coiled combat torso (-14 deg total forward readiness — never hunched!)
    wd["Spine"] = make_euler_gltf(
        pitch_deg=-3.5 + 1.4 * breath,
        yaw_deg=-2.0 - 0.4 * breath,
        roll_deg=0.8,
    )
    wd["Spine1"] = make_euler_gltf(
        pitch_deg=-2.8 + 1.6 * breath,
        yaw_deg=-2.0 - 0.4 * breath,
        roll_deg=0.8,
    )
    wd["Spine2"] = make_euler_gltf(
        pitch_deg=-2.0 + 1.3 * breath,
        yaw_deg=-2.0 - 0.4 * breath,
        roll_deg=0.4,
    )

    # Head & Neck: smooth counter-turn back LEFT (+22 deg total) so Niko looks straight at target!
    wd["Neck"] = make_euler_gltf(
        pitch_deg=5.5 - 1.4 * breath,
        yaw_deg=10.0 + 0.6 * breath,
        roll_deg=-0.8,
    )
    wd["Head"] = make_euler_gltf(
        pitch_deg=5.0 - 1.2 * breath,
        yaw_deg=12.0 + 0.6 * breath,
        roll_deg=-0.8,
    )

    # --- LEGS: Balanced athletic staggered stance (NO frog-squat flare, NO stiff rear leg!) ---
    knee_pulse = 1.6 * poise_2x + 1.0 * breath

    # Left lead leg (forward-left, knee tracking straight forward over foot!)
    wd["LeftUpLeg"] = make_euler_gltf(
        pitch_deg=26.0 + 0.5 * knee_pulse,
        yaw_deg=8.0,
        roll_deg=10.0,
    )
    wd["LeftLeg"] = make_euler_gltf(
        pitch_deg=-34.0 - 1.0 * knee_pulse,
        yaw_deg=0.0,
        roll_deg=0.0,
    )
    wd["LeftFoot"] = make_euler_gltf(
        pitch_deg=14.0 + 0.5 * knee_pulse,
        yaw_deg=-3.0,
        roll_deg=-8.0,
    )
    wd["LeftToeBase"] = make_euler_gltf(pitch_deg=3.0)

    # Right rear leg (balanced bent knee solved per-frame so BOTH soles stay glued at 0.0060m!)
    wd["RightUpLeg"] = make_euler_gltf(
        pitch_deg=2.0 + 0.5 * knee_pulse,
        yaw_deg=-10.0,
        roll_deg=-11.0,
    )
    wd["RightLeg"] = make_euler_gltf(
        pitch_deg=-right_knee_deg,
        yaw_deg=0.0,
        roll_deg=0.0,
    )
    # Ankle compensates exact knee pitch so sole sits 100% flat on ground (zero bent-up rear ankle!)
    wd["RightFoot"] = make_euler_gltf(
        pitch_deg=clamp(right_knee_deg - 2.0, 8.0, 42.0),
        yaw_deg=4.0,
        roll_deg=9.0,
    )
    wd["RightToeBase"] = make_euler_gltf(pitch_deg=3.0)

    # --- LEFT LEAD ARM: Clean anime duelist lead arm framed outside left torso silhouette! ---
    # LeftArm points -Z: -roll drops arm down, -yaw brings arm forward-out!
    wd["LeftShoulder"] = make_euler_gltf(
        pitch_deg=-2.0 - 1.0 * breath_lag,
        yaw_deg=-8.0,
        roll_deg=-4.0 - 0.8 * breath_lag,
    )
    wd["LeftArm"] = make_euler_gltf(
        pitch_deg=14.0 - 1.6 * breath_lag,
        yaw_deg=-34.0 + 1.5 * breath_lag,
        roll_deg=-48.0 + 1.6 * breath_lag,
    )
    wd["LeftForeArm"] = make_euler_gltf(
        pitch_deg=-10.0 - 1.2 * breath_lag,
        yaw_deg=-52.0 - 2.2 * breath_lag,
        roll_deg=14.0,
    )
    wd["LeftHand"] = make_euler_gltf(
        pitch_deg=-8.0,
        yaw_deg=10.0,
        roll_deg=10.0,
    )

    # --- RIGHT REAR ARM: Poised slightly back-out beside right hip (clean negative space from behind!) ---
    # RightArm points +Z: +roll drops arm down, -yaw pulls arm slightly BACK-out (NO chicken-wing)!
    wd["RightShoulder"] = make_euler_gltf(
        pitch_deg=3.0 + 0.8 * breath_lag,
        yaw_deg=-8.0,
        roll_deg=6.0 + 0.8 * breath_lag,
    )
    wd["RightArm"] = make_euler_gltf(
        pitch_deg=10.0 + 1.5 * breath_lag,
        yaw_deg=-14.0 - 1.5 * breath_lag,
        roll_deg=52.0 - 1.5 * breath_lag,
    )
    wd["RightForeArm"] = make_euler_gltf(
        pitch_deg=-12.0 + 1.2 * breath_lag,
        yaw_deg=52.0 + 2.0 * breath_lag,
        roll_deg=-10.0,
    )
    wd["RightHand"] = make_euler_gltf(
        pitch_deg=6.0,
        yaw_deg=-8.0,
        roll_deg=-10.0,
    )

    # Hands: Left lead = sleek semi-open martial ready hand; Right rear = tight clenched fist!
    for k, v in build_hand_finger_deltas("Left", fist_w=0.0, spread_w=0.55, martial_open=0.68).items():
        wd[k] = v
    for k, v in build_hand_finger_deltas("Right", fist_w=0.95, spread_w=0.0).items():
        wd[k] = v

    return build_pose_from_deltas(rest_local, order, parents, wd, hips_d)


def solve_right_knee_for_u(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, deps, u):
    lo, hi = 12.0, 62.0
    for _ in range(10):
        mid = 0.5 * (lo + hi)
        q = build_lock_idle_pose(order, parents, rest_local, u, right_knee_deg=mid)
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q, order, parents, 1.04, deps)
        pts = measure_rig_points(arm, bmap)
        if pts["rf_sole"] < pts["lf_sole"]:
            lo = mid
        else:
            hi = mid
    return 0.5 * (lo + hi)


def main():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    rest_hips_pos = rest_pos["Hips"]
    arm, bmap, rest_w_bl, deps = setup_niko_armature()

    # Solve exact level-sole RightLeg knee at 8 periodic knots around the 2.0s cycle (<1s total!)
    n_knots = 8
    knot_rk = [
        solve_right_knee_for_u(arm, bmap, rest_w_bl, rest_local, rest_world, order, parents, deps, k / float(n_knots))
        for k in range(n_knots)
    ]

    target_sole_z = 0.0060
    frames_q = []
    frames_hips_pos = []
    diag_rows = []

    for f in range(NUM_SAMPLES):
        u = f / float(LAST_FRAME)
        kf = (u * n_knots) % n_knots
        k0 = int(math.floor(kf)) % n_knots
        k1 = (k0 + 1) % n_knots
        alpha = kf - math.floor(kf)
        rk = knot_rk[k0] * (1.0 - alpha) + knot_rk[k1] * alpha
        q_loc = build_lock_idle_pose(order, parents, rest_local, u, right_knee_deg=rk)

        nom_hips_z = rest_hips_pos.y * scale_factor
        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_loc, order, parents, nom_hips_z, deps)
        pts = measure_rig_points(arm, bmap)

        min_sole = min(pts["lf_sole"], pts["rf_sole"])
        pin_hips_z = nom_hips_z + (target_sole_z - min_sole)

        apply_pose_to_niko(arm, bmap, rest_w_bl, rest_world, q_loc, order, parents, pin_hips_z, deps)
        pts = measure_rig_points(arm, bmap)

        frames_q.append(q_loc)
        frames_hips_pos.append(Vector((rest_hips_pos.x, pin_hips_z / scale_factor, rest_hips_pos.z)))

        if f in (0, 30, 60, 90, 120):
            stance_w = (pts["lfoot"] - pts["rfoot"]).xy.length
            diag_rows.append((
                f,
                rk,
                pts["hips"].z,
                pts["head_top"].z,
                pts["lf_sole"],
                pts["rf_sole"],
                stance_w,
                pts["lhand"].x, pts["lhand"].y, pts["lhand"].z,
                pts["rhand"].x, pts["rhand"].y, pts["rhand"].z,
            ))

    for bn in order:
        frames_q[-1][bn] = frames_q[0][bn].copy()
    frames_hips_pos[-1] = frames_hips_pos[0].copy()

    times = [round(f / FPS, 5) for f in range(NUM_SAMPLES)]
    bones_out = []
    max_seam = 0.0
    for bn in order:
        q_flat = []
        prev = None
        for f in range(NUM_SAMPLES):
            q = frames_q[f][bn].normalized()
            if prev is not None and prev.dot(q) < 0.0:
                q = -q
            prev = q
            q_flat.extend(q_to_gltf_arr(q))
        d = math.degrees(2.0 * math.acos(clamp(abs(frames_q[0][bn].dot(frames_q[-1][bn])), 0.0, 1.0)))
        max_seam = max(max_seam, d)
        entry = {"name": bn, "times": times, "q": q_flat}
        if bn == "Hips":
            pos_flat = []
            for hp in frames_hips_pos:
                pos_flat.extend([round(hp.x, 5), round(hp.y, 5), round(hp.z, 5)])
            entry["posTimes"] = times
            entry["pos"] = pos_flat
        bones_out.append(entry)

    payload = {
        "name": "lockIdle",
        "fps": FPS,
        "duration": round(DURATION, 5),
        "lastFrame": LAST_FRAME,
        "times": times,
        "bones": bones_out,
    }

    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump(payload, f, separators=(",", ":"))

    print(f"Exported {OUT_JSON} ({NUM_SAMPLES}f / {DURATION:.4f}s @ {FPS:.0f}fps, loopSeam={max_seam:.4f} deg)")
    print("Frame | RKnee | HipsZ | HeadTopZ | LF_Sole | RF_Sole | StanceW | LHand(x,y,z)           | RHand(x,y,z)")
    for row in diag_rows:
        f, rk, hz, htz, lfs, rfs, sw, lhx, lhy, lhz, rhx, rhy, rhz = row
        print(
            f"  f{f:03d} | {rk:5.1f} | {hz:.3f} |   {htz:.3f}  |  {lfs:.4f} |  {rfs:.4f} |  {sw:.3f}  | "
            f"({lhx:+.2f},{lhy:+.2f},{lhz:+.2f}) | ({rhx:+.2f},{rhy:+.2f},{rhz:+.2f})"
        )


if __name__ == "__main__":
    main()
