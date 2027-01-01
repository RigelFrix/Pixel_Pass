r"""
Builds a ready-to-edit Blender 5.2 animation workspace file:
  Art/Characters/CombatDummy/CombatDummy_DoubleSpinSlash_Anim.blend

Contains:
  - Full CombatDummy_XBot 65-bone armature + mesh (X-Ray Pose Mode ready)
  - Real textured 1.96 m OdachiGreatsword mounted on mixamorig:RightHand at the exact Unity socket
  - Actions (all marked with Fake User so none are lost):
      1. Npc_2H_DoubleSpinSlash            (ACTIVE: exact 144f @ 60fps clip matching Unity FBX)
      2. Npc_2H_DoubleSpinSlash_Editable   (sparse 23-keyframe Bezier version for broad pose edits)
      3. Npc_Stance_2H_Guard               (60f @ 60fps 2H combat guard reference)
  - Labeled Timeline Markers on every combat beat (Coil, Hit1, Apex, Scissor, Stomp, Hit2, Zanshin, Recovery)
  - Exact Pixel_Pass 45.71 deg orthographic gameplay cameras (Cam_Game_Front45 active on Numpad 0)
  - Non-selectable ground stage with 1 m / 2 m combat reach rings & forward (+Z Unity / -Y Blender) arrow
  - All textures packed inside the .blend for standalone editing.

Run:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/build-combat-dummy-anim-blend.py
"""
import importlib.util
import math
import os
import sys
import bpy
from mathutils import Vector, Matrix, Euler

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
GEN_PATH = os.path.join(REPO_ROOT, "Tools", "generate-combat-dummy-attacks.py")
XBOT_FBX = os.path.join(REPO_ROOT, "Assets", "Characters", "CombatDummy", "Models", "CombatDummy_XBot.fbx")
ODACHI_FBX = os.path.join(REPO_ROOT, "Assets", "Weapons", "Models", "OdachiGreatsword.fbx")
ODACHI_TEX = os.path.join(REPO_ROOT, "Assets", "Weapons", "Textures", "OdachiGreatsword_Albedo.png")
OUT_BLEND = os.path.join(REPO_ROOT, "Art", "Characters", "CombatDummy", "CombatDummy_DoubleSpinSlash_Anim.blend")
OUT_PIERCE_BLEND = os.path.join(REPO_ROOT, "Art", "Characters", "CombatDummy", "CombatDummy_ChargedPierce_Anim.blend")
OUT_TURNAROUND_BLEND = os.path.join(REPO_ROOT, "Art", "Characters", "CombatDummy", "CombatDummy_TurnaroundBackSlash_Anim.blend")

spec = importlib.util.spec_from_file_location("gen_attacks", GEN_PATH)
gen = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gen)

# Key storytelling frames for the sparse editable version & timeline markers
KEY_BEATS = [
    (0,   "Guard_Start"),
    (8,   "Entry_Turn"),
    (18,  "Windup_Plant"),
    (25,  "Windup_Draw"),
    (31,  "Flash_Release"),
    (33,  "Hit1_Start"),
    (35,  "Hit1_Flash"),
    (37,  "Hit1_Peak"),
    (44,  "Aerial_Climb"),
    (56,  "Apex_Float"),
    (62,  "MidAir_Windup"),
    (69,  "MidAir_Cocked"),
    (73,  "Meteor_Drop"),
    (76,  "Meteor_Stomp"),
    (79,  "Hit2_Cleave"),
    (86,  "Carry_Up"),
    (91,  "Catch_Peak"),
    (96,  "Zanshin_Lock"),
    (108, "Zanshin_End"),
    (119, "Step1_Right"),
    (128, "Step2_Left"),
    (135, "Regrip_2H"),
    (144, "Guard_End"),
]

PIERCE_KEY_BEATS = [
    (0,   "Guard_Start"),
    (8,   "BackStep_Drop"),
    (14,  "WindUp_Coil"),
    (26,  "WindUp_Hold"),
    (34,  "Spring_Load"),
    (37,  "Launch_LiftOff"),
    (43,  "Airborne_BlitzDash"),
    (48,  "Dive_Impact"),
    (52,  "Contact_Impale"),
    (56,  "Pierce_End"),
    (66,  "ImpaleHold_End"),
    (72,  "Step1_Right"),
    (82,  "Flourish_Peak"),
    (89,  "Step2_Left"),
    (102, "Guard_End"),
]

