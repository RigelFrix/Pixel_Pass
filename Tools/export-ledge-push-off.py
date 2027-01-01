"""
Converts and refines Assets/Characters/Niko/SourceFBX/Jump From Wall.fbx into
Assets/Characters/Niko/Data/ledge-push-off.json for Pixel_Pass (Niko 65-bone rig),
and optionally renders a 6-frame visual verification strip on Art/Niko/Niko_Source.blend.

Usage (Blender 5.2 headless):
  blender --background --python Tools/export-ledge-push-off.py -- --preview <png_path>
"""
import json
import math
import os
import sys
import bpy
from mathutils import Matrix, Quaternion, Vector

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "SourceFBX", "Jump From Wall.fbx")
REST_JSON = os.path.join(REPO, "Assets", "Characters", "Niko", "Data", "niko-rest-pose.json")
HANG_REFINED = os.path.join(REPO, "Assets", "Characters", "Niko", "Data", "climb-hang-refined.json")
HANG_JSON = HANG_REFINED if os.path.exists(HANG_REFINED) else os.path.normpath(os.path.join(REPO, "..", "RigelFrix.github.io", "assets", "niko", "climb-hang.json"))
FALL_JSON = os.path.normpath(os.path.join(REPO, "..", "RigelFrix.github.io", "assets", "niko", "fall-run.json"))
OUT_JSON = os.path.join(REPO, "Assets", "Characters", "Niko", "Data", "ledge-push-off.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")

# Output clip parameters (snappy athletic 0.7333s @ 60fps = 45 samples / lastFrame = 44)
OUT_FPS = 60.0
LAST_FRAME = 44
NUM_SAMPLES = LAST_FRAME + 1
DURATION = LAST_FRAME / OUT_FPS  # 0.7333s


