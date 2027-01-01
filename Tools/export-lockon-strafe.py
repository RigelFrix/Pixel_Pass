"""
Retargets, mirrors, phase-aligns, and polishes the user's 6 Mixamo Lock-On Strafe FBX files
onto Niko's 65-bone refined all-quad rig (Niko_Body.fbx) with C1 periodic cubic SO(3)
upsampling (30fps -> 60fps), exact 0.0000-deg loop seams, exact footstep phase alignment
with jog.json (L_plant=0.350) & run.json (L_plant=0.193), subtle martial fist & poise polish,
and clean floor contact (minFootZ = 0.006m):

Jog Tier (aligned to jog.json L_plant=0.350):
  - lock-jog-fr.json  <- Jog Forward Diagonal.fbx (native FR)
  - lock-jog-fl.json  <- Jog Forward Diagonal.fbx (exact sagittal mirror -> FL)
  - lock-jog-l.json   <- jog-side-strafe.fbx (native L)
  - lock-jog-r.json   <- jog-side-strafe.fbx (exact sagittal mirror -> R)
  - lock-jog-br.json  <- Jog Backward Diagonal (1).fbx (native BR)
  - lock-jog-bl.json  <- Jog Backward Diagonal (1).fbx (exact sagittal mirror -> BL)
  - lock-jog-b.json   <- Jog Backward.fbx (native B)
  (Forward Jog reuses existing jog.json directly!)

Run Tier (aligned to run.json L_plant=0.193):
  - lock-run-l.json   <- running-side-Strafe.fbx (native L, hipsYaw ~ +76.5 deg)
  - lock-run-r.json   <- running-side-Strafe.fbx (exact sagittal mirror -> R, hipsYaw ~ -76.5 deg)
  - lock-run-b.json   <- Running Backward (1).fbx (native B)
  (Forward Run reuses run.json; Forward-Diagonal Run angles run.json toward input + locks head on target;
   Backward-Diagonal Run reuses lock-jog-br/bl at run cadence with exact +0.157 phase sync!)

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-lockon-strafe.py
"""
import json
import math
import os
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
SRC_FBX_DIR = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX")

REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")

FPS = 60.0
JOG_TARGET_L_PHASE = 0.350   # Measured L_plant of jog.json
RUN_TARGET_L_PHASE = 0.193   # Measured L_plant of run.json

AX_PITCH = Vector((0.0, 0.0, 1.0))
AX_YAW = Vector((0.0, 1.0, 0.0))
AX_ROLL = Vector((1.0, 0.0, 0.0))


def clamp(v, lo, hi):
    return max(lo, min(hi, v))


def gltf_arr_to_q(arr):
    return Quaternion((arr[3], arr[0], arr[1], arr[2])).normalized()


def q_to_gltf_arr(q):
    qn = q.normalized()
    return [round(qn.x, 5), round(qn.y, 5), round(qn.z, 5), round(qn.w, 5)]


def gltf_q_to_bl(gq):
    q = gq.normalized()
    return Quaternion((q.w, -q.z, -q.x, q.y)).normalized()


def bl_quat_to_gltf(bq):
    q = bq.normalized()
    return Quaternion((q.w, -q.y, q.z, -q.x)).normalized()


def gltf_vec_to_bl(v):
    return Vector((-v[2], -v[0], v[1]))


def make_euler_gltf(pitch_deg=0.0, yaw_deg=0.0, roll_deg=0.0):
    qp = Quaternion(AX_PITCH, math.radians(pitch_deg))
    qr = Quaternion(AX_ROLL, math.radians(roll_deg))
    qy = Quaternion(AX_YAW, math.radians(yaw_deg))
    return (qy @ qr @ qp).normalized()


def swap_lr_bone(name):
    if name.startswith("Left"):
        return "Right" + name[4:]
    if name.startswith("Right"):
        return "Left" + name[5:]
    return name


def mirror_gltf_world_delta(q):
    """
    Exact sagittal plane reflection (glTF Z -> -Z) of a world-space delta quaternion:
      X(roll) -> -X, Y(yaw) -> -Y, Z(pitch) -> +Z, W -> +W
    Matches NikoJsonClipImporter.MirrorGltfWorldDelta 1:1!
    """
    qn = q.normalized()
    return Quaternion((qn.w, -qn.x, -qn.y, qn.z)).normalized()


