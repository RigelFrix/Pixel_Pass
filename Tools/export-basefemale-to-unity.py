r"""
Exports BaseFemale.fbx and BaseFemale_Palette.png cleanly from Art/Characters/BaseFemale_Source.blend
for Unity 6 URP (Pixel_Pass):
  - Exports Armature pruned to exact 67 deform bones (65 mixamorig:* + eye.L + eye.R) with
    zero CTRL/MCH helper bones and zero constraints.
  - Exports BaseFemale_Head (preserving all 14 Shape Keys / 13 BlendShapes and custom split normals)
    and BaseFemale_Body (watertight Kawaii-inspired sculpted female body).
  - Plants soles cleanly at Z = 0.0 while keeping BaseFemale_Source.blend unmodified at 1.513932 m.
  - Extracts packed skin/face palette image to Assets/Characters/BaseFemale/Textures/BaseFemale_Palette.png.

Run from repo root:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/export-basefemale-to-unity.py
"""

import os
import bpy

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
BLEND_SRC = os.path.join(REPO_ROOT, "Art", "Characters", "BaseFemale_Source.blend")
OUT_FBX = os.path.join(REPO_ROOT, "Assets", "Characters", "BaseFemale", "Models", "BaseFemale.fbx")
OUT_TEX = os.path.join(REPO_ROOT, "Assets", "Characters", "BaseFemale", "Textures", "BaseFemale_Palette.png")


def prune_to_deform_bones(arm_obj):
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="POSE")
    for pb in arm_obj.pose.bones:
        for c in list(pb.constraints):
            pb.constraints.remove(c)
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)

    if arm_obj.animation_data:
        arm_obj.animation_data_clear()

    bpy.ops.object.mode_set(mode="EDIT")
    ebones = arm_obj.data.edit_bones
    to_remove = [eb for eb in ebones if not eb.use_deform]
    for eb in ebones:
        if eb.use_deform:
            p = eb.parent
            while p is not None and not p.use_deform:
                p = p.parent
            eb.parent = p
    for eb in to_remove:
        ebones.remove(eb)
    bpy.ops.object.mode_set(mode="OBJECT")
    print(f"  Pruned Armature to {len(arm_obj.data.bones)} deform bones (65 Mixamo + 2 eyes).")


def export_palette_texture(head_obj):
    os.makedirs(os.path.dirname(OUT_TEX), exist_ok=True)
    tex_img = None
    for mat in head_obj.data.materials:
        if not mat or not mat.node_tree:
            continue
        for node in mat.node_tree.nodes:
            if node.type == "TEX_IMAGE" and node.image is not None:
                tex_img = node.image
                break
        if tex_img is not None:
            break
    assert tex_img is not None, "Could not find palette texture on BaseFemale_Head!"
    tex_img.filepath_raw = OUT_TEX
    tex_img.file_format = "PNG"
    tex_img.save()
    print(f"  Saved palette texture: {OUT_TEX} ({tex_img.size[0]}x{tex_img.size[1]})")


def main():
    print(f"=== Opening {BLEND_SRC} ===")
    bpy.ops.wm.open_mainfile(filepath=BLEND_SRC)

    os.makedirs(os.path.dirname(OUT_FBX), exist_ok=True)
    os.makedirs(os.path.dirname(OUT_TEX), exist_ok=True)

    arm = bpy.data.objects["Armature"]
    head = bpy.data.objects["BaseFemale_Head"]
    body = bpy.data.objects["BaseFemale_Body"]

    # Unhide working collection and ensure object mode
    for col in bpy.data.collections:
        if col.name == "01_BaseFemale_Work":
            col.hide_viewport = False
            col.hide_render = False
    for obj in (arm, head, body):
        obj.hide_viewport = False
        obj.hide_render = False

    if bpy.context.active_object and bpy.context.active_object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")

    # 1. Extract palette texture
    export_palette_texture(head)

    # 2. Delete everything except Armature, BaseFemale_Head, BaseFemale_Body
    keep = {"Armature", "BaseFemale_Head", "BaseFemale_Body"}
    for obj in list(bpy.data.objects):
        if obj.name not in keep:
            bpy.data.objects.remove(obj, do_unlink=True)

    # 3. Prune rig to exact 67 deform bones (65 Mixamo + eye.L + eye.R)
    prune_to_deform_bones(arm)

    # 4. Zero shape keys for clean rest-pose export
    if head.data.shape_keys:
        for kb in head.data.shape_keys.key_blocks:
            kb.value = 0.0

    # 5. Plant soles cleanly at exact Z = 0.0 (shifts by -0.000483 m)
    min_z = min((body.matrix_world @ v.co).z for v in body.data.vertices)
    print(f"  Planting soles to Z=0.0 (offset={-min_z:+.6f} m)")
    arm.location = (0.0, 0.0, -min_z)
    arm.rotation_mode = "XYZ"
    arm.rotation_euler = (0.0, 0.0, 0.0)
    arm.scale = (1.0, 1.0, 1.0)
    bpy.context.view_layer.update()

    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    head.select_set(True)
    body.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    zs = [(o.matrix_world @ v.co).z for o in (head, body) for v in o.data.vertices]
    print(f"  Exported Z range: [{min(zs):.6f}, {max(zs):.6f}] (H={max(zs)-min(zs):.6f} m)")
    print(f"  BaseFemale_Head custom normals: {head.data.has_custom_normals}, Shape Keys: {len(head.data.shape_keys.key_blocks)}")

    # 6. Export clean Unity FBX
    bpy.ops.export_scene.fbx(
        filepath=OUT_FBX,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        use_space_transform=True,
        bake_space_transform=False,
        object_types={"ARMATURE", "MESH"},
        use_mesh_modifiers=False,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        use_armature_deform_only=True,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        armature_nodetype="NULL",
        bake_anim=False,
        path_mode="AUTO",
        embed_textures=False,
        axis_forward="-Z",
        axis_up="Y",
    )
    print(f"=== EXPORT COMPLETE: {OUT_FBX} ===")


if __name__ == "__main__":
    main()