def smoothstep(edge0, edge1, x):
    if abs(edge1 - edge0) < 1e-6:
        return 1.0 if x >= edge1 else 0.0
    t = max(0.0, min(1.0, (x - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def bl_quat_to_gltf(bq):
    """
    Exact SO(3) conversion (det = +1):
    Blender world (-Y fwd, +Z up, -X right) -> glTF (+X fwd, +Y up, +Z right).
    Vector map: (x_b, y_b, z_b) -> (-y_b, z_b, -x_b).
    """
    q = bq.normalized()
    return Quaternion((q.w, -q.y, q.z, -q.x)).normalized()


def gltf_arr_to_q(arr):
    # JSON stores [x, y, z, w]; mathutils.Quaternion takes (w, x, y, z)
    return Quaternion((arr[3], arr[0], arr[1], arr[2])).normalized()


def q_to_gltf_arr(q):
    qn = q.normalized()
    return [round(qn.x, 5), round(qn.y, 5), round(qn.z, 5), round(qn.w, 5)]


def slerp_shortest(qa, qb, t):
    q1 = qa.normalized()
    q2 = qb.normalized()
    if q1.dot(q2) < 0.0:
        q2 = -q2
    return q1.slerp(q2, max(0.0, min(1.0, t))).normalized()


def remap_source_frame(u):
    """
    C1-continuous monotonic athletic time remap from normalized u in [0..1] to Mixamo source
    frame [5.0..35.0] (zero discontinuities or frame skips):
    - Compresses sluggish pre-push wall hang (f5..f15 in 0.00..0.24u)
    - Carries expressive aerial spin smoothly through apex (f15..f28 in 0.24..0.74u)
    - Completes the 180-degree turn smoothly into fall-run (f28..f35 in 0.74..1.00u)
    """
    u = max(0.0, min(1.0, u))
    pts = [(0.0, 5.0), (0.24, 15.0), (0.74, 28.0), (1.0, 35.0)]
    # Fritsch-Carlson monotonic cubic Hermite tangents (strictly C1 and oscillation-free)
    n = len(pts)
    h = [pts[i + 1][0] - pts[i][0] for i in range(n - 1)]
    d = [(pts[i + 1][1] - pts[i][1]) / h[i] for i in range(n - 1)]
    m = [0.0] * n
    m[0] = d[0]
    m[-1] = d[-1]
    for i in range(1, n - 1):
        m[i] = 0.5 * (d[i - 1] + d[i]) if (d[i - 1] * d[i] > 0.0) else 0.0

    for i in range(n - 1):
        u0, y0 = pts[i]
        u1, y1 = pts[i + 1]
        if u <= u1 or i == n - 2:
            t = max(0.0, min(1.0, (u - u0) / (u1 - u0)))
            t2 = t * t
            t3 = t2 * t
            h00 = 2.0 * t3 - 3.0 * t2 + 1.0
            h10 = t3 - 2.0 * t2 + t
            h01 = -2.0 * t3 + 3.0 * t2
            h11 = t3 - t2
            return h00 * y0 + h10 * h[i] * m[i] + h01 * y1 + h11 * h[i] * m[i + 1]
    return pts[-1][1]


def build_rest_pose(rest_data):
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
    return order, parents, rest_local, rest_world, rest_pos


def load_clip_first_pose(path):
    data = json.load(open(path, "r", encoding="utf-8"))
    quats = {}
    hips_pos = None
    for b in data["bones"]:
        name = b["name"]
        quats[name] = gltf_arr_to_q(b["q"][:4])
        if name == "Hips" and b.get("pos"):
            hips_pos = Vector((b["pos"][0], b["pos"][1], b["pos"][2]))
    return quats, hips_pos


def extract_and_refine():
    rest_data = json.load(open(REST_JSON, "r", encoding="utf-8"))
    order, parents, niko_rest_local, niko_rest_world, niko_rest_pos = build_rest_pose(rest_data)
    hang_q0, hang_hips_pos = load_clip_first_pose(HANG_JSON)
    fall_q0, fall_hips_pos = load_clip_first_pose(FALL_JSON)

    # Import raw Mixamo reference FBX into clean scene
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=SRC_FBX)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    deps = bpy.context.evaluated_depsgraph_get()

    # Map clean bone names (without mixamorig:) to armature bones
    bone_map = {}
    for b in arm.pose.bones:
        clean = b.name.replace("mixamorig:", "")
        bone_map[clean] = b.name

    # Compute Mixamo armature rest world rotations (in Blender world -> glTF space)
    arm_rot_w = arm.matrix_world.to_quaternion().normalized()
    mix_rest_world_gltf = {}
    for clean, bname in bone_map.items():
        rest_bl_q = (arm_rot_w @ arm.data.bones[bname].matrix_local.to_quaternion()).normalized()
        mix_rest_world_gltf[clean] = bl_quat_to_gltf(rest_bl_q)

    # Sample raw world-space rotation deltas from Mixamo FBX along our athletic time remap
    raw_deltas = []     # list of dict[name -> gltf world delta quat]
    raw_hip_yaws = []   # unwrapped hip yaw in radians (positive = turning right toward +180 deg)
    raw_hips_z = []     # Blender world Z height for vertical curve inspection
    raw_hips_y = []     # Blender world +Y outward travel

    M = arm.matrix_world

    def eval_frame(frame_float):
        f_int = int(math.floor(frame_float))
        sub = frame_float - f_int
        bpy.context.scene.frame_set(f_int, subframe=sub)
        deps.update()

    def measure_hip_yaw_rad():
        # Projected LeftUpLeg -> RightUpLeg hip-line vector in Blender XY plane (avoids Euler pitch gimbal)
        l_pb = arm.pose.bones[bone_map["LeftUpLeg"]]
        r_pb = arm.pose.bones[bone_map["RightUpLeg"]]
        lp = M @ l_pb.head
        rp = M @ r_pb.head
        rl = Vector((lp.x - rp.x, lp.y - rp.y, 0.0))
        if rl.length < 1e-5:
            return 0.0
        rl.normalize()
        fwd = Vector((rl.y, -rl.x, 0.0))
        return math.atan2(-fwd.x, -fwd.y)

    prev_unwrapped = None
    for i in range(NUM_SAMPLES):
        u = i / float(LAST_FRAME)
        sf = remap_source_frame(u)
        eval_frame(sf)

        deltas = {}
        for name in order:
            if name in bone_map:
                pb = arm.pose.bones[bone_map[name]]
                anim_bl_q = (arm_rot_w @ pb.matrix.to_quaternion()).normalized()
                anim_gltf_q = bl_quat_to_gltf(anim_bl_q)
                # World-space rotation delta from Mixamo rest pose
                deltas[name] = (anim_gltf_q @ mix_rest_world_gltf[name].inverted()).normalized()
            else:
                deltas[name] = Quaternion((1.0, 0.0, 0.0, 0.0))
        raw_deltas.append(deltas)

        hy = measure_hip_yaw_rad()
        if prev_unwrapped is None:
            unwrapped = hy
        else:
            diff = math.atan2(math.sin(hy - prev_unwrapped), math.cos(hy - prev_unwrapped))
            unwrapped = prev_unwrapped + diff
        prev_unwrapped = unwrapped
        raw_hip_yaws.append(unwrapped)

        hp = M @ arm.pose.bones[bone_map["Hips"]].head
        raw_hips_z.append(hp.z)
        raw_hips_y.append(hp.y)

    # Zero-align initial yaw offset (raw Mixamo f5 starts at ~+6.2 deg off-axis)
    # and normalize measured hip yaw into a crisp monotonic 0..1 yawCurve spanning exact 180 deg!
    yaw_start = raw_hip_yaws[0]
    yaw_end = raw_hip_yaws[-1]
    yaw_span = max(1e-4, yaw_end - yaw_start)

    yaw_curve = []
    max_so_far = 0.0
    for i in range(NUM_SAMPLES):
        u = i / float(LAST_FRAME)
        raw_norm = (raw_hip_yaws[i] - yaw_start) / yaw_span
        # Smooth monotonic floor + clean 0.0 start / 1.0 finish (zero overshoot!)
        shaped = max(0.0, min(1.0, raw_norm))
        if i == 0:
            shaped = 0.0
        elif i == LAST_FRAME:
            shaped = 1.0
        # Keep hands square to the ledge during initial coil (u < 0.08)
        if u < 0.08:
            shaped *= smoothstep(0.0, 0.08, u)
        if shaped < max_so_far:
            shaped = max_so_far
        max_so_far = shaped
        yaw_curve.append(shaped)

    # Smooth yawCurve slightly with 3-tap box pass (keeping endpoints locked 0 and 1)
    for _ in range(2):
        sm = yaw_curve[:]
        for i in range(1, LAST_FRAME):
            sm[i] = 0.25 * yaw_curve[i - 1] + 0.5 * yaw_curve[i] + 0.25 * yaw_curve[i + 1]
        yaw_curve = sm
    yaw_curve[0] = 0.0
    yaw_curve[-1] = 1.0

    # Retarget onto Niko's exact 65-bone hierarchy:
    # 1. Strip initial yaw_start alignment & extracted root yawCurve (turning right = -PI about +Y in glTF RH!)
    # 2. Blend opening coil (u = 0..0.14) cleanly from climb-hang.json f0
    # 3. Blend closing descent (u = 0.72..1.00) cleanly into fall-run.json f0 (zero-pop airborne handoff!)
    bone_tracks_q = {name: [] for name in order}
    hips_pos_track = []

    z0 = raw_hips_z[0]
    z_max = max(raw_hips_z)
    out0 = raw_hips_y[0]
    out_end = raw_hips_y[-1]

    # Compute normalized root outward curve (0..1) and up curve for metadata inspection
    # Note: runtime ballistic physics drives real world position & gravity; root stays informational
    up_curve = []
    for i in range(NUM_SAMPLES):
        u = i / float(LAST_FRAME)
        # In glTF RH (+X fwd, +Y up, +Z right): turning right by angle theta is rotation about +Y by -theta!
        strip_angle_gltf = -(yaw_start + yaw_curve[i] * math.pi)
        q_strip = Quaternion(Vector((0.0, 1.0, 0.0)), -strip_angle_gltf).normalized()

        # Reconstruct Niko world rotations with extracted root yaw stripped
        niko_world = {}
        for name in order:
            d_world = (q_strip @ raw_deltas[i][name]).normalized()
            niko_world[name] = (d_world @ niko_rest_world[name]).normalized()

        # Convert back to Niko local bone quaternions
        niko_local = {}
        for name in order:
            p = parents[name]
            if p and p in niko_world:
                niko_local[name] = (niko_world[p].inverted() @ niko_world[name]).normalized()
            else:
                niko_local[name] = niko_world[name].copy()

        # Artistic seam refinement:
        # (A) Opening grip & shoulder continuity from climb-hang f0 (u = 0.00 -> 0.14)
        w_start = 1.0 - smoothstep(0.0, 0.14, u)
        # (B) Closing airborne descent pose settle into fall-run f0 (u = 0.62 -> 1.00)
        #     so legs & head open smoothly out of the aerial tuck to spot the landing cleanly
        w_end = smoothstep(0.62, 1.0, u)
        w_head_end = smoothstep(0.55, 0.92, u)

        for name in order:
            q = niko_local[name]
            if w_start > 1e-4 and name in hang_q0:
                # Blend torso/arms strongly from ClimbHang for zero-pop release; keep Mixamo knee coil punchy
                bw = w_start if ("Leg" not in name and "Foot" not in name and "Toe" not in name) else (w_start * 0.55)
                q = slerp_shortest(q, hang_q0[name], bw)
            if name in fall_q0:
                ew = w_head_end if name in ("Neck", "Head") else w_end
                if ew > 1e-4:
                    q = slerp_shortest(q, fall_q0[name], ew)

            # Enforce quaternion hemisphere continuity across frames (dot >= 0)
            if bone_tracks_q[name]:
                prev_q = bone_tracks_q[name][-1]
                if prev_q.dot(q) < 0.0:
                    q = -q
            bone_tracks_q[name].append(q)

        # Subtle local Hips Y/X offset blending cleanly from climb-hang -> athletic coil -> fall-run
        # (Horizontal travel & ballistic lift are stripped so real physics drives world root with zero double-lift!)
        base_h = hang_hips_pos if hang_hips_pos is not None else niko_rest_pos["Hips"]
        end_h = fall_hips_pos if fall_hips_pos is not None else niko_rest_pos["Hips"]
        t_pos = smoothstep(0.0, 1.0, u)
        coil_dip = -0.025 * math.sin(smoothstep(0.0, 0.25, u) * math.pi)
        h_x = base_h.x * (1.0 - t_pos) + end_h.x * t_pos
        h_y = base_h.y * (1.0 - t_pos) + end_h.y * t_pos + coil_dip
        h_z = 0.0
        hips_pos_track.append((h_x, h_y, h_z))

        up_norm = (raw_hips_z[i] - z0) / max(1e-4, z_max - z0)
        up_curve.append(round(up_norm, 4))

    times = [round(i / OUT_FPS, 5) for i in range(NUM_SAMPLES)]
    bones_out = []
    for name in order:
        q_flat = []
        for q in bone_tracks_q[name]:
            q_flat.extend(q_to_gltf_arr(q))
        entry = {"name": name, "times": times, "q": q_flat}
        if name == "Hips":
            pos_flat = []
            for p in hips_pos_track:
                pos_flat.extend([round(p[0], 5), round(p[1], 5), round(p[2], 5)])
            entry["posTimes"] = times
            entry["pos"] = pos_flat
        bones_out.append(entry)

    clip_json = {
        "name": "ledgePushOff",
        "duration": round(DURATION, 4),
        "fps": OUT_FPS,
        "lastFrame": LAST_FRAME,
        "apexFrame": 22,
        "yawDeltaDeg": -180.0,
        "authoredUpMax": 0.48,
        "times": times,
        "yawCurve": [round(v, 4) for v in yaw_curve],
        "upCurve": up_curve,
        "bones": bones_out,
    }

    os.makedirs(os.path.dirname(OUT_JSON), exist_ok=True)
    with open(OUT_JSON, "w", encoding="utf-8") as f:
        json.dump(clip_json, f, separators=(",", ":"))

    print(f"EXPORTED {OUT_JSON} ({os.path.getsize(OUT_JSON)} bytes)")
    print(f"  duration={DURATION:.4f}s frames={NUM_SAMPLES} lastFrame={LAST_FRAME} fps={OUT_FPS}")
    print(f"  raw yaw span={math.degrees(yaw_span):.1f} deg (start={math.degrees(yaw_start):.1f}, end={math.degrees(yaw_end):.1f})")
    print(f"  raw rise={z_max - z0:.3f}m, raw outward={out_end - out0:.3f}m")
    print(f"  yawCurve samples: {[round(yaw_curve[k], 3) for k in (0, 6, 11, 16, 22, 28, 34, 40, 44)]}")

    return clip_json, order, parents, niko_rest_world, niko_rest_pos


def render_preview(clip_json, order, parents, niko_rest_world, preview_path):
    """Applies the exported clip onto Niko_Body.fbx (the exact Unity rig) and renders a 6-frame contact sheet."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=NIKO_FBX)
    arm = next((o for o in bpy.data.objects if o.type == "ARMATURE"), None)
    if not arm:
        print("PREVIEW_SKIP: no armature in Niko_Body.fbx")
        return

    arm.data.pose_position = "POSE"
    arm_rot_w = arm.matrix_world.to_quaternion().normalized()

    def gltf_q_to_bl(gq):
        # Inverse of (-y, z, -x, w): (x_g, y_g, z_g) -> (-z_g, -x_g, y_g)
        return Quaternion((gq.w, -gq.z, -gq.x, gq.y)).normalized()

    deform_map = {}
    for pb in arm.pose.bones:
        deform_map[pb.name.replace("mixamorig:", "")] = pb.name

    arm_rest_world_bl = {}
    for name, bname in deform_map.items():
        arm_rest_world_bl[name] = (arm_rot_w @ arm.data.bones[bname].matrix_local.to_quaternion()).normalized()

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.resolution_x = 340
    scene.render.resolution_y = 340
    scene.render.film_transparent = False
    scene.world = bpy.data.worlds.new("PreviewWorld")
    scene.world.color = (0.16, 0.18, 0.22)

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_obj = bpy.data.objects.new("PreviewCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    bone_lookup = {b["name"]: b for b in clip_json["bones"]}
    sample_indices = [0, 7, 15, 22, 33, 44]
    yaw_curve = clip_json["yawCurve"]

    # Niko_Body.fbx is 2.114m tall (soles at Z=0, facing -Y)
    cam_pos = Vector((-4.2, 1.8, 2.2))
    target = Vector((0.0, 0.45, 1.15))
    direction = (target - cam_pos).normalized()
    cam_obj.location = cam_pos
    cam_obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()

    # Wall reference slab on the -Y side (ledge lip at Z = 1.90m)
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0.0, -0.58, 0.95))
    wall = bpy.context.active_object
    wall.name = "PreviewWallSlab"
    wall.scale = (1.6, 0.22, 1.90)

    frame_paths = []
    tmp_dir = os.path.dirname(preview_path)
    deps = bpy.context.evaluated_depsgraph_get()

    for idx_i, s_idx in enumerate(sample_indices):
        u = s_idx / float(LAST_FRAME)
        yaw_rad_gltf = -yaw_curve[s_idx] * math.pi  # right turn in glTF RH
        q_root_gltf = Quaternion(Vector((0.0, 1.0, 0.0)), yaw_rad_gltf).normalized()

        world_gltf = {}
        for name in order:
            q_arr = bone_lookup[name]["q"][s_idx * 4 : s_idx * 4 + 4]
            ql = gltf_arr_to_q(q_arr)
            p = parents[name]
            if p and p in world_gltf:
                world_gltf[name] = (world_gltf[p] @ ql).normalized()
            else:
                world_gltf[name] = (q_root_gltf @ ql).normalized()

        for name in order:
            if name not in deform_map:
                continue
            bname = deform_map[name]
            pb = arm.pose.bones[bname]
            pb.rotation_mode = "QUATERNION"
            delta_gltf = (world_gltf[name] @ niko_rest_world[name].inverted()).normalized()
            delta_bl = gltf_q_to_bl(delta_gltf)
            target_world_bl = (delta_bl @ arm_rest_world_bl[name]).normalized()

            p = parents[name]
            if p and p in deform_map:
                p_delta_gltf = (world_gltf[p] @ niko_rest_world[p].inverted()).normalized()
                p_world_bl = (gltf_q_to_bl(p_delta_gltf) @ arm_rest_world_bl[p]).normalized()
                parent_rest_bl = arm_rest_world_bl[p]
                rest_rel = parent_rest_bl.inverted() @ arm_rest_world_bl[name]
                anim_rel = p_world_bl.inverted() @ target_world_bl
                pb.rotation_quaternion = (rest_rel.inverted() @ anim_rel).normalized()
            else:
                pb.rotation_quaternion = (arm_rest_world_bl[name].inverted() @ target_world_bl).normalized()

        out_disp = 1.15 * u
        arc_lift = 0.65 * 4.0 * u * (1.0 - u)
        arm.location = Vector((0.0, out_disp, arc_lift))
        deps.update()

        def ppos(bn):
            return arm.matrix_world @ arm.pose.bones[deform_map[bn]].head

        l_hip, l_knee, l_foot = ppos("LeftUpLeg"), ppos("LeftLeg"), ppos("LeftFoot")
        r_hip, r_knee, r_foot = ppos("RightUpLeg"), ppos("RightLeg"), ppos("RightFoot")
        rl = Vector((l_hip.x - r_hip.x, l_hip.y - r_hip.y, 0.0)).normalized()
        fwd_bl = Vector((rl.y, -rl.x, 0.0))
        lk_fwd = (l_knee - (l_hip + l_foot) * 0.5).dot(fwd_bl)
        rk_fwd = (r_knee - (r_hip + r_foot) * 0.5).dot(fwd_bl)
        print(f"  VERIFY f{s_idx:02d} (u={u:.2f}, yaw={yaw_curve[s_idx]*180:5.1f}deg): lKneeFwd={lk_fwd:+.3f} rKneeFwd={rk_fwd:+.3f}")

        fp = os.path.join(tmp_dir, f"_lpo_f{idx_i}.png")
        scene.render.filepath = fp
        bpy.ops.render.render(write_still=True)
        frame_paths.append(fp)

    # Stitch 6 frames horizontally into one PNG contact sheet using Blender Image API
    imgs = [bpy.data.images.load(p) for p in frame_paths]
    w, h = imgs[0].size
    strip = bpy.data.images.new("LedgePushOffStrip", width=w * len(imgs), height=h, alpha=False)
    strip_px = [0.0] * (w * len(imgs) * h * 4)
    for idx_i, im in enumerate(imgs):
        px = list(im.pixels)
        for y in range(h):
            src_row = y * w * 4
            dst_row = (y * (w * len(imgs)) + idx_i * w) * 4
            strip_px[dst_row : dst_row + w * 4] = px[src_row : src_row + w * 4]
    strip.pixels = strip_px
    strip.filepath_raw = preview_path
    strip.file_format = "PNG"
    strip.save()
    for p in frame_paths:
        if os.path.exists(p):
            os.remove(p)
    print("PREVIEW_SAVED:", preview_path)


if __name__ == "__main__":
    clip_json, order, parents, rest_w, rest_p = extract_and_refine()
    if "--preview" in sys.argv:
        idx = sys.argv.index("--preview")
        if idx + 1 < len(sys.argv):
            render_preview(clip_json, order, parents, rest_w, sys.argv[idx + 1])
