"""
Reusable multi-view Blender 5.2 camera-aware animation preview & biomechanical audit tool for Niko.

Evaluates any Niko JSON animation clip from Pixel_Pass's ACTUAL angled orthographic gameplay camera
(`CameraOrbitMath.DefaultPitchDegrees = 45.710593 deg`, `initialYawDegrees = 225 deg`,
`followDistance = 16 m`, `playerChestHeight = 1.2 m`, `fallbackOrthographicSize = 7.75`)
alongside anatomical Side/Front views and a 3/4 depth view (see Docs/animation-direction.md).

Usage (Blender 5.2 headless):
  blender --background --python Tools/niko_anim_camera_preview.py -- ^
    --clip Assets/Characters/Niko/Data/running-flip-kick.json ^
    --out <output_png> ^
    [--frames 0,5,11,15,18,21,25,30,37,44] ^
    [--ortho-scale 4.2] ^
    [--gameplay-scale] ^
    [--audit-all]
"""
import argparse
import json
import math
import os
import sys
import bpy
from mathutils import Quaternion, Vector

REPO = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
LOCAL_DATA = os.path.join(REPO, "Assets", "Characters", "Niko", "Data")
REST_JSON = os.path.join(LOCAL_DATA, "niko-rest-pose.json")
NIKO_FBX = os.path.join(REPO, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")

# Exact Pixel_Pass / RigelFrix gameplay camera constants (CameraOrbitMath.cs & DefaultCameraSettings.asset)
GAME_PITCH_DEG = 45.710593       # atan2(58, sqrt(40^2 + 40^2))
GAME_FOLLOW_DIST = 16.0          # followDistance
GAME_CHEST_HEIGHT = 1.20         # playerChestHeight
GAME_ORTHO_HALF_HEIGHT = 7.75    # fallbackOrthographicSize (15.5 m full vertical span at 1.0x zoom)


def gltf_arr_to_q(arr):
    return Quaternion((arr[3], arr[0], arr[1], arr[2])).normalized()


def gltf_vec_to_bl(v):
    # glTF RH (+X fwd, +Y up, +Z right) -> Blender FBX space (-Y fwd, +Z up, -X right)
    return Vector((-v.z, -v.x, v.y))


def gltf_q_to_bl(q):
    return Quaternion((q.w, -q.z, -q.x, q.y)).normalized()


def compute_gameplay_ortho_offset_bl(rel_yaw_from_front_deg, pitch_deg=GAME_PITCH_DEG, distance=GAME_FOLLOW_DIST):
    """
    Computes the exact Blender camera offset vector from framing target at `pitch_deg` elevation
    and `rel_yaw_from_front_deg` around Niko (where Niko faces -Y, Niko's right is -X, up is +Z):
      - 0 deg   : directly in front of Niko (-Y)
      - 45 deg  : front-right 45 deg diagonal (exact Unity initialYaw=225 deg when Niko faces +Z!)
      - 90 deg  : pure right-side cross-screen view (-X)
      - 135 deg : rear-right 45 deg diagonal (Niko moving diagonally away/up-screen)
      - 180 deg : directly behind Niko (+Y)
    """
    p_rad = math.radians(pitch_deg)
    a_rad = math.radians(rel_yaw_from_front_deg)
    horiz = math.cos(p_rad) * distance
    vert = math.sin(p_rad) * distance
    # Niko front = (0, -1, 0), Niko right = (-1, 0, 0)
    ox = -math.sin(a_rad) * horiz
    oy = -math.cos(a_rad) * horiz
    return Vector((ox, oy, vert))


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


def setup_niko_armature():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=NIKO_FBX)
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    deform_map = {b.name.replace("mixamorig:", ""): b.name for b in arm.data.bones}
    arm_rest_world_bl = {}
    mw3 = arm.matrix_world.to_3x3()
    for clean, full in deform_map.items():
        b = arm.data.bones[full]
        arm_rest_world_bl[clean] = (mw3 @ b.matrix_local.to_3x3()).to_quaternion().normalized()
    return arm, deform_map, arm_rest_world_bl


