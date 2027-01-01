r"""
Exports Niko_Body.fbx cleanly from Art/Niko/Niko_Source.blend for Unity 6 URP (Pixel_Pass):
  - Exports Armature (exact 65 Mixamo deform bones, mixamorig: stripped) + refined Niko_Body
    (2 material slots: Niko_Body_Mat + Niko_Face_Mat, plus Customization BlendShapes)
    + conformed smooth eye/brow meshes (Niko_Eye_L, Niko_Eye_R, Niko_Brow_L, Niko_Brow_R).
  - Bakes evaluated Genshin_FaceNormals (Data Transfer custom split normals) directly onto
    every exported mesh WHILE preserving all Shape Keys (BlendShapes) on Niko_Body.
  - Keeps 'Color' as the sole vertex color attribute so Unity imports face outline alpha reliably.
  - Applies exact RigelFrix Unity scale (2.15490x, soles at Z=0, Head/Hips exact bone parity).

Run from repo root:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/export-niko-from-blend.py
"""

import os
import bpy

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
BLEND_SRC = os.path.join(REPO_ROOT, "Art", "Niko", "Niko_Source.blend")
OUT_FBX = os.path.join(REPO_ROOT, "Assets", "Characters", "Niko", "Models", "Niko_Body.fbx")

# Exact RigelFrix scale matching original Niko_Body.fbx (Head at Z=1.6887, Hips at Z=1.174, soles at Z=0)
TARGET_SCALE = 2.15490
EXPORT_CANDIDATES = (
    "Niko_Body",
    "Niko_Head",
    "Niko_Eye_L",
    "Niko_Eye_R",
    "Niko_Brow_L",
    "Niko_Brow_R",
)


def strip_mixamo(name: str) -> str:
    for prefix in ("mixamorig:", "mixamorig1:", "mixamorig2:", "mixamorig"):
        if name.startswith(prefix):
            return name[len(prefix):]
    return name


def bake_data_transfer_normals_preserving_shapekeys(obj):
    """
    Evaluates any DATA_TRANSFER modifier on obj in rest pose, captures its smooth Genshin
    loop split normals, removes the DATA_TRANSFER modifier, and writes the custom normals
    directly onto obj.data so FBX export keeps BOTH custom normals AND all Shape Keys!
    """
    dt_mods = [m for m in obj.modifiers if m.type == "DATA_TRANSFER"]
    if not dt_mods:
        return

    arm_states = []
    for m in obj.modifiers:
        if m.type == "ARMATURE":
            arm_states.append((m, m.show_viewport))
            m.show_viewport = False

    if obj.data.shape_keys:
        for kb in obj.data.shape_keys.key_blocks:
            kb.value = 0.0

    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    eval_obj = obj.evaluated_get(depsgraph)
    eval_me = eval_obj.to_mesh()

    loop_normals = [tuple(l.normal) for l in eval_me.loops]
    eval_obj.to_mesh_clear()

    for m in dt_mods:
        obj.modifiers.remove(m)
    for m, was_on in arm_states:
        m.show_viewport = was_on

    me = obj.data
    if len(loop_normals) == len(me.loops):
        me.normals_split_custom_set(loop_normals)
        print(f"  Baked {len(loop_normals)} Genshin custom split normals onto {obj.name} (has_custom_normals={me.has_custom_normals})")
    else:
        print(f"  WARNING: loop count mismatch on {obj.name}: eval={len(loop_normals)} vs base={len(me.loops)}")


def prune_to_65_deform_bones(arm_obj, export_objs):
    """
    Removes all Mixamo Control Rig helper/IK/FK bones (use_deform == False) and clears
    constraints so only the exact 65 Mixamo deform bones remain, matching Unity's Avatar 1:1.
    """
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="POSE")
    for pb in arm_obj.pose.bones:
        for c in list(pb.constraints):
            pb.constraints.remove(c)
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)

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

    for b in arm_obj.data.bones:
        clean = strip_mixamo(b.name)
        if b.name != clean:
            b.name = clean

    for obj in export_objs:
        for vg in list(obj.vertex_groups):
            if vg.name in ("Face_Normals", "FaceNormalTransfer"):
                obj.vertex_groups.remove(vg)
                continue
            clean = strip_mixamo(vg.name)
            if vg.name != clean:
                vg.name = clean

    print(f"  Pruned Armature to {len(arm_obj.data.bones)} clean Mixamo deform bones")