TURNAROUND_KEY_BEATS = [
    (0,  "Guard_Start"),
    (8,  "Drop_ShoulderCheck"),
    (16, "LeftFlank_Coil"),
    (24, "Spring_Compression"),
    (26, "LeadFoot_Stomp"),
    (28, "Cleave_Start"),
    (31, "Cleave_Whip"),
    (33, "Cleave_PeakFront"),
    (36, "Cleave_OuterSweep"),
    (42, "FollowThrough_Brake"),
    (46, "Zanshin_Lock"),
    (58, "Zanshin_End"),
    (69, "Step1_Right"),
    (77, "Right_Planted"),
    (85, "Step2_Left"),
    (96, "Guard_End"),
]


def bake_sparse_editable_action(arm, solver, clip_name, key_frames, tracks):
    """Creates a clean sparse-keyframe Bezier action on the 23 major beats for easy Blender posing."""
    if arm.animation_data is None:
        arm.animation_data_create()
    action = bpy.data.actions.new(name=clip_name)
    arm.animation_data.action = action
    if hasattr(action, "slots") and len(action.slots) == 0:
        slot = action.slots.new(id_type="OBJECT", name=arm.name)
        arm.animation_data.action_slot = slot

    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    solver.reset_continuity()

    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.location = (0.0, 0.0, 0.0)
        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
        pb.scale = (1.0, 1.0, 1.0)

    keyed_bones = [pb for pb in arm.pose.bones if pb.name.startswith("mixamorig:")]

    for f in key_frames:
        bpy.context.scene.frame_set(f)
        state = gen.sample_pose_tracks(tracks, f)
        solver.apply_pose_state(state)

        for pb in keyed_bones:
            if pb.name == "mixamorig:Hips":
                pb.keyframe_insert(data_path="location", frame=f)
            pb.keyframe_insert(data_path="rotation_quaternion", frame=f)

    # Set smooth AUTO_CLAMPED Bezier handles on all curves
    if hasattr(action, "layers"):
        for layer in action.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    for fc in bag.fcurves:
                        for kp in fc.keyframe_points:
                            kp.interpolation = "BEZIER"
                            kp.handle_left_type = "AUTO_CLAMPED"
                            kp.handle_right_type = "AUTO_CLAMPED"

    bpy.ops.object.mode_set(mode="OBJECT")
    action.use_fake_user = True
    return action


def mount_textured_odachi(arm, solver):
    """Mounts the real textured OdachiGreatsword.fbx cleanly on mixamorig:RightHand at the exact Unity socket."""
    sw = gen.mount_preview_sword(arm, solver, ODACHI_FBX, "Right", "OdachiGreatsword")
    assert sw is not None, f"Failed to mount {ODACHI_FBX}"

    mat = bpy.data.materials.new(name="OdachiGreatsword_Mat")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        if os.path.isfile(ODACHI_TEX):
            tex = mat.node_tree.nodes.new("ShaderNodeTexImage")
            tex.image = bpy.data.images.load(ODACHI_TEX)
            mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        else:
            bsdf.inputs["Base Color"].default_value = (0.76, 0.78, 0.84, 1.0)
        bsdf.inputs["Metallic"].default_value = 0.55
        bsdf.inputs["Roughness"].default_value = 0.30
    mat.diffuse_color = (0.78, 0.28, 0.24, 1.0)  # High-contrast viewport solid tint so blade pops clearly
    sw.data.materials.clear()
    sw.data.materials.append(mat)
    sw.hide_select = True  # Prevent accidental selection while posing RightHand/RightForeArm
    return sw