def apply_pose_to_niko(arm, q_local, hips_pos_gltf, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl):
    wq = {}
    for name in order:
        p = parents[name]
        wq[name] = (wq[p] @ q_local[name]).normalized() if (p and p in wq) else q_local[name].copy()

    for name in order:
        if name not in deform_map:
            continue
        pb = arm.pose.bones[deform_map[name]]
        d_gltf = (wq[name] @ rest_world[name].inverted()).normalized()
        target_world_bl = (gltf_q_to_bl(d_gltf) @ arm_rest_world_bl[name]).normalized()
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


def joint_bend_deg(p_parent, p_mid, p_child):
    v1 = (p_mid - p_parent).normalized()
    v2 = (p_child - p_mid).normalized()
    return math.degrees(math.acos(max(-1.0, min(1.0, v1.dot(v2)))))


def pick_default_frames(n_frames, clip_data, count=10):
    beats = []
    for k in ("pivotFrame", "takeoffFrame", "flipApexFrame", "contactFrame", "followThroughFrame", "landFrame",
              "rollStartFrame", "rollApexFrame", "handPushFrame", "cancelFrame", "apexFrame", "plantFrame"):
        if k in clip_data and isinstance(clip_data[k], int) and 0 <= clip_data[k] < n_frames:
            beats.append(clip_data[k])
    chosen = sorted(set([0, n_frames - 1] + beats))
    while len(chosen) < min(count, n_frames):
        # Insert midpoint of largest frame gap
        best_gap, best_mid = -1, 0
        for a, b in zip(chosen, chosen[1:]):
            if b - a > best_gap:
                best_gap = b - a
                best_mid = (a + b) // 2
        if best_gap <= 1:
            break
        chosen.append(best_mid)
        chosen.sort()
    return chosen[:count]


def parse_args():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1 :]
    else:
        argv = []
    ap = argparse.ArgumentParser(description="Multi-view 45.71-deg orthographic gameplay preview & audit for Niko JSON clips.")
    ap.add_argument("--clip", required=True, help="Path to Niko JSON clip file")
    ap.add_argument("--out", required=True, help="Output PNG contact sheet path")
    ap.add_argument("--frames", default="", help="Comma-separated frame indices (auto-selected if omitted)")
    ap.add_argument("--ortho-scale", type=float, default=4.2, help="Close-study orthographic width in meters (default 4.2)")
    ap.add_argument("--tile-size", type=int, default=320, help="Per-tile square resolution in pixels (default 320)")
    ap.add_argument("--gameplay-scale", action="store_true", help="Append a true 1.0x gameplay zoom (ortho_scale=15.5) row")
    ap.add_argument("--audit-all", action="store_true", help="Print biomechanical audit metrics for every frame")
    return ap.parse_args(argv)