def main():
    print(f"=== Opening {BLEND_SRC} ===")
    bpy.ops.wm.open_mainfile(filepath=BLEND_SRC)

    arm = bpy.data.objects["Armature"]
    body = bpy.data.objects["Niko_Body"]
    export_objs = [bpy.data.objects[n] for n in EXPORT_CANDIDATES if n in bpy.data.objects]
    export_names = [o.name for o in export_objs]
    print(f"  Found export meshes: {export_names}")

    if bpy.context.active_object and bpy.context.active_object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")

    # 1. Bake Genshin custom face normals while keeping all Shape Keys intact!
    print("=== 1. Baking Genshin custom split normals (preserving Shape Keys) ===")
    for obj in export_objs:
        obj.hide_viewport = False
        obj.hide_render = False
        bake_data_transfer_normals_preserving_shapekeys(obj)

    # 2. Delete all non-export objects
    print(f"=== 2. Isolating export hierarchy (Armature + {export_names}) ===")
    keep = {"Armature", *export_names}
    for obj in list(bpy.data.objects):
        if obj.name not in keep:
            bpy.data.objects.remove(obj, do_unlink=True)

    # 3. Prune Armature to exact 65 Mixamo deform bones
    prune_to_65_deform_bones(arm, export_objs)

    # 4. Keep 'Color' as the sole vertex color attribute on Niko_Body (and Niko_Head if present)
    for obj in export_objs:
        for attr in list(obj.data.color_attributes):
            if attr.name != "Color":
                obj.data.color_attributes.remove(attr)
        if "Color" in obj.data.color_attributes:
            obj.data.color_attributes.active_color_index = 0

    # 5. Normalize material slot names cleanly for Unity
    if len(body.data.materials) >= 1 and body.data.materials[0]:
        body.data.materials[0].name = "Niko_Body_Mat"
    if len(body.data.materials) >= 2 and body.data.materials[1]:
        body.data.materials[1].name = "Niko_Face_Mat"

    # 6. Plant soles cleanly at Z=0 and scale by TARGET_SCALE
    min_z = min((body.matrix_world @ v.co).z for v in body.data.vertices)
    print(f"=== 3. Applying exact Unity scale ({TARGET_SCALE:.5f}) & sole plant (min_z={min_z:.5f}) ===")
    arm.location = (0.0, 0.0, -min_z * TARGET_SCALE)
    arm.rotation_mode = "XYZ"
    arm.rotation_euler = (0.0, 0.0, 0.0)
    arm.scale = (TARGET_SCALE, TARGET_SCALE, TARGET_SCALE)
    bpy.context.view_layer.update()

    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    for obj in export_objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    zs = [(o.matrix_world @ v.co).z for o in export_objs for v in o.data.vertices]
    hips_p = arm.matrix_world @ arm.data.bones["Hips"].head_local
    head_p = arm.matrix_world @ arm.data.bones["Head"].head_local
    print(f"  Final Niko Z=[{min(zs):.4f}, {max(zs):.4f}]")
    print(f"  Final Hips={tuple(round(v, 5) for v in hips_p)}, Head={tuple(round(v, 5) for v in head_p)}")
    sk_names = [k.name for k in body.data.shape_keys.key_blocks] if body.data.shape_keys else []
    print(f"  Final Shape Keys on Niko_Body ({len(sk_names)}): {sk_names}")
    print(f"  Final Material slots on Niko_Body: {[m.name for m in body.data.materials]}")
    print(f"  Final has_custom_normals on Niko_Body={body.data.has_custom_normals}")

    # 7. Export clean Unity FBX (use_mesh_modifiers=False preserves Shape Keys + baked custom normals!)
    print(f"=== 4. Exporting {OUT_FBX} ===")
    bpy.ops.export_scene.fbx(
        filepath=OUT_FBX,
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
    print("=== EXPORT COMPLETE ===")


if __name__ == "__main__":
    main()
