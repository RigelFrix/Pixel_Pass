import os

import bpy


SCRIPT_DIR = os.path.dirname(os.path.realpath(__file__))
CHARACTERS_DIR = os.path.dirname(SCRIPT_DIR)
ASSET_BASENAME = "PixelPassCourier"
BLEND_PATH = os.path.join(CHARACTERS_DIR, f"{ASSET_BASENAME}.blend")
FBX_PATH = os.path.join(CHARACTERS_DIR, f"{ASSET_BASENAME}.fbx")


def purge_scene():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)

    for datablock_collection in (
        bpy.data.meshes,
        bpy.data.armatures,
        bpy.data.materials,
        bpy.data.images,
        bpy.data.cameras,
        bpy.data.lights,
    ):
        for datablock in list(datablock_collection):
            if datablock.users == 0:
                datablock_collection.remove(datablock)


def make_material(name, color):
    material = bpy.data.materials.new(name=name)
    material.use_nodes = True
    principled = material.node_tree.nodes.get("Principled BSDF")
    if principled is not None:
        principled.inputs["Base Color"].default_value = (*color, 1.0)
        if "Roughness" in principled.inputs:
            principled.inputs["Roughness"].default_value = 0.92
        if "Metallic" in principled.inputs:
            principled.inputs["Metallic"].default_value = 0.0
    material.diffuse_color = (*color, 1.0)
    return material


def create_armature():
    bpy.ops.object.armature_add(enter_editmode=True, location=(0.0, 0.0, 0.0))
    rig = bpy.context.active_object
    rig.name = f"{ASSET_BASENAME}_Rig"
    rig.data.name = rig.name
    rig.data.display_type = "STICK"

    edit_bones = rig.data.edit_bones
    hips = edit_bones[0]
    hips.name = "Hips"
    hips.head = (0.0, 0.0, 0.95)
    hips.tail = (0.0, 0.0, 1.18)

    def new_bone(name, head, tail, parent, connected):
        bone = edit_bones.new(name)
        bone.head = head
        bone.tail = tail
        bone.parent = parent
        bone.use_connect = connected
        return bone

    spine = new_bone("Spine", hips.tail, (0.0, 0.0, 1.55), hips, True)
    chest = new_bone("Chest", spine.tail, (0.0, 0.0, 1.95), spine, True)
    neck = new_bone("Neck", chest.tail, (0.0, 0.0, 2.15), chest, True)
    new_bone("Head", neck.tail, (0.0, 0.0, 2.75), neck, True)

    left_shoulder = new_bone("LeftShoulder", (0.0, 0.0, 1.93), (0.22, 0.0, 1.93), chest, False)
    left_upper_arm = new_bone("LeftUpperArm", left_shoulder.tail, (0.85, 0.0, 1.93), left_shoulder, True)
    left_lower_arm = new_bone("LeftLowerArm", left_upper_arm.tail, (1.35, 0.0, 1.93), left_upper_arm, True)
    new_bone("LeftHand", left_lower_arm.tail, (1.62, 0.0, 1.93), left_lower_arm, True)

    right_shoulder = new_bone("RightShoulder", (0.0, 0.0, 1.93), (-0.22, 0.0, 1.93), chest, False)
    right_upper_arm = new_bone("RightUpperArm", right_shoulder.tail, (-0.85, 0.0, 1.93), right_shoulder, True)
    right_lower_arm = new_bone("RightLowerArm", right_upper_arm.tail, (-1.35, 0.0, 1.93), right_upper_arm, True)
    new_bone("RightHand", right_lower_arm.tail, (-1.62, 0.0, 1.93), right_lower_arm, True)

    left_upper_leg = new_bone("LeftUpperLeg", (0.2, 0.0, 0.95), (0.2, 0.0, 0.5), hips, False)
    left_lower_leg = new_bone("LeftLowerLeg", left_upper_leg.tail, (0.2, 0.0, 0.08), left_upper_leg, True)
    new_bone("LeftFoot", left_lower_leg.tail, (0.2, 0.32, 0.08), left_lower_leg, True)

    right_upper_leg = new_bone("RightUpperLeg", (-0.2, 0.0, 0.95), (-0.2, 0.0, 0.5), hips, False)
    right_lower_leg = new_bone("RightLowerLeg", right_upper_leg.tail, (-0.2, 0.0, 0.08), right_upper_leg, True)
    new_bone("RightFoot", right_lower_leg.tail, (-0.2, 0.32, 0.08), right_lower_leg, True)

    bpy.ops.object.mode_set(mode="OBJECT")
    return rig


def create_part(name, location, scale, material, bone_name):
    bpy.ops.mesh.primitive_cube_add(location=location)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = scale
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bpy.ops.object.shade_flat()
    obj.data.materials.append(material)
    vertex_group = obj.vertex_groups.new(name=bone_name)
    vertex_group.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
    return obj