def main():
    args = parse_args()
    clip_path = args.clip if os.path.isabs(args.clip) else os.path.normpath(os.path.join(REPO, args.clip))
    out_png = args.out if os.path.isabs(args.out) else os.path.normpath(os.path.join(REPO, args.out))

    with open(clip_path, "r", encoding="utf-8") as f:
        clip = json.load(f)

    order, parents, rest_local, rest_world, rest_pos, scale_factor = load_rest_pose()
    bone_map = {b["name"]: b["q"] for b in clip["bones"]}
    hips_entry = next(b for b in clip["bones"] if b["name"] == "Hips")
    hips_pos_flat = hips_entry.get("pos", [])
    n_frames = len(clip["times"]) if "times" in clip else len(bone_map["Hips"]) // 4

    if args.frames.strip():
        key_frames = [max(0, min(n_frames - 1, int(tok.strip()))) for tok in args.frames.split(",") if tok.strip()]
    else:
        key_frames = pick_default_frames(n_frames, clip, count=10)

    arm, deform_map, arm_rest_world_bl = setup_niko_armature()
    deps = bpy.context.evaluated_depsgraph_get()

    # Optional biomechanical audit across all frames (or key frames)
    audit_frames = list(range(n_frames)) if args.audit_all else key_frames
    print(f"=== CAMERA-AWARE AUDIT: {os.path.basename(clip_path)} ({n_frames} frames, dur={clip.get('duration', 0):.4f}s) ===")
    print(f"Gameplay Camera: ORTHO pitch={GAME_PITCH_DEG:.2f} deg, dist={GAME_FOLLOW_DIST:.1f}m, chestAnchor={GAME_CHEST_HEIGHT:.2f}m, orthoHalfH={GAME_ORTHO_HALF_HEIGHT:.2f}m")
    print(f"Preview Frames: {key_frames}")
    print("F  | hipY   | LFootZ  RFootZ  | LShinAng RShinAng | LElbAng RElbAng | LHandCh RHandCh | MaxStepDeg")

    prev_q = None
    for fi in range(n_frames):
        q_local = {bn: (gltf_arr_to_q(bone_map[bn][fi * 4 : fi * 4 + 4]) if bn in bone_map else rest_local[bn].copy()) for bn in order}
        if hips_pos_flat and (fi * 3 + 2) < len(hips_pos_flat):
            hp = Vector((hips_pos_flat[fi * 3], hips_pos_flat[fi * 3 + 1], hips_pos_flat[fi * 3 + 2]))
        else:
            hp = rest_pos["Hips"].copy()

        max_step, max_bone = 0.0, ""
        if prev_q is not None:
            for bn in ("Hips", "Spine", "Spine2", "Head", "LeftUpLeg", "LeftLeg", "RightUpLeg", "RightLeg", "LeftArm", "LeftForeArm", "RightArm", "RightForeArm"):
                ang = math.degrees(2.0 * math.acos(min(1.0, abs(prev_q[bn].dot(q_local[bn])))))
                if ang > max_step:
                    max_step, max_bone = ang, bn
        prev_q = q_local

        if fi not in audit_frames:
            continue

        apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
        deps.update()
        M = arm.matrix_world
        head_of = lambda bn: M @ arm.pose.bones[deform_map[bn]].head
        tail_of = lambda bn: M @ arm.pose.bones[deform_map[bn]].tail

        hip_y = head_of("Hips").z
        lf_z = min(head_of("LeftFoot").z, tail_of("LeftFoot").z, head_of("LeftToeBase").z, tail_of("LeftToeBase").z)
        rf_z = min(head_of("RightFoot").z, tail_of("RightFoot").z, head_of("RightToeBase").z, tail_of("RightToeBase").z)
        l_shin = joint_bend_deg(head_of("LeftUpLeg"), head_of("LeftLeg"), head_of("LeftFoot"))
        r_shin = joint_bend_deg(head_of("RightUpLeg"), head_of("RightLeg"), head_of("RightFoot"))
        l_elb = joint_bend_deg(head_of("LeftArm"), head_of("LeftForeArm"), head_of("LeftHand"))
        r_elb = joint_bend_deg(head_of("RightArm"), head_of("RightForeArm"), head_of("RightHand"))
        chest = head_of("Spine2")
        lh_ch = (head_of("LeftHand") - chest).length
        rh_ch = (head_of("RightHand") - chest).length
        print(f"{fi:02d} | {hip_y:6.3f} | {lf_z:7.3f} {rf_z:7.3f} | {l_shin:8.1f} {r_shin:8.1f} | {l_elb:7.1f} {r_elb:7.1f} | {lh_ch:7.3f} {rh_ch:7.3f} | {max_step:5.1f} ({max_bone})")

    # Render setup: Workbench with clear lighting + ground grid reference + ground contact shadow disc
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.resolution_x = args.tile_size
    scene.render.resolution_y = args.tile_size
    scene.render.film_transparent = False
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "OBJECT"
    scene.world = bpy.data.worlds.new("AnimPreviewWorld")
    scene.world.color = (0.15, 0.17, 0.21)

    bpy.ops.mesh.primitive_plane_add(size=40.0, location=(0.0, 0.0, 0.0))
    ground = bpy.context.active_object
    ground.color = (0.30, 0.32, 0.36, 1.0)

    # Subtle forward direction marker arrow strip on ground (-Y is Niko forward in Blender)
    bpy.ops.mesh.primitive_plane_add(size=1.0, location=(0.0, -1.1, 0.002))
    fwd_bar = bpy.context.active_object
    fwd_bar.scale = (0.10, 1.4, 1.0)
    fwd_bar.color = (0.26, 0.56, 0.88, 1.0)

    # Ground contact shadow disc under pelvis (models NikoContactShadow for true ground-vs-air readability!)
    bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=0.42, depth=0.004, location=(0.0, 0.0, 0.003))
    shadow_disc = bpy.context.active_object
    shadow_disc.color = (0.09, 0.10, 0.13, 1.0)

    cam_data = bpy.data.cameras.new("EvalCam")
    cam_obj = bpy.data.objects.new("EvalCam", cam_data)
    scene.collection.objects.link(cam_obj)
    scene.camera = cam_obj

    anchor = Vector((0.0, -0.05, 1.05))
    views = [
        # Primary: Actual 45.71 deg Orthographic Gameplay Cameras (front-diagonal, rear-diagonal, cross-screen)
        ("game_front45", "ORTHO", args.ortho_scale, anchor + compute_gameplay_ortho_offset_bl(45.0), anchor),
        ("game_rear45",  "ORTHO", args.ortho_scale, anchor + compute_gameplay_ortho_offset_bl(135.0), anchor),
        ("game_side90",  "ORTHO", args.ortho_scale, anchor + compute_gameplay_ortho_offset_bl(90.0), anchor),
        # Secondary: Anatomical Level Side & Front Orthographic Views
        ("anat_side",    "ORTHO", args.ortho_scale, Vector((-6.0, -0.05, 1.05)), anchor),
        ("anat_front",   "ORTHO", args.ortho_scale, Vector((0.0, -6.0, 1.05)), anchor),
        # Tertiary: Low 3/4 Perspective Hero View (depth overlap & rotational continuity)
        ("hero_3q",      "PERSP", 45.0,             Vector((-2.8, -3.3, 1.50)), anchor),
    ]
    if args.gameplay_scale:
        views.append(
            ("game_1x_scale", "ORTHO", GAME_ORTHO_HALF_HEIGHT * 2.0, anchor + compute_gameplay_ortho_offset_bl(45.0), anchor)
        )

    out_dir = os.path.dirname(out_png)
    os.makedirs(out_dir, exist_ok=True)
    tile_paths = []

    for vname, cam_type, cam_param, cam_pos, cam_tgt in views:
        cam_data.type = cam_type
        if cam_type == "ORTHO":
            cam_data.ortho_scale = cam_param
        else:
            cam_data.lens = cam_param
        cam_obj.location = cam_pos
        cam_obj.rotation_euler = (cam_tgt - cam_pos).normalized().to_track_quat("-Z", "Y").to_euler()

        row_paths = []
        for fi in key_frames:
            q_local = {bn: (gltf_arr_to_q(bone_map[bn][fi * 4 : fi * 4 + 4]) if bn in bone_map else rest_local[bn].copy()) for bn in order}
            if hips_pos_flat and (fi * 3 + 2) < len(hips_pos_flat):
                hp = Vector((hips_pos_flat[fi * 3], hips_pos_flat[fi * 3 + 1], hips_pos_flat[fi * 3 + 2]))
            else:
                hp = rest_pos["Hips"].copy()
            apply_pose_to_niko(arm, q_local, hp, order, parents, rest_world, rest_pos, scale_factor, deform_map, arm_rest_world_bl)
            deps.update()

            hips_world = arm.matrix_world @ arm.pose.bones[deform_map["Hips"]].head
            shadow_disc.location = (hips_world.x, hips_world.y, 0.003)
            # Subtle contact shadow shrink with altitude for honest airborne height cue
            s_scale = max(0.55, 1.0 - max(0.0, hips_world.z - 0.90) * 0.25)
            shadow_disc.scale = (s_scale, s_scale, 1.0)

            tp = os.path.join(out_dir, f"_camprev_{vname}_f{fi:02d}.png")
            scene.render.filepath = tp
            bpy.ops.render.render(write_still=True)
            row_paths.append(tp)
        tile_paths.append(row_paths)

    imgs = [[bpy.data.images.load(p) for p in row] for row in tile_paths]
    w, h = imgs[0][0].size
    cols, rows = len(key_frames), len(views)
    W, H = w * cols, h * rows
    sheet = bpy.data.images.new("CameraEvalSheet", width=W, height=H, alpha=False)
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

    # Clean up per-tile temporary PNGs
    for row in tile_paths:
        for tp in row:
            try:
                os.remove(tp)
            except OSError:
                pass

    row_labels = ", ".join(v[0] for v in views)
    print(f"CAMERA_PREVIEW_SAVED: {out_png} ({W}x{H}, rows=[{row_labels}], frames={key_frames})")


if __name__ == "__main__":
    main()
