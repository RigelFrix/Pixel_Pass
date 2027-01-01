r"""
Exports a clean, bald, textured, Cascadeur-ready base character FBX from Art/Niko/Niko_Source.blend
matching the exact 1:1 structure, skeleton, and 1.0x scale of C:\Users\Rigel\Desktop\Cascadeur\niko-cascadeur-clean.fbx:
  - Output: Art/Niko/Niko_Cascadeur.fbx (outside Assets/ so Unity never duplicates Niko_Body.fbx)
  - Exact 1.0x native Niko_Source.blend scale (height ~0.982 m / 98.2 cm, Hips Z=0.545 m, soles at Z=0)
    so it matches all existing .casc scenes 1:1
  - Zero hair (excludes Niko_Hair_Ref and all backup/control-rig helper meshes)
  - Removes the 8 loose orphaned shoulder vertices on Niko_Body
  - Unifies UV layer name to single "UVMap" before joining Niko_Body + Niko_Head into one Niko_Mesh
  - Wires clean Principled BSDF materials with embedded Body + Face albedo textures
  - Strips Shape Keys and DATA_TRANSFER modifiers
  - Prunes Armature to the exact 65 Mixamo deform bones WITH `mixamorig:` prefix (51/51 match against
    Cascadeur's built-in `Mixamo_Namespace_Template_New.qrigcasc`)
  - Exports with `FBX_SCALE_NONE`, `mesh_smooth_type="OFF"`, `embed_textures=True` (1:1 with niko-cascadeur-clean.fbx)

Run from repo root:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/export-niko-for-cascadeur.py
"""

import os
import bmesh
import bpy

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
BLEND_SRC = os.path.join(REPO_ROOT, "Art", "Niko", "Niko_Source.blend")
OUT_FBX = os.path.join(REPO_ROOT, "Art", "Niko", "Niko_Cascadeur.fbx")
BODY_TEX = os.path.join(REPO_ROOT, "Assets", "Characters", "Niko", "Textures", "Body_low-poly-humanoid-v5-clean-texture.jpg")
FACE_TEX = os.path.join(REPO_ROOT, "Assets", "Characters", "Niko", "Textures", "Niko_Face_Albedo.png")

# Exact 1.0x scale matching niko-cascadeur-clean.fbx (height ~0.982 m / 98.2 cm, Hips Z=0.545 m)
TARGET_SCALE = 1.0
EXPORT_MESHES = ("Niko_Body", "Niko_Head")


def ensure_mixamo_prefix(name: str) -> str:
    for prefix in ("mixamorig:", "mixamorig1:", "mixamorig2:", "mixamorig"):
        if name.startswith(prefix):
            return "mixamorig:" + name[len(prefix):]
    return "mixamorig:" + name


def remove_loose_verts(obj) -> int:
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    loose = [v for v in bm.verts if len(v.link_edges) == 0]
    count = len(loose)
    if count > 0:
        bmesh.ops.delete(bm, geom=loose, context="VERTS")
        bm.to_mesh(obj.data)
        obj.data.update()
    bm.free()
    return count


def make_clean_principled_material(name: str, tex_path: str):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.85
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.1
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    if os.path.exists(tex_path):
        img = bpy.data.images.load(tex_path, check_existing=True)
        img.pack()
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


def prepare_mesh_for_cascadeur(obj, mat):
    for m in list(obj.modifiers):
        if m.type != "ARMATURE":
            obj.modifiers.remove(m)
    if obj.data.shape_keys:
        obj.shape_key_clear()
    for attr in list(obj.data.color_attributes):
        obj.data.color_attributes.remove(attr)

    # Keep a single unified UV layer named "UVMap" so joining produces 1 clean UV layer
    if len(obj.data.uv_layers) > 0:
        active = obj.data.uv_layers.active or obj.data.uv_layers[0]
        for uv in list(obj.data.uv_layers):
            if uv != active:
                obj.data.uv_layers.remove(uv)
        obj.data.uv_layers[0].name = "UVMap"

    obj.data.materials.clear()
    obj.data.materials.append(mat)