def quat_log(q):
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
    half_angle = v.length
    if half_angle < 1e-8:
        return Quaternion((1.0, 0.0, 0.0, 0.0))
    s = math.sin(half_angle) / half_angle
    c = math.cos(half_angle)
    return Quaternion((c, v.x * s, v.y * s, v.z * s)).normalized()


def eval_quat_periodic_cubic(quats_cycle, u):
    """
    C1-continuous periodic Fritsch-Carlson cubic Hermite spline on SO(3) over a closed cycle
    quats_cycle[0..N-1] (excluding duplicate endpoint). Guarantees exact f(0)==f(1) and smooth wrap!
    """
    n = len(quats_cycle)
    if n == 0:
        return Quaternion((1.0, 0.0, 0.0, 0.0))
    if n == 1:
        return quats_cycle[0].copy()

    x = (u % 1.0) * n
    k = int(math.floor(x)) % n
    t = x - math.floor(x)

    q0 = quats_cycle[(k - 1) % n]
    q1 = quats_cycle[k]
    q2 = quats_cycle[(k + 1) % n]
    q3 = quats_cycle[(k + 2) % n]

    # Align neighbors to q1 hemisphere
    if q1.dot(q0) < 0.0:
        q0 = -q0
    if q1.dot(q2) < 0.0:
        q2 = -q2
    if q2.dot(q3) < 0.0:
        q3 = -q3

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
        d0 = -v0[j]
        d1 = v2[j]
        d2 = v3[j] - v2[j]
        m1 = 0.0 if d0 * d1 <= 0.0 else (2.0 * d0 * d1) / (d0 + d1)
        m2 = 0.0 if d1 * d2 <= 0.0 else (2.0 * d1 * d2) / (d1 + d2)
        out[j] = h10 * m1 + h01 * d1 + h11 * m2

    return (q1 @ quat_exp(Vector(out))).normalized()


def eval_scalar_periodic_cubic(vals_cycle, u):
    n = len(vals_cycle)
    if n == 0:
        return 0.0
    if n == 1:
        return vals_cycle[0]

    x = (u % 1.0) * n
    k = int(math.floor(x)) % n
    t = x - math.floor(x)

    y0 = vals_cycle[(k - 1) % n]
    y1 = vals_cycle[k]
    y2 = vals_cycle[(k + 1) % n]
    y3 = vals_cycle[(k + 2) % n]

    d0 = y1 - y0
    d1 = y2 - y1
    d2 = y3 - y2
    m1 = 0.0 if d0 * d1 <= 0.0 else (2.0 * d0 * d1) / (d0 + d1)
    m2 = 0.0 if d1 * d2 <= 0.0 else (2.0 * d1 * d2) / (d1 + d2)

    t2 = t * t
    t3 = t2 * t
    h00 = 2.0 * t3 - 3.0 * t2 + 1.0
    h10 = t3 - 2.0 * t2 + t
    h01 = -2.0 * t3 + 3.0 * t2
    h11 = t3 - t2
    return h00 * y1 + h10 * m1 + h01 * y2 + h11 * m2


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


def build_hand_finger_deltas(side, fist_w):
    """Alert martial combat fist curl (preserves clean finger deformation)."""
    s = 1.0 if side == "Right" else -1.0
    f = clamp(fist_w, 0.0, 1.0)
    op = 1.0 - f
    d = {}
    finger_specs = [
        ("Index",  80.0, 96.0, 68.0, 14.0, 18.0, 10.0),
        ("Middle", 84.0, 100.0, 70.0, 18.0, 22.0, 12.0),
        ("Ring",   88.0, 102.0, 72.0, 22.0, 26.0, 14.0),
        ("Pinky",  92.0, 104.0, 74.0, 26.0, 30.0, 16.0),
    ]
    for fname, c1, c2, c3, o1, o2, o3 in finger_specs:
        d[f"{side}Hand{fname}1"] = make_euler_gltf(roll_deg=s * (o1 * op + c1 * f))
        d[f"{side}Hand{fname}2"] = make_euler_gltf(roll_deg=s * (o2 * op + c2 * f))
        d[f"{side}Hand{fname}3"] = make_euler_gltf(roll_deg=s * (o3 * op + c3 * f))

    d[f"{side}HandThumb1"] = make_euler_gltf(pitch_deg=-4.0 * op, yaw_deg=s * (-34.0 * f), roll_deg=s * (6.0 * op))
    d[f"{side}HandThumb2"] = make_euler_gltf(yaw_deg=s * (-32.0 * f), roll_deg=s * (4.0 * op))
    d[f"{side}HandThumb3"] = make_euler_gltf(yaw_deg=s * (-20.0 * f), roll_deg=s * (4.0 * op))
    return d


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


