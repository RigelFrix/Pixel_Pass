r"""
Converts RigelFrix.github.io's Colossus Boss GLB (assets/models/boss.glb) into a clean
Unity-ready FBX model and texture under Assets/Characters/Boss/.

- Preserves all 22 clean Mixamo deform bones (Hips..RightToeBase)
- Scales by RigelFrix BOSS_SCALE = 2.65 (~2.44 m colossus height) with soles planted at Y = 0
- Preserves Unity +Z forward facing (boss.glb already faces +Z in glTF -> -Y in Blender)
- Smooths normals and extracts BossBaseColor texture cleanly

Run from repo root:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/export-boss-to-unity.py
"""

import json
import os
import struct

import bpy
import mathutils

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
RIGEL_ROOT = os.path.abspath(os.path.join(REPO_ROOT, "..", "RigelFrix.github.io"))
BOSS_GLB = os.path.join(RIGEL_ROOT, "assets", "models", "boss.glb")

OUT_ROOT = os.path.join(REPO_ROOT, "Assets", "Characters", "Boss")
OUT_MODELS = os.path.join(OUT_ROOT, "Models")
OUT_TEXTURES = os.path.join(OUT_ROOT, "Textures")

BOSS_SCALE = 2.65  # world-boss.js line 33: 0.92m * 2.65 = ~2.44m colossus height

os.makedirs(OUT_MODELS, exist_ok=True)
os.makedirs(OUT_TEXTURES, exist_ok=True)


def strip_mixamo(name: str) -> str:
    for prefix in ("mixamorig:", "mixamorig1:", "mixamorig2:", "mixamorig"):
        if name.startswith(prefix):
            return name[len(prefix):]
    return name


def extract_glb_images(glb_path: str):
    with open(glb_path, "rb") as f:
        data = f.read()
    magic, _, _ = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF":
        raise RuntimeError(f"Invalid GLB: {glb_path}")
    json_len, _ = struct.unpack_from("<II", data, 12)
    gltf = json.loads(data[20 : 20 + json_len].decode("utf-8"))
    bin_offset = 20 + json_len
    bin_len, _ = struct.unpack_from("<II", data, bin_offset)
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
        ext = ".jpg" if ("jpeg" in mime or "jpg" in mime) else ".png"
        base_name = img.get("name") or f"BossTex_{idx}"
        safe_name = "".join(c if (c.isalnum() or c in "_-") else "_" for c in base_name)
        out_path = os.path.join(OUT_TEXTURES, f"{safe_name}{ext}")
        with open(out_path, "wb") as out_f:
            out_f.write(raw)
        saved.append(out_path)
    return saved


def main():
    print("=== 1. Extracting Boss textures ===")
    textures = extract_glb_images(BOSS_GLB)
    for t in textures:
        print(f"  Extracted {os.path.relpath(t, REPO_ROOT)}")

    print("=== 2. Importing boss.glb & normalizing to Unity +Z forward, Y=0 soles, scale 2.65 ===")
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=BOSS_GLB)

    arm = next((o for o in bpy.data.objects if o.type == "ARMATURE"), None)
    if arm is None:
        raise RuntimeError("No Armature found in boss.glb")
    arm.name = "Armature"

    # Strip stray unparented helper meshes (e.g., glTF Icosphere bone shapes)
    for obj in list(bpy.data.objects):
        if obj.type == "MESH" and obj.parent != arm:
            bpy.data.objects.remove(obj, do_unlink=True)

    for bone in arm.data.bones:
        clean = strip_mixamo(bone.name)
        if bone.name != clean:
            bone.name = clean

    meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.parent == arm]
    if not meshes:
        raise RuntimeError("No skinned mesh parented to Armature in boss.glb")
    for obj in meshes:
        obj.name = "ColossusBoss_Mesh"
        obj.data.name = "ColossusBoss_Mesh"
        for vg in obj.vertex_groups:
            clean = strip_mixamo(vg.name)
            if vg.name != clean:
                vg.name = clean
        for poly in obj.data.polygons:
            poly.use_smooth = True

    # Measure lowest sole Z in Blender (= glTF Y)
    bpy.context.view_layer.update()
    min_z = min((obj.matrix_world @ v.co).z for obj in meshes for v in obj.data.vertices)
    max_z = max((obj.matrix_world @ v.co).z for obj in meshes for v in obj.data.vertices)
    print(f"  Raw Blender Z(up)=[{min_z:.5f}, {max_z:.5f}] -> height={max_z - min_z:.5f}m")

    # Apply sole shift & BOSS_SCALE = 2.65 (no Z rotation needed: boss.glb +Z fwd is already Blender -Y -> Unity +Z)
    arm.location = (0.0, 0.0, -min_z * BOSS_SCALE)
    arm.rotation_mode = "XYZ"
    arm.rotation_euler = (0.0, 0.0, 0.0)
    arm.scale = (BOSS_SCALE, BOSS_SCALE, BOSS_SCALE)

    bpy.context.view_layer.update()
    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    final_min_z = min((obj.matrix_world @ v.co).z for obj in meshes for v in obj.data.vertices)
    final_max_z = max((obj.matrix_world @ v.co).z for obj in meshes for v in obj.data.vertices)
    print(f"  Final Blender Z(up)=[{final_min_z:.4f}, {final_max_z:.4f}] -> height={final_max_z - final_min_z:.4f}m, bones={len(arm.data.bones)}")

    out_fbx = os.path.join(OUT_MODELS, "ColossusBoss.fbx")
    bpy.ops.export_scene.fbx(
        filepath=out_fbx,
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
    print(f"=== DONE: Exported {os.path.relpath(out_fbx, REPO_ROOT)} ===")


if __name__ == "__main__":
    main()