def build_mesh(materials):
    parts = []
    parts.append(create_part("Pelvis", (0.0, 0.0, 1.05), (0.32, 0.22, 0.16), materials["body"], "Hips"))
    parts.append(create_part("Torso", (0.0, 0.0, 1.58), (0.34, 0.22, 0.34), materials["body"], "Chest"))
    parts.append(create_part("ChestPanel", (0.0, 0.24, 1.62), (0.16, 0.05, 0.14), materials["accent"], "Chest"))
    parts.append(create_part("Backpack", (0.0, -0.23, 1.58), (0.18, 0.1, 0.27), materials["accent"], "Chest"))

    parts.append(create_part("Head", (0.0, 0.0, 2.42), (0.29, 0.25, 0.31), materials["trim"], "Head"))
    parts.append(create_part("Visor", (0.0, 0.29, 2.43), (0.18, 0.05, 0.11), materials["visor"], "Head"))

    parts.append(create_part("LeftUpperArm", (0.53, 0.0, 1.93), (0.31, 0.12, 0.12), materials["body"], "LeftUpperArm"))
    parts.append(create_part("LeftLowerArm", (1.1, 0.0, 1.93), (0.26, 0.11, 0.11), materials["body"], "LeftLowerArm"))
    parts.append(create_part("LeftHand", (1.5, 0.0, 1.93), (0.13, 0.11, 0.11), materials["accent"], "LeftHand"))

    parts.append(create_part("RightUpperArm", (-0.53, 0.0, 1.93), (0.31, 0.12, 0.12), materials["body"], "RightUpperArm"))
    parts.append(create_part("RightLowerArm", (-1.1, 0.0, 1.93), (0.26, 0.11, 0.11), materials["body"], "RightLowerArm"))
    parts.append(create_part("RightHand", (-1.5, 0.0, 1.93), (0.13, 0.11, 0.11), materials["accent"], "RightHand"))

    parts.append(create_part("LeftUpperLeg", (0.2, 0.0, 0.68), (0.15, 0.15, 0.28), materials["body"], "LeftUpperLeg"))
    parts.append(create_part("LeftLowerLeg", (0.2, 0.0, 0.28), (0.13, 0.13, 0.24), materials["trim"], "LeftLowerLeg"))
    parts.append(create_part("LeftFoot", (0.2, 0.14, 0.06), (0.15, 0.24, 0.08), materials["accent"], "LeftFoot"))

    parts.append(create_part("RightUpperLeg", (-0.2, 0.0, 0.68), (0.15, 0.15, 0.28), materials["body"], "RightUpperLeg"))
    parts.append(create_part("RightLowerLeg", (-0.2, 0.0, 0.28), (0.13, 0.13, 0.24), materials["trim"], "RightLowerLeg"))
    parts.append(create_part("RightFoot", (-0.2, 0.14, 0.06), (0.15, 0.24, 0.08), materials["accent"], "RightFoot"))

    bpy.ops.object.select_all(action="DESELECT")
    for part in parts:
        part.select_set(True)

    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    mesh = bpy.context.active_object
    mesh.name = f"{ASSET_BASENAME}_Mesh"
    mesh.data.name = mesh.name
    mesh.rotation_euler = (0.0, 0.0, 0.0)
    mesh.location = (0.0, 0.0, 0.0)
    return mesh


def add_armature_modifier(mesh, rig):
    modifier = mesh.modifiers.new(name="Armature", type="ARMATURE")
    modifier.object = rig
    mesh.parent = rig


def add_preview_scene():
    bpy.ops.object.light_add(type="SUN", location=(3.5, -3.0, 5.5))
    light = bpy.context.active_object
    light.data.energy = 2.0
    light.rotation_euler = (0.9, 0.2, 0.7)

    bpy.ops.object.camera_add(location=(6.8, -6.8, 4.2), rotation=(1.1, 0.0, 0.78))
    camera = bpy.context.active_object
    camera.data.lens = 45
    bpy.context.scene.camera = camera
    bpy.context.scene.render.resolution_x = 1024
    bpy.context.scene.render.resolution_y = 1024


def save_outputs(rig, mesh):
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)

    bpy.ops.object.select_all(action="DESELECT")
    rig.select_set(True)
    mesh.select_set(True)
    bpy.context.view_layer.objects.active = rig

    bpy.ops.export_scene.fbx(
        filepath=FBX_PATH,
        use_selection=True,
        object_types={"ARMATURE", "MESH"},
        mesh_smooth_type="FACE",
        use_mesh_modifiers=True,
        add_leaf_bones=False,
        bake_anim=False,
        axis_forward="-Z",
        axis_up="Y",
        path_mode="AUTO",
    )


def main():
    purge_scene()

    materials = {
        "body": make_material("PP_CourierBody", (0.15, 0.22, 0.34)),
        "accent": make_material("PP_CourierAccent", (0.92, 0.68, 0.27)),
        "trim": make_material("PP_CourierTrim", (0.77, 0.8, 0.78)),
        "visor": make_material("PP_CourierVisor", (0.33, 0.88, 0.95)),
    }

    rig = create_armature()
    mesh = build_mesh(materials)
    add_armature_modifier(mesh, rig)
    add_preview_scene()
    save_outputs(rig, mesh)

    print(f"Generated {BLEND_PATH}")
    print(f"Generated {FBX_PATH}")
    print(f"VertexCount={len(mesh.data.vertices)} FaceCount={len(mesh.data.polygons)} BoneCount={len(rig.data.bones)}")


if __name__ == "__main__":
    main()
