r"""
Converts RigelFrix.github.io Niko GLB assets (body, hair, modular clothes) and niko-eyes.png
into clean Unity-ready FBX models and PNG textures under Assets/Characters/Niko/.

Run from repo root:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/export-niko-to-unity.py
"""

import json
import math
import os
import struct
import sys

import bpy
import mathutils

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
RIGEL_ROOT = os.path.abspath(os.path.join(REPO_ROOT, "..", "RigelFrix.github.io"))
OUT_ROOT = os.path.join(REPO_ROOT, "Assets", "Characters", "Niko")
OUT_MODELS = os.path.join(OUT_ROOT, "Models")
OUT_TEXTURES = os.path.join(OUT_ROOT, "Textures")
OUT_EYES = os.path.join(OUT_TEXTURES, "Eyes")

os.makedirs(OUT_MODELS, exist_ok=True)
os.makedirs(OUT_TEXTURES, exist_ok=True)
os.makedirs(OUT_EYES, exist_ok=True)

PREVIOUS_HEIGHT = 2.17
FACE_REF_CROWN = 44.0
FACE_REF_NOSE_X = 510.5
FACE_REF_NOSE_Y = 192.0
EYE_FIT = {"gap": 28.0, "width": 39.0, "height": 37.0, "raise": 7.0}
HAIR_FIT = {"scale": 1.1, "x": 0.005, "y": -0.02, "z": 0.01}
EYE_LAYERS = ["Sclera", "Iris", "Lash", "Brow", "Shut"]

GLB_SOURCES = {
    "body": os.path.join(RIGEL_ROOT, "assets", "niko", "niko.glb"),
    "hair": os.path.join(RIGEL_ROOT, "assets", "niko", "hair.glb"),
    "top": os.path.join(RIGEL_ROOT, "assets", "niko", "clothes", "top-adventurer.glb"),
    "bottom": os.path.join(RIGEL_ROOT, "assets", "niko", "clothes", "bottom-shorts.glb"),
    "shoes": os.path.join(RIGEL_ROOT, "assets", "niko", "clothes", "shoes-boots.glb"),
    "cape": os.path.join(RIGEL_ROOT, "assets", "niko", "clothes", "cape-wanderer.glb"),
}
EYES_PNG = os.path.join(RIGEL_ROOT, "assets", "niko-eyes.png")


def strip_mixamo(name: str) -> str:
    for prefix in ("mixamorig:", "mixamorig1:", "mixamorig2:", "mixamorig"):
        if name.startswith(prefix):
            return name[len(prefix):]
    return name


def extract_glb_images(glb_path: str, prefix: str):
    """Extracts embedded images directly from a GLB binary chunk to PNG/JPG files."""
    with open(glb_path, "rb") as f:
        data = f.read()
    magic, version, length = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF":
        raise RuntimeError(f"Not a valid GLB: {glb_path}")
    json_len, json_type = struct.unpack_from("<II", data, 12)
    gltf = json.loads(data[20 : 20 + json_len].decode("utf-8"))
    bin_offset = 20 + json_len
    bin_len, bin_type = struct.unpack_from("<II", data, bin_offset)
    bin_data = data[bin_offset + 8 : bin_offset + 8 + bin_len]

    saved = []
    for idx, img in enumerate(gltf.get("images", [])):
        bv_idx = img.get("bufferView")
        if bv_idx is None:
            continue
        bv = gltf["bufferViews"][bv_idx]
        start = bv.get("byteOffset", 0)
        end = start + bv["byteLength"]
        raw = bin_data[start:end]
        mime = img.get("mimeType", "image/png")
        ext = ".jpg" if "jpeg" in mime or "jpg" in mime else ".png"
        base_name = img.get("name") or f"{prefix}_{idx}"
        safe_name = "".join(c if (c.isalnum() or c in "_-") else "_" for c in base_name)
        out_path = os.path.join(OUT_TEXTURES, f"{prefix}_{safe_name}{ext}")
        with open(out_path, "wb") as out_f:
            out_f.write(raw)
        saved.append((base_name, out_path))
    return saved


