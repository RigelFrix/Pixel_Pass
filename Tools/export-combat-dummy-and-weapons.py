r"""
Exports clean, Unity 6 URP-ready humanoid combat dummy (Mixamo X Bot) and RigelFrix swords:
  1. Assets/Characters/CombatDummy/Models/CombatDummy_XBot.fbx
       - Clean T-pose Mixamo X Bot (Beta_Surface + Beta_Joints, exact 65 mixamorig:* deform bones)
       - Zero stray animations, unit (1,1,1) scale, soles planted cleanly at Z = 0.0
  2. Assets/Weapons/Models/XiphosSword.fbx + Assets/Weapons/Textures/Xiphos_*.png
  3. Assets/Weapons/Models/Longsword.fbx + Assets/Weapons/Textures/Longsword_*.png
       - Origin normalized to handle grip center (0, 0, 0), blade extending along +Z in Blender (+Y in Unity)

Run from repo root:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/export-combat-dummy-and-weapons.py
"""

import os
import bpy
import mathutils

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
RIGELFRIX_MODELS = os.path.abspath(os.path.join(REPO_ROOT, "..", "RigelFrix.github.io", "assets", "models"))

XBOT_SRC_FBX = r"C:\Users\Rigel\Downloads\Sprinting Forward Roll.fbx"
XBOT_OUT_FBX = os.path.join(REPO_ROOT, "Assets", "Characters", "CombatDummy", "Models", "CombatDummy_XBot.fbx")