def build_stage_and_cameras(scene):
    # Organize reference objects into clean collections
    stage_col = bpy.data.collections.new("Reference_Stage")
    cam_col = bpy.data.collections.new("Reference_Cameras")
    scene.collection.children.link(stage_col)
    scene.collection.children.link(cam_col)

    def move_to_col(obj, col):
        for c in list(obj.users_collection):
            c.objects.unlink(obj)
        col.objects.link(obj)

    # Ground disc (2.6 m radius)
    bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=2.6, depth=0.02, location=(0.0, 0.0, -0.01))
    floor = bpy.context.active_object
    floor.name = "GroundFloor_Z0"
    fmat = bpy.data.materials.new("Stage_GroundMat")
    fmat.diffuse_color = (0.22, 0.25, 0.30, 1.0)
    floor.data.materials.append(fmat)
    floor.hide_select = True
    move_to_col(floor, stage_col)

    # Forward direction indicator arrow (-Y in Blender == +Z Forward in Unity!)
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=(0.0, -1.45, 0.005))
    shaft = bpy.context.active_object
    shaft.name = "ForwardArrow_TargetDir"
    shaft.scale = (0.07, 0.80, 0.006)
    amat = bpy.data.materials.new("Stage_ForwardArrowMat")
    amat.diffuse_color = (0.98, 0.78, 0.18, 1.0)
    shaft.data.materials.append(amat)
    shaft.hide_select = True
    move_to_col(shaft, stage_col)

    # 2.25 m Slash Reach reference ring (matches DoubleSpinSlash slashRadius = 2.25 m)
    bpy.ops.mesh.primitive_torus_add(
        major_radius=2.25, minor_radius=0.012, major_segments=64, minor_segments=8, location=(0.0, 0.0, 0.012)
    )
    ring = bpy.context.active_object
    ring.name = "SlashReachRing_2.25m"
    rmat = bpy.data.materials.new("Stage_ReachRingMat")
    rmat.diffuse_color = (0.88, 0.32, 0.24, 1.0)
    ring.data.materials.append(rmat)
    ring.hide_select = True
    move_to_col(ring, stage_col)

    # Studio lighting for Material Preview / Eevee
    bpy.ops.object.light_add(type="SUN", location=(3.0, -4.0, 6.0))
    sun = bpy.context.active_object
    sun.name = "Studio_KeySun"
    sun.data.energy = 3.0
    sun.rotation_euler = Euler((math.radians(48.0), math.radians(15.0), math.radians(32.0)), "XYZ")
    sun.hide_select = True
    move_to_col(sun, stage_col)

    bpy.ops.object.light_add(type="AREA", location=(-3.5, 3.0, 3.5))
    rim = bpy.context.active_object
    rim.name = "Studio_RimLight"
    rim.data.energy = 110.0
    rim.data.size = 3.0
    rim.hide_select = True
    move_to_col(rim, stage_col)

    # Exact Pixel_Pass 45.710593 deg Orthographic Gameplay Cameras + Anatomical Views
    T = Vector((0.0, -0.05, 1.05))
    cam_specs = [
        ("Cam_Game_Front45", T + Vector((-7.90, -7.90, 11.453)), T, 4.45),
        ("Cam_Game_Rear45",  T + Vector((-7.90, +7.90, 11.453)), T, 4.45),
        ("Cam_Game_Side90",  T + Vector((-11.172, 0.0, 11.453)), T, 4.45),
        ("Cam_Anat_Front",   Vector((0.0, -8.50, 1.15)), Vector((0.0, 0.0, 1.10)), 3.70),
        ("Cam_Anat_Side",    Vector((-8.50, 0.0, 1.15)), Vector((0.0, 0.0, 1.10)), 3.70),
    ]
    cams = {}
    for cname, loc, tgt, oscale in cam_specs:
        cdata = bpy.data.cameras.new(cname)
        cdata.type = "ORTHO"
        cdata.ortho_scale = oscale
        cdata.clip_start = 0.05
        cdata.clip_end = 100.0
        cobj = bpy.data.objects.new(cname, cdata)
        cam_col.objects.link(cobj)
        cobj.location = loc
        cobj.rotation_euler = (tgt - loc).normalized().to_track_quat("-Z", "Y").to_euler()
        cams[cname] = cobj

    scene.camera = cams["Cam_Game_Front45"]