def slice_eye_atlas():
    """Slices niko-eyes.png (5x2 grid) into 10 mip-safe PNGs and computes paintBox bounds per eye."""
    src_img = bpy.data.images.load(EYES_PNG)
    w, h = src_img.size[0], src_img.size[1]
    tile_w = w // 5
    tile_h = h // 2
    # Blender stores pixels bottom-to-top (row 0 in image file = top half in Blender y=[tile_h..h-1])
    pixels = list(src_img.pixels[:])
    paint_boxes = {}

    for row, side_tag in ((0, "L"), (1, "R")):
        # Alpha bounds across sclera (col 0) and lash (col 2), top-down pixel coordinates like Canvas 2D
        min_x, min_y, max_x, max_y = tile_w, tile_h, 0, 0

        for col, layer_name in enumerate(EYE_LAYERS):
            out_img = bpy.data.images.new(
                name=f"NikoEye_{side_tag}_{layer_name}",
                width=tile_w,
                height=tile_h,
                alpha=True,
                float_buffer=False,
            )
            tile_pixels = [0.0] * (tile_w * tile_h * 4)
            for ty in range(tile_h):
                # ty=0 is bottom of tile in Blender; top-down y is (tile_h - 1 - ty)
                src_y = (h - 1 - (row * tile_h + (tile_h - 1 - ty)))
                for tx in range(tile_w):
                    src_x = col * tile_w + tx
                    si = (src_y * w + src_x) * 4
                    di = (ty * tile_w + tx) * 4
                    r, g, b, a = pixels[si], pixels[si + 1], pixels[si + 2], pixels[si + 3]
                    tile_pixels[di] = r
                    tile_pixels[di + 1] = g
                    tile_pixels[di + 2] = b
                    tile_pixels[di + 3] = a
                    if col in (0, 2) and (a * 255.0) >= 24.0:
                        top_y = tile_h - 1 - ty
                        if tx < min_x:
                            min_x = tx
                        if top_y < min_y:
                            min_y = top_y
                        if tx + 1 > max_x:
                            max_x = tx + 1
                        if top_y + 1 > max_y:
                            max_y = top_y + 1

            out_img.pixels[:] = tile_pixels
            out_img.filepath_raw = os.path.join(OUT_EYES, f"NikoEye_{side_tag}_{layer_name}.png")
            out_img.file_format = "PNG"
            out_img.save()
            bpy.data.images.remove(out_img)

        paint_boxes[row] = (
            min_x / float(tile_w),
            min_y / float(tile_h),
            max_x / float(tile_w),
            max_y / float(tile_h),
        )

    bpy.data.images.remove(src_img)
    return paint_boxes


def blender_to_gltf(v: mathutils.Vector):
    """Inverse of Blender's glTF import axis map: glTF (x,y,z) -> Blender (x,-z,y)."""
    return (v.x, v.z, -v.y)


def gltf_to_blender(xg: float, yg: float, zg: float) -> mathutils.Vector:
    return mathutils.Vector((xg, -zg, yg))


def compute_face_anchor_gltf(mesh_obj):
    """Exact port of world-niko.js faceAnchor() in glTF space."""
    me = mesh_obj.data
    mw = mesh_obj.matrix_world
    crown = -1e9
    pts = []
    for v in me.vertices:
        xg, yg, zg = blender_to_gltf(mw @ v.co)
        pts.append((xg, yg, zg))
        if yg > crown:
            crown = yg

    profile = {}
    for xg, yg, zg in pts:
        if abs(zg) > 0.006 or yg < crown * 0.7:
            continue
        key = round(yg * 1e4)
        if key not in profile or xg > profile[key]:
            profile[key] = xg

    line = sorted(((k / 1e4, x) for k, x in profile.items()), key=lambda p: p[0])
    front = max(x for _, x in line)
    nose = max(line, key=lambda p: p[1])
    sharpest = 0.0
    for i, (y, x) in enumerate(line):
        if x < front * 0.97 or i == 0 or i == len(line) - 1:
            continue
        spike = x - max(line[i - 1][1], line[i + 1][1])
        if spike > sharpest:
            sharpest = spike
            nose = (y, x)
    nose_y, nose_x = nose
    scale = (crown - nose_y) / (FACE_REF_NOSE_Y - FACE_REF_CROWN)
    return nose_x, nose_y, crown, scale, pts