WEAPONS_MODELS_DIR = os.path.join(REPO_ROOT, "Assets", "Weapons", "Models")
WEAPONS_TEXTURES_DIR = os.path.join(REPO_ROOT, "Assets", "Weapons", "Textures")


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def export_xbot():
    assert os.path.isfile(XBOT_SRC_FBX), f"Missing X Bot source FBX: {XBOT_SRC_FBX}"
    os.makedirs(os.path.dirname(XBOT_OUT_FBX), exist_ok=True)
    reset_scene()

    print(f"=== Exporting Mixamo X Bot from {XBOT_SRC_FBX} ===")
    bpy.ops.import_scene.fbx(filepath=XBOT_SRC_FBX)

    arm = next((o for o in bpy.data.objects if o.type == "ARMATURE"), None)
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    assert arm is not None, "No Armature found in source FBX!"
    assert len(meshes) >= 1, "No meshes found in source FBX!"

    # Clear imported animation & reset every bone cleanly to REST T-pose
    if arm.animation_data:
        arm.animation_data_clear()
    for act in list(bpy.data.actions):
        bpy.data.actions.remove(act)

    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    for pb in arm.pose.bones:
        for c in list(pb.constraints):
            pb.constraints.remove(c)
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        pb.rotation_euler = (0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)
    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.context.view_layer.update()

    # Apply Mixamo's 0.01 Armature scale cleanly across Armature + child meshes so everything is true 1.0m scale
    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bpy.context.view_layer.update()

    # Plant soles cleanly at exact Z = 0.0
    deps = bpy.context.evaluated_depsgraph_get()
    min_z = float("inf")
    max_z = float("-inf")
    for m in meshes:
        eo = m.evaluated_get(deps)
        me = eo.to_mesh()
        for v in me.vertices:
            wz = (eo.matrix_world @ v.co).z
            if wz < min_z:
                min_z = wz
            if wz > max_z:
                max_z = wz
        eo.to_mesh_clear()

    print(f"  Pre-plant Z range: [{min_z:.5f}, {max_z:.5f}] H={max_z - min_z:.4f} m")
    if abs(min_z) > 1e-5:
        arm.location.z -= min_z
        bpy.context.view_layer.update()
        bpy.ops.object.select_all(action="DESELECT")
        arm.select_set(True)
        for m in meshes:
            m.select_set(True)
        bpy.context.view_layer.objects.active = arm
        bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)
        bpy.context.view_layer.update()

    # Verify post-apply height and bone count
    deps = bpy.context.evaluated_depsgraph_get()
    pmin_z = float("inf")
    pmax_z = float("-inf")
    for m in meshes:
        eo = m.evaluated_get(deps)
        me = eo.to_mesh()
        for v in me.vertices:
            wz = (eo.matrix_world @ v.co).z
            pmin_z = min(pmin_z, wz)
            pmax_z = max(pmax_z, wz)
        eo.to_mesh_clear()

    print(f"  Exported X Bot: bones={len(arm.data.bones)}, meshes={[m.name for m in meshes]}, Z=[{pmin_z:.5f}, {pmax_z:.5f}] (H={pmax_z - pmin_z:.4f} m)")

    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = arm

    bpy.ops.export_scene.fbx(
        filepath=XBOT_OUT_FBX,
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
    print(f"  Wrote: {XBOT_OUT_FBX}")


def export_weapon(glb_filename, out_fbx_name, grip_z_center, texture_prefix):
    src_glb = os.path.join(RIGELFRIX_MODELS, glb_filename)
    assert os.path.isfile(src_glb), f"Missing weapon GLB: {src_glb}"
    os.makedirs(WEAPONS_MODELS_DIR, exist_ok=True)
    os.makedirs(WEAPONS_TEXTURES_DIR, exist_ok=True)
    out_fbx = os.path.join(WEAPONS_MODELS_DIR, out_fbx_name)

    reset_scene()
    print(f"=== Exporting weapon {glb_filename} -> {out_fbx_name} ===")
    bpy.ops.import_scene.gltf(filepath=src_glb)

    # Extract packed textures as clean PNGs
    for img in bpy.data.images:
        if img.size[0] <= 0 or img.size[1] <= 0:
            continue
        clean_name = img.name.replace(" ", "_").replace(".", "_")
        if not clean_name.lower().startswith(texture_prefix.lower()):
            clean_name = f"{texture_prefix}_{clean_name}"
        tex_path = os.path.join(WEAPONS_TEXTURES_DIR, f"{clean_name}.png")
        img.filepath_raw = tex_path
        img.file_format = "PNG"
        img.save()
        print(f"  Saved texture: {tex_path} ({img.size[0]}x{img.size[1]})")

    # Flatten hierarchy: apply world transforms, remove empties, shift grip center to (0, 0, 0)
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    for m in meshes:
        world_mat = m.matrix_world.copy()
        m.parent = None
        m.matrix_world = world_mat
    for o in list(bpy.data.objects):
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)

    # Shift every mesh so handle grip center sits cleanly at (0, 0, 0) and blade extends along Blender +Z (Unity +Y)
    shift = mathutils.Vector((0.0, 0.0, -grip_z_center))
    for m in meshes:
        m.location += shift
    bpy.context.view_layer.update()

    bpy.ops.object.select_all(action="DESELECT")
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    all_pts = [m.matrix_world @ v.co for m in meshes for v in m.data.vertices]
    mn = [min(p[i] for p in all_pts) for i in range(3)]
    mx = [max(p[i] for p in all_pts) for i in range(3)]
    print(f"  Weapon normalized bounds (Blender): min={[round(x,4) for x in mn]} max={[round(x,4) for x in mx]}")

    bpy.ops.export_scene.fbx(
        filepath=out_fbx,
        use_selection=True,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        use_space_transform=True,
        bake_space_transform=True,
        object_types={"MESH"},
        use_mesh_modifiers=False,
        mesh_smooth_type="FACE",
        bake_anim=False,
        path_mode="AUTO",
        embed_textures=False,
        axis_forward="-Z",
        axis_up="Y",
    )
    print(f"  Wrote: {out_fbx}")


def main():
    export_xbot()
    export_weapon("xiphos-sword.glb", "XiphosSword.fbx", grip_z_center=0.100, texture_prefix="Xiphos")
    export_weapon("longsword.glb", "Longsword.fbx", grip_z_center=0.108, texture_prefix="Longsword")
    print("=== ALL COMBAT DUMMY & WEAPON EXPORTS COMPLETE ===")


if __name__ == "__main__":
    main()