def sample_mixamo_fbx_cycle(fbx_path, order, rest_world):
    """
    Samples a looping Mixamo FBX into per-bone world-delta quaternions (in glTF space)
    and proportional Hips height, dropping the redundant final wrap frame so [0..N-1] is
    an exact closed periodic cycle. Also finds exact Left/Right foot plant phase!
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)
    m_arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    m_deps = bpy.context.evaluated_depsgraph_get()
    m_M = m_arm.matrix_world
    m_rot_w = m_M.to_quaternion().normalized()
    m_bmap = {b.name.replace("mixamorig:", ""): b.name for b in m_arm.pose.bones}

    act = m_arm.animation_data.action if m_arm.animation_data else None
    fr = act.frame_range if act else (1, 20)
    f0, f1 = int(round(fr[0])), int(round(fr[1]))
    src_fps = float(bpy.context.scene.render.fps or 30.0)

    # Mixamo loops have f1 == f0 (so cycle length is f1 - f0 frames, i.e. frames [f0 .. f1-1])
    n_cycle = max(2, f1 - f0)
    duration = n_cycle / src_fps

    mix_rest_hips_z = (m_M @ m_arm.data.bones[m_bmap["Hips"]].head_local).z
    mix_rest_world_gltf = {
        clean: bl_quat_to_gltf((m_rot_w @ m_arm.data.bones[bname].matrix_local.to_quaternion()).normalized())
        for clean, bname in m_bmap.items()
    }

    delta_cycle = {n: [] for n in order}
    hips_z_cycle = []
    l_foot_z = []
    r_foot_z = []

    identity = Quaternion((1.0, 0.0, 0.0, 0.0))
    for k in range(n_cycle):
        bpy.context.scene.frame_set(f0 + k)
        m_deps.update()
        for n in order:
            if n in m_bmap:
                pb = m_arm.pose.bones[m_bmap[n]]
                anim_gltf = bl_quat_to_gltf((m_rot_w @ pb.matrix.to_quaternion()).normalized())
                d_w = (anim_gltf @ mix_rest_world_gltf[n].inverted()).normalized()
            else:
                d_w = identity.copy()
            if delta_cycle[n] and delta_cycle[n][-1].dot(d_w) < 0.0:
                d_w = -d_w
            delta_cycle[n].append(d_w)
        hips_z_cycle.append((m_M @ m_arm.pose.bones[m_bmap["Hips"]].head).z)
        l_foot_z.append((m_M @ m_arm.pose.bones[m_bmap["LeftFoot"]].head).z)
        r_foot_z.append((m_M @ m_arm.pose.bones[m_bmap["RightFoot"]].head).z)

    l_plant_u = l_foot_z.index(min(l_foot_z)) / float(n_cycle)
    r_plant_u = r_foot_z.index(min(r_foot_z)) / float(n_cycle)
    return {
        "delta_cycle": delta_cycle,
        "hips_z_cycle": hips_z_cycle,
        "rest_hips_z": mix_rest_hips_z,
        "duration": duration,
        "n_cycle": n_cycle,
        "l_plant_u": l_plant_u,
        "r_plant_u": r_plant_u,
    }


def apply_subtle_anime_polish(q_world_by_bone, order, parents, rest_world, spine_pitch_add=-4.5, head_pitch_add=5.0, head_lock_strength=0.75):
    """
    Applies restrained, tasteful anime combat polish on top of authentic Mixamo mocap:
      - Subtle athletic forward chest poise (spine_pitch_add) so the silhouette reads sharply at 45.71 deg ortho.
      - Gently counter-rotates Head/Neck toward forward (+X target line) so Niko locks eyes on the target
        even during aggressive angled side-strafes (while live NikoHeadAim handles 3D pitch/yaw!).
    """
    identity = Quaternion((1.0, 0.0, 0.0, 0.0))
    d_world = {n: (q_world_by_bone[n] @ rest_world[n].inverted()).normalized() for n in order}
    rel_d = {}
    for n in order:
        p = parents[n]
        if p and p in d_world:
            rel_d[n] = (d_world[p].inverted() @ d_world[n]).normalized()
        else:
            rel_d[n] = d_world[n].copy()

    local_adds = {
        "Spine": make_euler_gltf(pitch_deg=spine_pitch_add * 0.30),
        "Spine1": make_euler_gltf(pitch_deg=spine_pitch_add * 0.35),
        "Spine2": make_euler_gltf(pitch_deg=spine_pitch_add * 0.35),
        "Neck": make_euler_gltf(pitch_deg=head_pitch_add * 0.35),
        "Head": make_euler_gltf(pitch_deg=head_pitch_add * 0.65),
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

    # Gently pull world Head/Neck yaw toward +X (straight toward locked target!) so eyes read locked-on!
    if head_lock_strength > 0.01 and "Head" in mod_d_world and "Neck" in mod_d_world:
        head_fwd = mod_d_world["Head"] @ Vector((1.0, 0.0, 0.0))
        cur_yaw = math.atan2(-head_fwd.z, head_fwd.x)  # glTF +Y yaw: +CCW (Left = -Z)
        corr_yaw = -cur_yaw * head_lock_strength
        corr_yaw = clamp(corr_yaw, -math.radians(48.0), math.radians(48.0))
        q_neck_corr = Quaternion(AX_YAW, corr_yaw * 0.38)
        q_head_corr = Quaternion(AX_YAW, corr_yaw * 0.62)
        mod_d_world["Neck"] = (q_neck_corr @ mod_d_world["Neck"]).normalized()
        mod_d_world["Head"] = (q_head_corr @ q_neck_corr @ mod_d_world["Head"]).normalized()
        mod_world["Neck"] = (mod_d_world["Neck"] @ rest_world["Neck"]).normalized()
        mod_world["Head"] = (mod_d_world["Head"] @ rest_world["Head"]).normalized()

    out_local = {}
    for n in order:
        p = parents[n]
        if p and p in mod_world:
            out_local[n] = (mod_world[p].inverted() @ mod_world[n]).normalized()
        else:
            out_local[n] = mod_world[n].copy()
    return out_local


def export_retargeted_lock_clip(
    out_path,
    clip_name,
    fbx_data,
    mirror,
    target_l_phase,
    order,
    parents,
    rest_local,
    rest_world,
    rest_pos,
    scale_factor,
    arm,
    deform_map,
    arm_rest_world_bl,
    spine_pitch_add=-4.5,
    head_pitch_add=5.0,
    head_lock_strength=0.75,
    fist_weight=0.78,
):
    deps = bpy.context.evaluated_depsgraph_get()
    M = arm.matrix_world
    niko_rest_hips_z = (M @ arm.data.bones[deform_map["Hips"]].head_local).z
    height_ratio = niko_rest_hips_z / max(1e-4, fbx_data["rest_hips_z"])

    # Pass 0: Measure exact Left-foot minimum phase on Niko's retargeted rig (zero Mixamo-vs-Niko phase offset!)
    n_probe = max(12, fbx_data["n_cycle"])
    probe_l_zs = []
    for k in range(n_probe):
        u_probe = float(k) / float(n_probe)
        q_world_p = {}
        for n in order:
            src_name = swap_lr_bone(n) if mirror else n
            d_w = eval_quat_periodic_cubic(fbx_data["delta_cycle"][src_name], u_probe)
            if mirror:
                d_w = mirror_gltf_world_delta(d_w)
            q_world_p[n] = (d_w @ rest_world[n]).normalized()
        q_loc_p = apply_subtle_anime_polish(q_world_p, order, parents, rest_world, spine_pitch_add=spine_pitch_add, head_pitch_add=head_pitch_add, head_lock_strength=head_lock_strength)
        mix_hz = eval_scalar_periodic_cubic(fbx_data["hips_z_cycle"], u_probe)
        hp_p = Vector((rest_pos["Hips"].x, (mix_hz * height_ratio) / scale_factor, rest_pos["Hips"].z))
        apply_pose_to_niko(arm, q_loc_p, hp_p, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()
        l_zs_p = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("LeftFoot", "LeftToeBase")] + \
                 [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("LeftFoot", "LeftToeBase")]
        probe_l_zs.append(min(l_zs_p))
    src_l_u = probe_l_zs.index(min(probe_l_zs)) / float(n_probe)
    phase_shift = (src_l_u - target_l_phase) % 1.0

    duration = fbx_data["duration"]
    num_intervals = max(12, int(round(duration * FPS)))
    actual_dur = num_intervals / FPS
    num_samples = num_intervals + 1

    r_finger_bones = [n for n in order if n.startswith("RightHand") and n != "RightHand"]
    l_finger_bones = [n for n in order if n.startswith("LeftHand") and n != "LeftHand"]
    identity = Quaternion((1.0, 0.0, 0.0, 0.0))

    f_deltas = {}
    f_deltas.update(build_hand_finger_deltas("Left", fist_weight))
    f_deltas.update(build_hand_finger_deltas("Right", fist_weight))
    q_fists = build_pose_from_deltas(rest_local, rest_world, order, parents, f_deltas, identity)

    # Pass 1: Evaluate all frames & find global minimum sole height so loop preserves natural bounce without clipping!
    raw_frames = []
    global_min_z = 999.0
    for i in range(num_samples):
        u_out = 0.0 if i == num_intervals else (float(i) / float(num_intervals))
        u_src = (u_out + phase_shift) % 1.0

        q_world = {}
        for n in order:
            src_name = swap_lr_bone(n) if mirror else n
            d_w = eval_quat_periodic_cubic(fbx_data["delta_cycle"][src_name], u_src)
            if mirror:
                d_w = mirror_gltf_world_delta(d_w)
            q_world[n] = (d_w @ rest_world[n]).normalized()

        q_local = apply_subtle_anime_polish(
            q_world, order, parents, rest_world,
            spine_pitch_add=spine_pitch_add,
            head_pitch_add=head_pitch_add,
            head_lock_strength=head_lock_strength,
        )

        # Blend clean alert combat fists onto fingers
        if fist_weight > 0.01:
            for bn in l_finger_bones + r_finger_bones:
                qa = q_local[bn]
                qb = q_fists[bn]
                if qa.dot(qb) < 0.0:
                    qb = -qb
                q_local[bn] = qa.slerp(qb, fist_weight).normalized()

        mix_hz = eval_scalar_periodic_cubic(fbx_data["hips_z_cycle"], u_src)
        hp = Vector((rest_pos["Hips"].x, (mix_hz * height_ratio) / scale_factor, rest_pos["Hips"].z))

        apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()
        l_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("LeftFoot", "LeftToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("LeftFoot", "LeftToeBase")]
        r_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("RightFoot", "RightToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("RightFoot", "RightToeBase")]
        low_z = min(min(l_zs), min(r_zs))
        global_min_z = min(global_min_z, low_z)
        raw_frames.append((q_local, hp))

    # Shift entire loop uniformly so lowest stance contact touches Z = 0.006m (preserves 100% of authentic Mixamo vertical bounce!)
    y_bias = (0.006 - global_min_z) / scale_factor

    bone_tracks_q = {n: [] for n in order}
    hips_pos_track = []
    min_foot_z_all = 999.0
    max_low_z = -999.0
    measured_l_zs = []
    for i in range(num_samples):
        q_local, hp = raw_frames[i]
        hp = hp.copy()
        hp.y += y_bias
        apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()
        l_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("LeftFoot", "LeftToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("LeftFoot", "LeftToeBase")]
        r_zs = [(M @ arm.pose.bones[deform_map[fn]].head).z for fn in ("RightFoot", "RightToeBase")] + \
               [(M @ arm.pose.bones[deform_map[fn]].tail).z for fn in ("RightFoot", "RightToeBase")]
        low_z = min(min(l_zs), min(r_zs))
        if low_z < 0.006:
            hp.y += (0.006 - low_z) / scale_factor
            low_z = 0.006
        min_foot_z_all = min(min_foot_z_all, low_z)
        max_low_z = max(max_low_z, low_z)
        if i < num_intervals:
            measured_l_zs.append(min(l_zs))

        for n in order:
            qn = q_local[n]
            if bone_tracks_q[n] and bone_tracks_q[n][-1].dot(qn) < 0.0:
                qn = -qn
            bone_tracks_q[n].append(qn)
        hips_pos_track.append(hp)

    max_loop_deg = 0.0
    for n in order:
        dot = clamp(abs(bone_tracks_q[n][0].dot(bone_tracks_q[n][-1])), 0.0, 1.0)
        max_loop_deg = max(max_loop_deg, math.degrees(2.0 * math.acos(dot)))
    meas_l_u = measured_l_zs.index(min(measured_l_zs)) / float(num_intervals)

    times = [round(i / FPS, 5) for i in range(num_samples)]
    bones_out = []
    for n in order:
        q_flat = []
        for q in bone_tracks_q[n]:
            q_flat.extend(q_to_gltf_arr(q))
        entry = {"name": n, "times": times, "q": q_flat}
        if n == "Hips":
            pos_flat = []
            for p in hips_pos_track:
                pos_flat.extend([round(p.x, 5), round(p.y, 5), round(p.z, 5)])
            entry["posTimes"] = times
            entry["pos"] = pos_flat
        bones_out.append(entry)

    clip_json = {
        "name": clip_name,
        "duration": round(actual_dur, 4),
        "fps": FPS,
        "lastFrame": num_intervals,
        "inplace": True,
        "times": times,
        "bones": bones_out,
    }
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(clip_json, f, separators=(",", ":"))

    print(
        f"EXPORTED {os.path.basename(out_path):18s}: {num_samples}f ({actual_dur:.4f}s @ 60fps) "
        f"mirror={str(mirror):5s} L_plant_u={meas_l_u:.3f} (tgt={target_l_phase:.3f}) "
        f"minFootZ={min_foot_z_all:.4f}m maxLowZ={max_low_z:.4f}m loopSeam={max_loop_deg:.4f} deg"
    )


def main():
    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()

    # Pre-sample all 6 Mixamo source FBX clips
    src_specs = {
        "jog_fr":   os.path.join(SRC_FBX_DIR, "Jog Forward Diagonal.fbx"),
        "jog_l":    os.path.join(SRC_FBX_DIR, "jog-side-strafe.fbx"),
        "jog_br":   os.path.join(SRC_FBX_DIR, "Jog Backward Diagonal (1).fbx"),
        "jog_b":    os.path.join(SRC_FBX_DIR, "Jog Backward.fbx"),
        "run_l":    os.path.join(SRC_FBX_DIR, "running-side-Strafe.fbx"),
        "run_b":    os.path.join(SRC_FBX_DIR, "Running Backward (1).fbx"),
    }
    sampled = {k: sample_mixamo_fbx_cycle(p, order, rest_world) for k, p in src_specs.items()}

    # Load refined Niko rig once for ground pinning & verification
    arm, deform_map, arm_rest_world_bl = setup_niko_armature()

    # Export all 10 retargeted & mirrored clips (Jog tier + Run tier)
    exports = [
        # --- JOG TIER (aligned to jog.json L_plant=0.350) ---
        ("lock-jog-fr.json", "lockJogFR", sampled["jog_fr"], False, JOG_TARGET_L_PHASE, -4.0, 4.5, 0.72),
        ("lock-jog-fl.json", "lockJogFL", sampled["jog_fr"], True,  JOG_TARGET_L_PHASE, -4.0, 4.5, 0.72),
        ("lock-jog-l.json",  "lockJogL",  sampled["jog_l"],  False, JOG_TARGET_L_PHASE, -5.0, 5.5, 0.78),
        ("lock-jog-r.json",  "lockJogR",  sampled["jog_l"],  True,  JOG_TARGET_L_PHASE, -5.0, 5.5, 0.78),
        ("lock-jog-br.json", "lockJogBR", sampled["jog_br"], False, JOG_TARGET_L_PHASE, -4.5, 5.0, 0.75),
        ("lock-jog-bl.json", "lockJogBL", sampled["jog_br"], True,  JOG_TARGET_L_PHASE, -4.5, 5.0, 0.75),
        ("lock-jog-b.json",  "lockJogB",  sampled["jog_b"],  False, JOG_TARGET_L_PHASE, -5.0, 5.5, 0.72),
        # --- RUN TIER (aligned to run.json L_plant=0.193) ---
        ("lock-run-l.json",  "lockRunL",  sampled["run_l"],  False, RUN_TARGET_L_PHASE, -5.0, 5.5, 0.78),
        ("lock-run-r.json",  "lockRunR",  sampled["run_l"],  True,  RUN_TARGET_L_PHASE, -5.0, 5.5, 0.78),
        ("lock-run-b.json",  "lockRunB",  sampled["run_b"],  False, RUN_TARGET_L_PHASE, -5.0, 5.5, 0.72),
    ]

    for fname, cname, fdata, mir, tgt_u, sp_add, hd_add, hd_lock in exports:
        export_retargeted_lock_clip(
            out_path=os.path.join(LOCAL_DATA, fname),
            clip_name=cname,
            fbx_data=fdata,
            mirror=mir,
            target_l_phase=tgt_u,
            order=order,
            parents=parents,
            rest_local=rest_local,
            rest_world=rest_world,
            rest_pos=rest_pos,
            scale_factor=scale_factor,
            arm=arm,
            deform_map=deform_map,
            arm_rest_world_bl=arm_rest_world_bl,
            spine_pitch_add=sp_add,
            head_pitch_add=hd_add,
            head_lock_strength=hd_lock,
            fist_weight=0.78,
        )


if __name__ == "__main__":
    main()