def compute_hair_gltf_vertices(body_pts_gltf):
    """Exact port of world-niko.js seatHair() + HAIR_FIT in glTF space."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=GLB_SOURCES["hair"])
    hair_obj = next(o for o in bpy.data.objects if o.type == "MESH")
    mw = hair_obj.matrix_world
    me = hair_obj.data

    # World-space glTF vertices + +90 deg Y rotation: (x, y, z) -> (z, y, -x)
    raw_verts = []
    for v in me.vertices:
        xg, yg, zg = blender_to_gltf(mw @ v.co)
        raw_verts.append((zg, yg, -xg))

    n = len(raw_verts)
    cx = sum(p[0] for p in raw_verts) / n
    cy = sum(p[1] for p in raw_verts) / n
    cz = sum(p[2] for p in raw_verts) / n

    max_y = max(p[1] for p in body_pts_gltf)
    skull_pts = [p for p in body_pts_gltf if p[1] >= max_y - 0.12]
    sx = sum(p[0] for p in skull_pts) / max(1, len(skull_pts))
    sy = sum(p[1] for p in skull_pts) / max(1, len(skull_pts))
    sz = sum(p[2] for p in skull_pts) / max(1, len(skull_pts))

    skull_half = max(math.hypot(p[0] - sx, p[2] - sz) for p in skull_pts)
    hair_half = max(math.hypot(p[0] - cx, p[2] - cz) for p in raw_verts)
    fit = (skull_half * 1.28) / max(hair_half, 1e-4)

    final_verts = []
    for hx, hy, hz in raw_verts:
        # Center at origin around centroid, scale by fit -> local around skull origin
        lx = (hx - cx) * fit
        ly = (hy - cy) * fit
        lz = (hz - cz) * fit
        # Apply HAIR_FIT in skull-pivot space, then translate to skull center in body glTF space
        fx = lx * HAIR_FIT["scale"] + HAIR_FIT["x"] + sx
        fy = ly * HAIR_FIT["scale"] + HAIR_FIT["y"] + sy
        fz = lz * HAIR_FIT["scale"] + HAIR_FIT["z"] + sz
        final_verts.append((fx, fy, fz))

    polys = [list(p.vertices) for p in me.polygons]
    uvs = None
    if me.uv_layers.active:
        uv_layer = me.uv_layers.active.data
        uvs = [[(uv_layer[li].uv.x, uv_layer[li].uv.y) for li in p.loop_indices] for p in me.polygons]

    return final_verts, polys, uvs


def remove_stray_objects():
    for obj in list(bpy.data.objects):
        if obj.type == "MESH" and obj.name.startswith("Icosphere") and obj.parent is None:
            bpy.data.objects.remove(obj, do_unlink=True)


def normalize_armature_names(arm_obj):
    for bone in arm_obj.data.bones:
        clean = strip_mixamo(bone.name)
        if bone.name != clean:
            bone.name = clean
    for obj in bpy.data.objects:
        if obj.type == "MESH" and obj.parent == arm_obj:
            for vg in obj.vertex_groups:
                clean = strip_mixamo(vg.name)
                if vg.name != clean:
                    vg.name = clean


def apply_unity_character_transform(arm_obj, scale_factor: float, min_y_gltf: float):
    """
    Shifts soles to Z=0 (Blender up), rotates -90 deg around Z so nose faces Blender -Y
    (Unity +Z forward), and scales to 2.17 m total height. Applies cleanly to Armature + meshes.
    """
    # Shift armature down by min_y_gltf along Blender Z, rotate -90 deg around Z, scale uniformly
    arm_obj.location = (0.0, 0.0, -min_y_gltf * scale_factor)
    arm_obj.rotation_mode = "XYZ"
    arm_obj.rotation_euler = (0.0, 0.0, -math.pi / 2.0)
    arm_obj.scale = (scale_factor, scale_factor, scale_factor)

    bpy.context.view_layer.update()
    bpy.ops.object.select_all(action="DESELECT")
    arm_obj.select_set(True)
    for obj in bpy.data.objects:
        if obj.type == "MESH" and obj.parent == arm_obj:
            obj.select_set(True)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()


def bake_face_outline_mask(body_obj, body_pts_gltf):
    """
    Stores vertex color RGBA=(1,1,1,mask) on Niko_Body where mask=0 on the front face
    (x > 0.025 && y > 0.775 && |z| < 0.095 in raw glTF space) so Stylized/Character Lit's
    outline pass keeps facial features crisp while outlining chin & skull contours.
    """
    me = body_obj.data
    if "Color" in me.color_attributes:
        me.color_attributes.remove(me.color_attributes["Color"])
    col_attr = me.color_attributes.new(name="Color", type="BYTE_COLOR", domain="CORNER")
    for poly in me.polygons:
        for loop_idx in poly.loop_indices:
            vi = me.loops[loop_idx].vertex_index
            xg, yg, zg = body_pts_gltf[vi]
            in_face = (xg > 0.025) and (yg > 0.775) and (abs(zg) < 0.095)
            alpha = 0.0 if in_face else 1.0
            col_attr.data[loop_idx].color = (1.0, 1.0, 1.0, alpha)


def create_skinned_eye_decals(body_obj, arm_obj, paint_boxes, nose_x, nose_y, crown, face_scale, body_pts_gltf):
    """
    Creates skinned face-patch meshes (Niko_Eye_L, Niko_Eye_R, Niko_Brow_L, Niko_Brow_R)
    matching world-niko.js paintEyes() with identical bone weights from Niko_Body.
    """
    src_me = body_obj.data
    on_head = [
        (yg > nose_y - (crown - nose_y) * 0.4) and (xg > nose_x * 0.45)
        for (xg, yg, zg) in body_pts_gltf
    ]

    # Collect front-face triangles
    src_tris = []
    for poly in src_me.polygons:
        verts = list(poly.vertices)
        # Fan triangulate if any quad exists
        for i in range(1, len(verts) - 1):
            tri = (verts[0], verts[i], verts[i + 1])
            if on_head[tri[0]] and on_head[tri[1]] and on_head[tri[2]]:
                src_tris.append(tri)

    specs = [
        ("Niko_Eye_L", "Niko_Eye_L_Mat", 0, +1.0, 0.0005),
        ("Niko_Eye_R", "Niko_Eye_R_Mat", 1, -1.0, 0.0005),
        ("Niko_Brow_L", "Niko_Brow_L_Mat", 0, +1.0, 0.0009),
        ("Niko_Brow_R", "Niko_Brow_R_Mat", 1, -1.0, 0.0009),
    ]

    created = []
    for obj_name, mat_name, row, side, normal_offset in specs:
        u0, v0, u1, v1 = paint_boxes[row]
        near = FACE_REF_NOSE_X + (side * EYE_FIT["gap"]) * 0.5
        far = near + side * EYE_FIT["width"]
        left = min(near, far)
        bottom = FACE_REF_NOSE_Y - EYE_FIT["raise"]

        vert_map = {}
        new_verts = []
        new_uvs_per_vert = []
        src_vert_list = []
        new_faces = []

        for tri in src_tris:
            f = []
            for vi in tri:
                if vi not in vert_map:
                    vert_map[vi] = len(new_verts)
                    src_v = src_me.vertices[vi]
                    # Tiny outward normal offset in raw unscaled mesh space (0.0005 * 2.19 ≈ 1.1 mm)
                    pos = src_v.co + src_v.normal * normal_offset
                    new_verts.append(tuple(pos))
                    xg, yg, zg = body_pts_gltf[vi]
                    px = FACE_REF_NOSE_X - zg / face_scale
                    py = FACE_REF_NOSE_Y - (yg - nose_y) / face_scale
                    u = u0 + ((px - left) / EYE_FIT["width"]) * (u1 - u0)
                    v_three = v0 + ((py - (bottom - EYE_FIT["height"])) / EYE_FIT["height"]) * (v1 - v0)
                    # Convert top-down Three.js V (flipY=false) to bottom-up Unity/Blender V
                    v_unity = 1.0 - v_three
                    new_uvs_per_vert.append((u, v_unity))
                    src_vert_list.append(vi)
                f.append(vert_map[vi])
            new_faces.append(tuple(f))

        me = bpy.data.meshes.new(obj_name)
        me.from_pydata(new_verts, [], new_faces)
        me.update()

        uv_layer = me.uv_layers.new(name="UVMap")
        for poly in me.polygons:
            for li in poly.loop_indices:
                vi = me.loops[li].vertex_index
                uv_layer.data[li].uv = new_uvs_per_vert[vi]

        # Smooth shading
        for poly in me.polygons:
            poly.use_smooth = True

        mat = bpy.data.materials.new(name=mat_name)
        me.materials.append(mat)

        obj = bpy.data.objects.new(obj_name, me)
        bpy.context.collection.objects.link(obj)
        obj.parent = arm_obj

        # Copy vertex groups & skin weights identically from Niko_Body
        for vg in body_obj.vertex_groups:
            obj.vertex_groups.new(name=vg.name)

        for new_vi, old_vi in enumerate(src_vert_list):
            for g in src_me.vertices[old_vi].groups:
                vg_name = body_obj.vertex_groups[g.group].name
                obj.vertex_groups[vg_name].add([new_vi], g.weight, "REPLACE")

        mod = obj.modifiers.new(name="Armature", type="ARMATURE")
        mod.object = arm_obj
        created.append(obj)

    return created


def export_fbx(filepath: str):
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=False,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        use_space_transform=True,
        bake_space_transform=False,
        object_types={"ARMATURE", "MESH"},
        use_mesh_modifiers=False,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        armature_nodetype="NULL",
        bake_anim=False,
        path_mode="COPY",
        embed_textures=False,
        axis_forward="-Z",
        axis_up="Y",
    )


def main():
    print("=== 1. Extracting textures & slicing niko-eyes.png ===")
    for prefix, key in (("Body", "body"), ("Top", "top"), ("Bottom", "bottom"), ("Shoes", "shoes"), ("Cape", "cape")):
        saved = extract_glb_images(GLB_SOURCES[key], prefix)
        for orig, path in saved:
            print(f"  Extracted {orig} -> {os.path.relpath(path, REPO_ROOT)}")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    paint_boxes = slice_eye_atlas()
    print(f"  Sliced 10 eye tiles -> paintBoxes={paint_boxes}")

    print("=== 2. Computing exact RigelFrix scale, sole plant, and hair fit ===")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=GLB_SOURCES["body"])
    remove_stray_objects()
    body_arm = bpy.data.objects["Armature"]
    normalize_armature_names(body_arm)
    body_obj = next(o for o in bpy.data.objects if o.type == "MESH" and o.parent == body_arm)
    body_obj.name = "Niko_Body"
    body_obj.data.name = "Niko_Body"

    nose_x, nose_y, crown, face_scale, body_pts_gltf = compute_face_anchor_gltf(body_obj)
    head_bone_raw_bl = body_arm.matrix_world @ body_arm.data.bones["Head"].head_local

    # Compute exact hair vertices in body glTF space (in a separate clean scene)
    hair_verts_gltf, hair_polys, hair_uvs = compute_hair_gltf_vertices(body_pts_gltf)

    all_y = [p[1] for p in body_pts_gltf] + [p[1] for p in hair_verts_gltf]
    min_y_gltf = min(all_y)
    max_y_gltf = max(all_y)
    scale_factor = PREVIOUS_HEIGHT / max(0.001, max_y_gltf - min_y_gltf)
    print(f"  Body+Hair raw Y=[{min_y_gltf:.5f}, {max_y_gltf:.5f}] -> scale_factor={scale_factor:.6f} (target={PREVIOUS_HEIGHT} m)")

    print("=== 3. Exporting Niko_Body.fbx (with skinned Eye/Brow decals & face outline mask) ===")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=GLB_SOURCES["body"])
    remove_stray_objects()
    arm = bpy.data.objects["Armature"]
    normalize_armature_names(arm)
    body_obj = next(o for o in bpy.data.objects if o.type == "MESH" and o.parent == arm)
    body_obj.name = "Niko_Body"
    body_obj.data.name = "Niko_Body"
    for poly in body_obj.data.polygons:
        poly.use_smooth = True

    bake_face_outline_mask(body_obj, body_pts_gltf)
    create_skinned_eye_decals(body_obj, arm, paint_boxes, nose_x, nose_y, crown, face_scale, body_pts_gltf)
    apply_unity_character_transform(arm, scale_factor, min_y_gltf)

    # Record transformed Head bone world position in Blender (for Hair pivot alignment)
    head_pos_bl = arm.matrix_world @ arm.data.bones["Head"].head_local
    bb_z = [(body_obj.matrix_world @ mathutils.Vector(c)).z for c in body_obj.bound_box]
    bb_y = [(body_obj.matrix_world @ mathutils.Vector(c)).y for c in body_obj.bound_box]
    print(f"  Niko_Body final Blender Z(up)=[{min(bb_z):.4f}, {max(bb_z):.4f}], Y(-fwd)=[{min(bb_y):.4f}, {max(bb_y):.4f}]")
    print(f"  Head bone Blender pos={tuple(round(v, 5) for v in head_pos_bl)}")
    export_fbx(os.path.join(OUT_MODELS, "Niko_Body.fbx"))

    print("=== 4. Exporting Niko_Hair.fbx (pivoted cleanly at Head bone origin, +Z forward in Unity) ===")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    rot_m = mathutils.Matrix.Rotation(-math.pi / 2.0, 4, "Z")
    hair_verts_bl = []
    for xg, yg, zg in hair_verts_gltf:
        v_bl = gltf_to_blender(xg, yg, zg)
        v_bl = rot_m @ (v_bl * scale_factor) + mathutils.Vector((0.0, 0.0, -min_y_gltf * scale_factor))
        # Local relative to Head bone position in character root axes
        hair_verts_bl.append(tuple(v_bl - head_pos_bl))

    hair_me = bpy.data.meshes.new("Niko_Hair")
    hair_me.from_pydata(hair_verts_bl, [], hair_polys)
    hair_me.update()
    for poly in hair_me.polygons:
        poly.use_smooth = True
    if hair_uvs:
        uv_layer = hair_me.uv_layers.new(name="UVMap")
        for p_idx, poly in enumerate(hair_me.polygons):
            for l_offset, li in enumerate(poly.loop_indices):
                uv_layer.data[li].uv = hair_uvs[p_idx][l_offset]
    hair_mat = bpy.data.materials.new(name="Niko_Hair_Mat")
    hair_me.materials.append(hair_mat)
    hair_obj = bpy.data.objects.new("Niko_Hair", hair_me)
    bpy.context.collection.objects.link(hair_obj)
    export_fbx(os.path.join(OUT_MODELS, "Niko_Hair.fbx"))

    print("=== 5. Exporting modular clothing FBXs (Top, Bottom, Shoes, Cape) ===")
    clothes_map = [
        ("top", "Top_Adventurer.fbx"),
        ("bottom", "Bottom_Shorts.fbx"),
        ("shoes", "Shoes_Boots.fbx"),
        ("cape", "Cape_Wanderer.fbx"),
    ]
    for key, out_name in clothes_map:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=GLB_SOURCES[key])
        remove_stray_objects()
        c_arm = bpy.data.objects["Armature"]
        normalize_armature_names(c_arm)
        for obj in bpy.data.objects:
            if obj.type == "MESH" and obj.parent == c_arm:
                for poly in obj.data.polygons:
                    poly.use_smooth = True
        apply_unity_character_transform(c_arm, scale_factor, min_y_gltf)
        out_path = os.path.join(OUT_MODELS, out_name)
        export_fbx(out_path)
        mesh_names = [o.name for o in bpy.data.objects if o.type == "MESH"]
        print(f"  Exported {out_name}: bones={len(c_arm.data.bones)}, meshes={mesh_names}")

    print("=== DONE: All Niko FBX models & textures exported cleanly ===")


if __name__ == "__main__":
    main()