def prune_to_65_mixamo_bones(arm_obj, mesh_objs):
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
        target = ensure_mixamo_prefix(b.name)
        if b.name != target:
            b.name = target

    valid_bones = {b.name for b in arm_obj.data.bones}
    for obj in mesh_objs:
        for vg in list(obj.vertex_groups):
            if vg.name in ("Face_Normals", "FaceNormalTransfer"):
                obj.vertex_groups.remove(vg)
                continue
            target = ensure_mixamo_prefix(vg.name)
            if target not in valid_bones:
                obj.vertex_groups.remove(vg)
                continue
            if vg.name != target:
                vg.name = target


def main():
    print(f"=== Opening {BLEND_SRC} ===")
    bpy.ops.wm.open_mainfile(filepath=BLEND_SRC)

    if bpy.context.active_object and bpy.context.active_object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")

    arm = bpy.data.objects["Armature"]
    body = bpy.data.objects["Niko_Body"]
    head = bpy.data.objects.get("Niko_Head")
    meshes = [o for o in (body, head) if o is not None]

    # 1. Isolate strictly Armature + Niko_Body + Niko_Head (zero hair, zero backups, zero control shapes)
    keep = {"Armature", *[m.name for m in meshes]}
    for obj in list(bpy.data.objects):
        if obj.name not in keep:
            bpy.data.objects.remove(obj, do_unlink=True)

    body_mat = make_clean_principled_material("Niko_Body_Material", BODY_TEX)
    face_mat = make_clean_principled_material("Niko_Face_Material", FACE_TEX)

    for m in meshes:
        m.hide_viewport = False
        m.hide_render = False
        prepare_mesh_for_cascadeur(m, body_mat if m == body else face_mat)
        removed = remove_loose_verts(m)
        if removed:
            print(f"  Removed {removed} loose orphaned vertices from {m.name}")

    # 2. Prune to exact 65 Mixamo deform bones with `mixamorig:` namespace
    prune_to_65_mixamo_bones(arm, meshes)
    print(f"  Armature bones: {len(arm.data.bones)} (root={[b.name for b in arm.data.bones if b.parent is None]})")

    # 3. Plant soles at Z=0 at exact 1.0x Cascadeur scale (matching niko-cascadeur-clean.fbx)
    min_z = min((body.matrix_world @ v.co).z for v in body.data.vertices)
    arm.location = (0.0, 0.0, -min_z * TARGET_SCALE)
    arm.rotation_mode = "XYZ"
    arm.rotation_euler = (0.0, 0.0, 0.0)
    arm.scale = (TARGET_SCALE, TARGET_SCALE, TARGET_SCALE)
    bpy.context.view_layer.update()

    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    # 4. Join Niko_Body + Niko_Head into one clean skinned mesh with 1 unified UVMap
    if len(meshes) > 1:
        bpy.ops.object.select_all(action="DESELECT")
        for m in meshes:
            m.select_set(True)
        bpy.context.view_layer.objects.active = body
        bpy.ops.object.join()
    body.name = "Niko_Mesh"
    body.data.name = "Niko_Mesh"

    # Normalize & cap weights to <= 4 per vertex
    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
    bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)

    unw = sum(1 for v in body.data.vertices if len(v.groups) == 0)
    zs = [(body.matrix_world @ v.co).z for v in body.data.vertices]
    hips_z = (arm.matrix_world @ arm.data.bones["mixamorig:Hips"].head_local).z
    print(f"  Final {body.name}: verts={len(body.data.vertices)} polys={len(body.data.polygons)} uvs={[u.name for u in body.data.uv_layers]} unw={unw} HipsZ={hips_z:.4f} Z=[{min(zs):.4f}, {max(zs):.4f}]")

    # 5. Export matching niko-cascadeur-clean.fbx 1:1 (cm units, OFF smoothing, embedded textures)
    os.makedirs(os.path.dirname(OUT_FBX), exist_ok=True)
    print(f"=== Exporting {OUT_FBX} ===")
    bpy.ops.export_scene.fbx(
        filepath=OUT_FBX,
        use_selection=False,
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_NONE",
        use_space_transform=True,
        bake_space_transform=False,
        object_types={"ARMATURE", "MESH"},
        use_mesh_modifiers=False,
        mesh_smooth_type="OFF",
        add_leaf_bones=False,
        primary_bone_axis="Y",
        secondary_bone_axis="X",
        armature_nodetype="NULL",
        bake_anim=False,
        path_mode="COPY",
        embed_textures=True,
        axis_forward="-Z",
        axis_up="Y",
    )
    print("=== CASCADEUR FBX EXPORT COMPLETE ===")


if __name__ == "__main__":
    main()