def build_blend_workspace(clip_name, builder_fn, key_beats, out_blend_path, initial_frame):
    os.makedirs(os.path.dirname(out_blend_path), exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=XBOT_FBX)

    arm = next((o for o in bpy.data.objects if o.type == "ARMATURE"), None)
    assert arm is not None, f"Armature not found in {XBOT_FBX}"
    arm.name = "CombatDummy_XBot_Rig"

    # Style XBot meshes cleanly (warm ivory body + cobalt joints) and keep meshes non-selectable for clean posing
    for o in bpy.data.objects:
        if o.type == "MESH":
            is_joint = "joint" in o.name.lower()
            mat = bpy.data.materials.new(name=f"XBot_{'Joints' if is_joint else 'Surface'}_Mat")
            mat.use_nodes = True
            bsdf = mat.node_tree.nodes.get("Principled BSDF")
            col = (0.18, 0.25, 0.38, 1.0) if is_joint else (0.87, 0.88, 0.92, 1.0)
            if bsdf:
                bsdf.inputs["Base Color"].default_value = col
                bsdf.inputs["Roughness"].default_value = 0.50
            mat.diffuse_color = col
            o.data.materials.clear()
            o.data.materials.append(mat)
            o.hide_select = True

    solver = gen.XBotRigSolver(arm)
    mount_textured_odachi(arm, solver)

    # Bake all 3 helpful Actions with Fake User so user can inspect, tweak, or compare freely!
    g_end, g_tracks = gen.build_breathing_stance(gen.guard_2h())
    act_guard = gen.bake_clip_to_action(arm, solver, "Npc_Stance_2H_Guard", g_end, g_tracks)
    act_guard.use_fake_user = True

    s_end, s_tracks = builder_fn()
    act_editable = bake_sparse_editable_action(
        arm, solver, f"{clip_name}_Editable", [f for f, _ in key_beats], s_tracks
    )
    act_full = gen.bake_clip_to_action(arm, solver, clip_name, s_end, s_tracks)
    act_full.use_fake_user = True

    # Leave the exact Unity-matched 60fps clip active on the rig (user can switch to _Editable anytime!)
    arm.animation_data.action = act_full
    if hasattr(act_full, "slots") and len(act_full.slots) > 0:
        arm.animation_data.action_slot = act_full.slots[0]

    scene = bpy.context.scene
    scene.render.fps = gen.FPS
    scene.frame_start = 0
    scene.frame_end = s_end
    scene.frame_set(initial_frame)

    # Add labeled Timeline Markers for every beat
    scene.timeline_markers.clear()
    for f, label in key_beats:
        scene.timeline_markers.new(name=label, frame=f)

    # Studio environment + exact 45.71 deg Pixel_Pass gameplay cameras
    build_stage_and_cameras(scene)
    if scene.world is None:
        scene.world = bpy.data.worlds.new("AnimStudioWorld")
    scene.world.color = (0.14, 0.16, 0.21)

    # Armature display settings ideal for posing
    arm.show_in_front = True
    arm.data.display_type = "OCTAHEDRAL"

    # Put armature in POSE mode with RightHand or Hips ready to select
    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="POSE")
    if "mixamorig:Hips" in arm.data.bones:
        arm.data.bones.active = arm.data.bones["mixamorig:Hips"]

    # Pack external Odachi albedo texture so .blend is 100% portable
    try:
        bpy.ops.file.pack_all()
    except Exception as ex:
        print(f"Warning packing images: {ex}")

    bpy.ops.wm.save_as_mainfile(filepath=out_blend_path)
    print(f"=== SAVED EDITABLE BLEND FILE: {out_blend_path} ===")
    print(f"  Actions: {[a.name for a in bpy.data.actions]}")
    print(f"  Timeline Markers: {len(scene.timeline_markers)}")
    print(f"  Active Camera: {scene.camera.name}")


def main():
    only = "DoubleSpinSlash"
    if "--clip" in sys.argv:
        only = sys.argv[sys.argv.index("--clip") + 1]

    if only in ("DoubleSpinSlash", "all"):
        build_blend_workspace(
            "Npc_2H_DoubleSpinSlash",
            gen.build_2h_double_spin_slash,
            KEY_BEATS,
            OUT_BLEND,
            initial_frame=36,
        )
    if only in ("ChargedPierce", "all"):
        build_blend_workspace(
            "Npc_2H_ChargedPierce",
            gen.build_2h_charged_pierce,
            PIERCE_KEY_BEATS,
            OUT_PIERCE_BLEND,
            initial_frame=43,
        )
    if only in ("TurnaroundBackSlash", "all"):
        build_blend_workspace(
            "Npc_2H_TurnaroundBackSlash",
            gen.build_2h_turnaround_back_slash,
            TURNAROUND_KEY_BEATS,
            OUT_TURNAROUND_BLEND,
            initial_frame=33,
        )


if __name__ == "__main__":
    main()
