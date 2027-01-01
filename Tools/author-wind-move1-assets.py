r"""
Blender 5.2 headless VFX Asset Authoring Pipeline for Move 1 (Checkpoint A / Hit 1 Vertical Slice):
  1. Exports custom UV-mapped 3D VFX meshes to Assets/VFX/WindMove1/Meshes/:
       - SM_WindSlash_Core.fbx   (sculpted ~225 deg cambered crescent blade, U=arc 0..1, V=inner..outer 0..1)
       - SM_WindSlash_Sheath.fbx (wider ~245 deg outer wind-sheath ribbon for layered 3D slash depth)
       - SM_Debris_RockA.fbx     (jagged beveled low-poly floor rock chunk A, flat-shaded)
       - SM_Debris_RockB.fbx     (angular wedge rock chunk B, flat-shaded)
       - SM_Debris_Chip.fbx      (sharp splinter chip C for fine ground scatter)
  2. Renders a true 3D sculpted/metaball 16-frame (4x4) stylized anime cel-shaded dust puff flipbook
     in Blender 5.2 EEVEE with hard 2-tone cel lighting & crisp alpha silhouette, packing it into:
       - Assets/VFX/WindMove1/Textures/T_DustPuff_Flipbook_4x4.png (1024x1024 RGBA)

Run from repo root:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/author-wind-move1-assets.py
"""

import math
import os
import random
import sys
import tempfile
import bpy
import bmesh
from mathutils import Vector, Matrix
from bpy_extras.io_utils import axis_conversion

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
MESH_OUT_DIR = os.path.join(REPO_ROOT, "Assets", "VFX", "WindMove1", "Meshes")
TEX_OUT_DIR = os.path.join(REPO_ROOT, "Assets", "VFX", "WindMove1", "Textures")


def make_unity_mapper(axis_forward: str = "-Z", axis_up: str = "Y"):
    m_b2fbx = axis_conversion(to_forward=axis_forward, to_up=axis_up).to_3x3()
    m_fbx2b = m_b2fbx.inverted()

    def to_blender(ux: float, uy: float, uz: float) -> Vector:
        # Unity FBX import negates X when converting RH FBX -> LH Unity
        return m_fbx2b @ Vector((-ux, uy, uz))

    return to_blender, m_b2fbx


def build_uv_grid_mesh(name: str, u_segs: int, v_segs: int, eval_fn):
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    u_cols = u_segs + 1
    v_rows = v_segs + 1
    grid = []
    for iv in range(v_rows):
        v = iv / float(v_segs)
        row = []
        for iu in range(u_cols):
            u = iu / float(u_segs)
            row.append(bm.verts.new(eval_fn(u, v)))
        grid.append(row)

    for iv in range(v_segs):
        v0 = iv / float(v_segs)
        v1 = (iv + 1) / float(v_segs)
        for iu in range(u_segs):
            u0 = iu / float(u_segs)
            u1 = (iu + 1) / float(u_segs)
            try:
                f = bm.faces.new((grid[iv][iu], grid[iv][iu + 1], grid[iv + 1][iu + 1], grid[iv + 1][iu]))
            except ValueError:
                continue
            f.smooth = True
            for loop, uv in zip(f.loops, ((u0, v0), (u1, v0), (u1, v1), (u0, v1))):
                loop[uv_layer].uv = uv

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return mesh


def build_beveled_debris_mesh(name: str, seed: int, scale_xyz, subdiv: int, bevel_w: float, to_b):
    """Builds a crisp angular anime rock/concrete debris chunk with flat-shaded faceted bevels."""
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=0.5)

    # Generate 4 random angular fracture planes + vertex displacement for unmistakable chiseled stone silhouettes
    planes = []
    for _ in range(4):
        n = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))).normalized()
        d = rng.uniform(0.24, 0.44)
        planes.append((n, d))

    sx, sy, sz = scale_xyz
    for v in bm.verts:
        p = v.co.copy()
        # Directional angular jitter
        p.x *= sx * rng.uniform(0.76, 1.24)
        p.y *= sy * rng.uniform(0.74, 1.26)
        p.z *= sz * rng.uniform(0.76, 1.24)
        # Flatten against fracture planes for sharp anime rock slabs/chips
        for n, d in planes:
            proj = p.dot(n)
            if proj > d:
                p -= n * (proj - d) * 0.72
        v.co = p

    # Recenter to geometric bounds center
    xs = [v.co.x for v in bm.verts]
    ys = [v.co.y for v in bm.verts]
    zs = [v.co.z for v in bm.verts]
    center = Vector(((min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5))
    for v in bm.verts:
        v.co -= center

    # Crisp micro-bevel on edges so stylized toon lighting catches sharp rim highlights
    if bevel_w > 0.0:
        bmesh.ops.bevel(
            bm,
            geom=list(bm.edges),
            offset=bevel_w,
            segments=1,
            profile=0.5,
            affect="EDGES",
            clamp_overlap=True,
        )

    # Convert Unity coords -> Blender export coords
    for v in bm.verts:
        v.co = to_b(v.co.x, v.co.y, v.co.z)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    uv_layer = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        f.smooth = False
        for loop in f.loops:
            co = loop.vert.co
            loop[uv_layer].uv = (0.5 + co.x * 0.8, 0.5 + co.z * 0.8)

    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return mesh


def export_fbx_mesh(mesh, filename: str, axis_forward: str, axis_up: str, m_b2fbx):
    os.makedirs(MESH_OUT_DIR, exist_ok=True)
    obj = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj

    out_path = os.path.join(MESH_OUT_DIR, filename)
    bpy.ops.export_scene.fbx(
        filepath=out_path,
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
        axis_forward=axis_forward,
        axis_up=axis_up,
    )

    u_pts = [Vector((-p.x, p.y, p.z)) for p in (m_b2fbx @ v.co for v in mesh.vertices)]
    mn = [round(min(p[i] for p in u_pts), 3) for i in range(3)]
    mx = [round(max(p[i] for p in u_pts), 3) for i in range(3)]
    print(f"  [MESH] {filename:<24} verts={len(mesh.vertices):4d} polys={len(mesh.polygons):4d} Unity={mn}..{mx} ({os.path.getsize(out_path)} B)")

    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.meshes.remove(mesh, do_unlink=True)


def export_all_hit1_meshes():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    axis_forward, axis_up = "-Z", "Y"
    to_b, m_b2fbx = make_unity_mapper(axis_forward, axis_up)
    print("=== [Checkpoint A] Exporting Hit 1 Blender 5.2 VFX Meshes ===")

    # 1. SM_WindSlash_Core.fbx — Sculpted ~225 deg curved crescent wind blade
    #    Centered at origin, sweeping CW from left-rear (202 deg) across forward +Z (90 deg) to right-rear (-23 deg).
    #    Cambered cross-section gives dramatic volumetric read from our 45 deg isometric camera!
    def eval_slash_core(u: float, v: float) -> Vector:
        ang = math.radians(202.0 - u * 225.0)
        # Keep generous inner sweep body across the middle, tapering cleanly toward tips
        arc_env = math.sin(math.pi * u) ** 0.42
        r_outer = 1.00 + 0.04 * math.sin(math.pi * u)
        r_inner = 0.88 - 0.56 * arc_env  # 0.32 at widest center -> sharp 0.88 at tips
        r = r_inner + (r_outer - r_inner) * v
        # Sculpted dome camber with slight forward-edge curl (looks 3D from top-down AND side angles)
        camber = 0.22 * (4.0 * v * (1.0 - v)) * (0.40 + 0.60 * arc_env) + 0.05 * (v ** 2) * arc_env
        return to_b(math.cos(ang) * r, camber, math.sin(ang) * r)

    export_fbx_mesh(build_uv_grid_mesh("SM_WindSlash_Core", 60, 6, eval_slash_core), "SM_WindSlash_Core.fbx", axis_forward, axis_up, m_b2fbx)

    # 2. SM_WindSlash_Sheath.fbx — Wider, lofted outer translucent air-sheath (~245 deg) wrapping the core
    def eval_slash_sheath(u: float, v: float) -> Vector:
        ang = math.radians(212.0 - u * 245.0)
        arc_env = math.sin(math.pi * u) ** 0.48
        r_outer = 1.14 + 0.05 * arc_env
        r_inner = 0.82 - 0.54 * arc_env
        r = r_inner + (r_outer - r_inner) * v
        # Higher, sweeping ribbon bowl so outer wind sheath floats organically around the core cut
        camber = 0.34 * (4.0 * v * (1.0 - v)) * (0.35 + 0.65 * arc_env) - 0.04 * (1.0 - v)
        return to_b(math.cos(ang) * r, camber, math.sin(ang) * r)

    export_fbx_mesh(build_uv_grid_mesh("SM_WindSlash_Sheath", 60, 6, eval_slash_sheath), "SM_WindSlash_Sheath.fbx", axis_forward, axis_up, m_b2fbx)

    # 3. Three distinct jagged beveled low-poly rock/concrete debris chunks for World-Collision Shuriken Mesh particles
    export_fbx_mesh(build_beveled_debris_mesh("SM_Debris_RockA", 101, (1.15, 0.72, 0.95), 1, 0.035, to_b), "SM_Debris_RockA.fbx", axis_forward, axis_up, m_b2fbx)
    export_fbx_mesh(build_beveled_debris_mesh("SM_Debris_RockB", 209, (0.85, 1.10, 0.78), 1, 0.030, to_b), "SM_Debris_RockB.fbx", axis_forward, axis_up, m_b2fbx)
    export_fbx_mesh(build_beveled_debris_mesh("SM_Debris_Chip", 317, (1.35, 0.42, 0.70), 1, 0.022, to_b), "SM_Debris_Chip.fbx", axis_forward, axis_up, m_b2fbx)

    # 4. SM_WindImpact_AirSlug.fbx — Lightweight translucent aerodynamic air-slug carrier (length = 2.05m along +Z)
    #    UV: u = circumference (0..1), v = 0 (rear) -> 1 (front nose)
    def eval_impact_air_slug(u: float, v: float) -> Vector:
        ang = u * 2.0 * math.pi
        if v < 0.16:
            t = v / 0.16
            phi = t * (math.pi * 0.5)
            r = 0.48 * math.sin(phi) + 0.002
            z = 0.20 - 0.42 * math.cos(phi)
        elif v <= 0.88:
            t = (v - 0.16) / 0.72
            r = 0.48 + (0.18 - 0.48) * (t ** 0.92)
            z = 0.20 + t * 1.66
        else:
            t = (v - 0.88) / 0.12
            phi = t * (math.pi * 0.5)
            r = 0.18 * math.cos(phi) + 0.002
            z = 1.86 + 0.19 * math.sin(phi)
        return to_b(math.cos(ang) * r, math.sin(ang) * r, z)

    export_fbx_mesh(build_uv_grid_mesh("SM_WindImpact_AirSlug", 32, 24, eval_impact_air_slug), "SM_WindImpact_AirSlug.fbx", axis_forward, axis_up, m_b2fbx)

    # 5. SM_WindGust_Cone.fbx — Wider, tapered, billowing aerodynamic pressure gust cone (length = 6.8m along +Z)
    #    Starts at curved directional strike aperture (r=0.38m) and billows smoothly outward to r=1.48m downwind
    #    with gentle organic airflow wave ripples (replaces thin straight laser rod SM_WindImpact_CentralNeedle!).
    #    UV: u = circumference (0..1), v = 0 (strike origin) -> 1 (downwind billowing mouth)
    def eval_wind_gust_cone(u: float, v: float) -> Vector:
        ang = u * 2.0 * math.pi
        z = v * 6.80
        # Smooth aerodynamic trumpet flare: starts cohesive near strike plane, billows wide downwind
        flare = 0.36 + 1.12 * (v ** 0.72)
        # Subtle organic airflow ripple so the pressure cone never reads as a rigid geometric cylinder/rod
        billow = 1.0 + 0.08 * math.sin(ang * 3.0 + v * 5.2) * math.sin(math.pi * v) + 0.045 * math.cos(ang * 5.0 - v * 7.5) * v
        r = flare * billow
        # Slight upward aerodynamic lift along the downwind gust tail
        lift_y = 0.22 * (v ** 1.4)
        return to_b(math.cos(ang) * r, math.sin(ang) * r * 0.86 + lift_y, z)

    export_fbx_mesh(build_uv_grid_mesh("SM_WindGust_Cone", 36, 24, eval_wind_gust_cone), "SM_WindGust_Cone.fbx", axis_forward, axis_up, m_b2fbx)

    # 6. SM_WindCard_XY.fbx — Clean unit 2D sprite quad [-0.5..+0.5] in Unity XY plane facing +Z
    #    Used by VelocityPerpendicular 2D shock-ring flipbooks and angled 2D crescent wind-arch flipbooks!
    def eval_unit_quad(u: float, v: float) -> Vector:
        return to_b(u - 0.5, v - 0.5, 0.0)

    export_fbx_mesh(build_uv_grid_mesh("SM_WindCard_XY", 1, 1, eval_unit_quad), "SM_WindCard_XY.fbx", axis_forward, axis_up, m_b2fbx)

    # 7. Coherent Multi-Track 3D Forward Wind Path Ribbons (ParticleFX BroadGust + Whitecap + Slipstream anatomy in true 3D!)
    #    All 3 meshes share the EXACT SAME 3 asymmetric forward-sweeping 3D helical splines from z=-1.1m behind Niko -> +9.4m downrange:
    #      - SM_WindPath_BroadGust.fbx  : Wide cambered volumetric air-cushion ribbon (width 0.36 -> 0.78m)
    #      - SM_WindPath_Whitecap.fbx   : Crisp narrow sunlit crest ribbon riding dead-center on BroadGust (+0.02m radial offset)
    #      - SM_WindPath_Slipstream.fbx : Medium secondary ribbon offset outward & phase-shifted (+0.24m radial, +0.34 rad)
    def build_coherent_wind_paths(
        name: str,
        width_start: float,
        width_end: float,
        radial_offset: float,
        phase_offset: float,
        camber_depth: float,
        u_segs: int = 72,
        v_segs: int = 4,
    ):
        bm = bmesh.new()
        uv_layer = bm.loops.layers.uv.new("UVMap")
        u_cols = u_segs + 1
        v_rows = v_segs + 1

        # 3 asymmetric forward-sweeping 3D helical paths:
        #   (z_start, z_end, r_start, r_end, turns, phase0, y_start, y_end, width_mul)
        path_specs = [
            # Path 0: Primary hero helix — pulls from left-rear behind Niko & sweeps 9.4m downrange
            (-1.10, 9.40, 0.38, 1.48,  1.28,  2.55,  0.12,  0.44, 1.08),
            # Path 1: Counter-phase inner gust — sweeps right-low across strike plane & weaves tightly forward
            (-0.85, 9.10, 0.28, 1.12, -1.52, -0.55, -0.14,  0.26, 0.88),
            # Path 2: Wide outer sweeping over-arc — pulls from upper-back & flares wide over the corridor
            (-1.25, 8.85, 0.52, 1.82,  0.92,  0.80,  0.34,  0.64, 1.14),
        ]

        def eval_center(spec, u: float) -> Vector:
            z0, z1, r0, r1, turns, ph0, y0, y1, _ = spec
            z = z0 + (z1 - z0) * u
            # Smooth trumpet expansion with slight organic pinch near strike plane (u ~ 0.14)
            r_grow = r0 + (r1 - r0) * (u ** 0.76)
            pinch = 1.0 - 0.18 * math.exp(-(((u - 0.14) / 0.11) ** 2))
            r = max(0.14, r_grow * pinch + radial_offset)
            ang = ph0 + phase_offset + turns * 2.0 * math.pi * (u ** 0.88)
            x = math.cos(ang) * r
            # Gentle vertical flattening (0.72) + aerodynamic upward lift along downwind tail
            y = math.sin(ang) * (r * 0.68) + (y0 + (y1 - y0) * (u ** 1.25))
            return Vector((x, y, z))

        for spec in path_specs:
            w_mul = spec[8]
            grid = []
            centers = [eval_center(spec, iu / float(u_segs)) for iu in range(u_cols)]

            for iv in range(v_rows):
                v = iv / float(v_segs)
                w_off = (v - 0.5)
                row = []
                for iu in range(u_cols):
                    u = iu / float(u_segs)
                    c = centers[iu]
                    c_prev = centers[max(0, iu - 1)]
                    c_next = centers[min(u_cols - 1, iu + 1)]
                    tangent = (c_next - c_prev)
                    if tangent.length < 1e-5:
                        tangent = Vector((0.0, 0.0, 1.0))
                    else:
                        tangent.normalize()

                    # Radial outward normal from corridor spine for lush curved volumetric shading
                    rad_vec = Vector((c.x, c.y * 0.85, 0.0))
                    if rad_vec.length < 1e-4:
                        rad_vec = Vector((1.0, 0.0, 0.0))
                    else:
                        rad_vec.normalize()

                    # Blend ribbon width vector between tangent x up and tangent x radial so isometric camera always sees bold surface area!
                    side_up = tangent.cross(Vector((0.0, 1.0, 0.0)))
                    if side_up.length < 1e-4:
                        side_up = Vector((1.0, 0.0, 0.0))
                    else:
                        side_up.normalize()
                    side_rad = tangent.cross(rad_vec)
                    if side_rad.length < 1e-4:
                        side_rad = side_up
                    else:
                        side_rad.normalize()

                    # Keep ribbon orientation consistent & face-open toward isometric pitch
                    if side_rad.dot(side_up) < 0.0:
                        side_rad = -side_rad
                    ribbon_side = (side_up * 0.58 + side_rad * 0.42).normalized()
                    ribbon_norm = ribbon_side.cross(tangent).normalized()
                    if ribbon_norm.y < -0.35:
                        ribbon_norm = -ribbon_norm

                    # Smooth longitudinal width growth + gentle end taper
                    end_env = math.sin(math.pi * max(0.01, min(0.99, u))) ** 0.30
                    w_cur = (width_start + (width_end - width_start) * (u ** 0.72)) * w_mul * (0.35 + 0.65 * end_env)
                    # Cambered airfoil cross-section gives genuine 3D volumetric light-and-shadow shading!
                    camber = camber_depth * w_cur * (1.0 - 4.0 * w_off * w_off)

                    p_u = c + ribbon_side * (w_cur * w_off) + ribbon_norm * camber
                    row.append(bm.verts.new(to_b(p_u.x, p_u.y, p_u.z)))
                grid.append(row)

            for iv in range(v_segs):
                v0 = iv / float(v_segs)
                v1 = (iv + 1) / float(v_segs)
                for iu in range(u_segs):
                    u0 = iu / float(u_segs)
                    u1 = (iu + 1) / float(u_segs)
                    try:
                        f = bm.faces.new((grid[iv][iu], grid[iv][iu + 1], grid[iv + 1][iu + 1], grid[iv + 1][iu]))
                    except ValueError:
                        continue
                    f.smooth = True
                    for loop, uv in zip(f.loops, ((u0, v0), (u1, v0), (u1, v1), (u0, v1))):
                        loop[uv_layer].uv = uv

        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        return mesh

    export_fbx_mesh(build_coherent_wind_paths("SM_WindPath_BroadGust", 0.34, 0.76, 0.00, 0.00, 0.24), "SM_WindPath_BroadGust.fbx", axis_forward, axis_up, m_b2fbx)
    export_fbx_mesh(build_coherent_wind_paths("SM_WindPath_Whitecap",  0.08, 0.16, 0.025, 0.00, 0.16), "SM_WindPath_Whitecap.fbx", axis_forward, axis_up, m_b2fbx)
    export_fbx_mesh(build_coherent_wind_paths("SM_WindPath_Slipstream", 0.16, 0.34, 0.22, 0.34, 0.20), "SM_WindPath_Slipstream.fbx", axis_forward, axis_up, m_b2fbx)

    # 9. Four low-profile flush irregular polygonal Voronoi floor plates (PHASE 6-8 — PRESERVED UNCHANGED!)
    #    Top-face UVs scale at exact 0.1 tiles/meter to match MovementGym's DevArenaFloor (18 tiles / 180m) 1:1.
    def build_voronoi_plate_mesh(name: str, seed: int, sides: int, radius: float, thickness: float):
        rng = random.Random(seed)
        bm = bmesh.new()

        # Irregular convex Voronoi polygon vertices in Unity XZ plane
        angles = []
        for i in range(sides):
            base_a = (i / float(sides)) * 2.0 * math.pi
            angles.append(base_a + rng.uniform(-0.24, 0.24))
        angles.sort()

        top_verts = []
        bot_verts = []
        for a in angles:
            r = radius * rng.uniform(0.76, 1.18)
            x_u = math.cos(a) * r
            z_u = math.sin(a) * r
            # Top flush at y = 0.0, bottom at y = -thickness (slightly inset for fractured rock taper)
            top_verts.append(bm.verts.new(to_b(x_u, 0.0, z_u)))
            bot_verts.append(bm.verts.new(to_b(x_u * 0.94, -thickness, z_u * 0.94)))

        top_face = bm.faces.new(top_verts)
        bm.faces.new(list(reversed(bot_verts)))
        for i in range(sides):
            j = (i + 1) % sides
            bm.faces.new((top_verts[j], top_verts[i], bot_verts[i], bot_verts[j]))

        # Subtle fracture micro-bevel on the top rim so light catches the hairline plate crack cleanly
        bmesh.ops.bevel(
            bm,
            geom=list(top_face.edges),
            offset=0.015,
            segments=1,
            profile=0.5,
            affect="EDGES",
            clamp_overlap=True,
        )

        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        uv_layer = bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            f.smooth = False
            for loop in f.loops:
                # Reconstruct Unity XZ for exact 0.1 tiles/m Gym_Floor alignment
                p_fbx = m_b2fbx @ loop.vert.co
                ux, uz = -p_fbx.x, p_fbx.z
                loop[uv_layer].uv = (0.5 + ux * 0.10, 0.5 + uz * 0.10)

        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        return mesh

    export_fbx_mesh(build_voronoi_plate_mesh("SM_VoronoiPlate_01", 601, 5, 0.62, 0.095), "SM_VoronoiPlate_01.fbx", axis_forward, axis_up, m_b2fbx)
    export_fbx_mesh(build_voronoi_plate_mesh("SM_VoronoiPlate_02", 719, 6, 0.72, 0.105), "SM_VoronoiPlate_02.fbx", axis_forward, axis_up, m_b2fbx)
    export_fbx_mesh(build_voronoi_plate_mesh("SM_VoronoiPlate_03", 839, 4, 0.54, 0.090), "SM_VoronoiPlate_03.fbx", axis_forward, axis_up, m_b2fbx)
    export_fbx_mesh(build_voronoi_plate_mesh("SM_VoronoiPlate_04", 953, 7, 0.66, 0.110), "SM_VoronoiPlate_04.fbx", axis_forward, axis_up, m_b2fbx)


def render_cel_dust_flipbook_4x4():
    """
    Renders a genuine 3D metaball anime cloud puff sequence (16 frames, 256x256 each) in Blender 5.2 EEVEE
    using a crisp 2-tone cel shader (bright sunlit upper rim + hard-stepped shadow valley + clean silhouette)
    and packs them into a 1024x1024 RGBA 4x4 flipbook sprite sheet (top-left frame 0 -> bottom-right frame 15).
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    os.makedirs(TEX_OUT_DIR, exist_ok=True)
    out_path = os.path.join(TEX_OUT_DIR, "T_DustPuff_Flipbook_4x4.png")
    print("=== [Checkpoint A] Rendering 3D Metaball Cel-Shaded 4x4 Anime Dust Flipbook (Blender 5.2 EEVEE) ===")

    scene = bpy.context.scene
    col = scene.collection
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.film_transparent = True
    scene.render.resolution_x = 256
    scene.render.resolution_y = 256
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0

    # Orthographic front camera looking along +Y at origin
    cam_data = bpy.data.cameras.new("FlipCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 3.45
    cam_obj = bpy.data.objects.new("FlipCam", cam_data)
    col.objects.link(cam_obj)
    cam_obj.location = (0.0, -5.0, 0.0)
    cam_obj.rotation_euler = (math.pi * 0.5, 0.0, 0.0)
    scene.camera = cam_obj

    # Crisp upper-left key sun matching RigelFrix anime lighting direction
    sun_data = bpy.data.lights.new("CelSun", type="SUN")
    sun_data.energy = 3.0
    sun_obj = bpy.data.objects.new("CelSun", sun_data)
    col.objects.link(sun_obj)
    sun_obj.rotation_euler = (math.radians(48.0), math.radians(-18.0), math.radians(32.0))

    # Stylized 3-value Anime Cloud Cel Shader (Pure grayscale luminance in RGB so Unity tints freely!)
    #   Shadow band = 0.38, Mid band = 0.74, Crisp Lit Crown = 0.98 — sharp transitions, zero muddy gradients!
    mat = bpy.data.materials.new("AnimeCelSmokeMat")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    n_out = nt.nodes.new("ShaderNodeOutputMaterial")
    n_diff = nt.nodes.new("ShaderNodeBsdfDiffuse")
    n_diff.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    n_s2rgb = nt.nodes.new("ShaderNodeShaderToRGB")

    # Add subtle 3D procedural bump displacement into shading so cloud lobes have organic hand-drawn valleys
    n_texcoord = nt.nodes.new("ShaderNodeTexCoord")
    n_noise = nt.nodes.new("ShaderNodeTexNoise")
    n_noise.inputs["Scale"].default_value = 3.4
    n_noise.inputs["Detail"].default_value = 4.0
    n_noise.inputs["Roughness"].default_value = 0.45
    n_bump = nt.nodes.new("ShaderNodeBump")
    n_bump.inputs["Strength"].default_value = 0.24
    n_bump.inputs["Distance"].default_value = 0.12

    n_ramp = nt.nodes.new("ShaderNodeValToRGB")
    cr = n_ramp.color_ramp
    cr.interpolation = "LINEAR"
    # Sharp stepped 3-band anime cloud cel ramp (tight transition bands = crisp hand-drawn look!)
    cr.elements[0].position = 0.22
    cr.elements[0].color = (0.36, 0.36, 0.36, 1.0)
    cr.elements[1].position = 0.27
    cr.elements[1].color = (0.70, 0.70, 0.70, 1.0)
    e2 = cr.elements.new(0.62)
    e2.color = (0.73, 0.73, 0.73, 1.0)
    e3 = cr.elements.new(0.68)
    e3.color = (0.98, 0.98, 0.98, 1.0)

    n_emit = nt.nodes.new("ShaderNodeEmission")
    n_emit.inputs["Strength"].default_value = 1.0

    nt.links.new(n_texcoord.outputs["Object"], n_noise.inputs["Vector"])
    nt.links.new(n_noise.outputs["Fac"], n_bump.inputs["Height"])
    nt.links.new(n_bump.outputs["Normal"], n_diff.inputs["Normal"])
    nt.links.new(n_diff.outputs["BSDF"], n_s2rgb.inputs["Shader"])
    nt.links.new(n_s2rgb.outputs["Color"], n_ramp.inputs["Fac"])
    nt.links.new(n_ramp.outputs["Color"], n_emit.inputs["Color"])
    nt.links.new(n_emit.outputs["Emission"], n_out.inputs["Surface"])

    # Cohesive billowing anime cauliflower cloud puff (tight overlapping mass on frames 0..8,
    # then organic crescent hollow breakup into curving cloud wisps on frames 9..15 — NEVER separated spokes!)
    mball = bpy.data.metaballs.new("AnimeDustCloud")
    mball.resolution = 0.042
    mball.render_resolution = 0.028
    mball.threshold = 0.48
    mball_obj = bpy.data.objects.new("AnimeDustCloud", mball)
    col.objects.link(mball_obj)
    mball_obj.data.materials.append(mat)

    # Tight, lush overlapping hero cloud domes forming an iconic rounded anime cloud silhouette
    hero_lobes = [
        # (angle_deg, dist0, dist1, r0, r1, y_depth, spin_deg, fade_start)
        (   8, 0.10, 0.56, 0.44, 0.72, -0.14,  18, 0.70),
        (  62, 0.12, 0.62, 0.48, 0.78,  0.08, -16, 0.74),
        ( 122, 0.11, 0.58, 0.46, 0.76, -0.10,  16, 0.72),
        ( 182, 0.10, 0.54, 0.42, 0.68,  0.12, -18, 0.68),
        ( 242, 0.12, 0.60, 0.45, 0.74, -0.06,  20, 0.71),
        ( 302, 0.11, 0.55, 0.43, 0.70,  0.10, -15, 0.69),
    ]
    # Secondary shoulder puffs tucked right between hero domes so silhouette stays lush & chunky
    shoulder_lobes = [
        (  35, 0.12, 0.72, 0.28, 0.52,  0.04,  24, 0.76),
        (  92, 0.14, 0.76, 0.30, 0.54, -0.08, -22, 0.78),
        ( 152, 0.12, 0.70, 0.26, 0.48,  0.10,  22, 0.74),
        ( 212, 0.13, 0.74, 0.29, 0.50, -0.05, -24, 0.77),
        ( 272, 0.11, 0.68, 0.27, 0.46,  0.07,  20, 0.73),
        ( 332, 0.13, 0.75, 0.28, 0.51, -0.06, -20, 0.78),
    ]

    def ease_out_expo(t):
        return 1.0 if t >= 0.999 else 1.0 - (2.0 ** (-7.5 * t))

    def smoothstep(a, b, x):
        t = max(0.0, min(1.0, (x - a) / max(1e-5, b - a)))
        return t * t * (3.0 - 2.0 * t)

    with tempfile.TemporaryDirectory() as tmpdir:
        frame_paths = []
        for fi in range(16):
            u = fi / 15.0
            burst = ease_out_expo(u)

            mball.elements.clear()

            # Solid inner cloud heart: keeps puff completely unified on frames 0..8, then recedes smoothly
            core_fade = 1.0 - smoothstep(0.46, 0.78, u)
            if core_fade > 0.04:
                el = mball.elements.new(type="BALL")
                el.co = (0.02 * u, -0.06, 0.05 * burst)
                el.radius = (0.58 + 0.36 * burst) * (0.20 + 0.80 * core_fade)

            # Hero billowing domes
            for ang_deg, d0, d1, r0, r1, yd, spin, fstart in hero_lobes:
                fade = 1.0 - smoothstep(fstart, 1.00, u)
                if fade <= 0.04:
                    continue
                ang = math.radians(ang_deg + spin * u)
                dist = d0 + (d1 - d0) * burst
                swell = math.sin(min(1.0, u * 1.45) * math.pi * 0.5)
                rad = (r0 + (r1 - r0) * swell) * (0.14 + 0.86 * fade)
                el = mball.elements.new(type="BALL")
                el.co = (math.cos(ang) * dist, yd, math.sin(ang) * dist + 0.14 * u)
                el.radius = max(0.06, rad)

            # Tucked shoulder billows expanding outward and curling off as crisp rim cloudlets late
            for ang_deg, d0, d1, r0, r1, yd, spin, fstart in shoulder_lobes:
                pop = smoothstep(0.00, 0.18, u)
                fade = 1.0 - smoothstep(fstart, 1.05, u)
                if pop * fade <= 0.04:
                    continue
                ang = math.radians(ang_deg + spin * u)
                dist = d0 + (d1 - d0) * (burst * 0.82 + u * 0.18)
                rad = (r0 + (r1 - r0) * pop) * (0.16 + 0.84 * fade)
                el = mball.elements.new(type="BALL")
                el.co = (math.cos(ang) * dist, yd, math.sin(ang) * dist + 0.18 * u)
                el.radius = max(0.05, rad)

            # Late anime smoke-curl breakup: negative cutter hollows out center cleanly from frame 8 onward
            carve = smoothstep(0.48, 0.88, u) * (1.0 - smoothstep(0.92, 1.02, u))
            if carve > 0.03:
                for cx, cz, cr_max in [(0.04, -0.02, 0.84), (-0.24, 0.28, 0.52), (0.30, -0.22, 0.48)]:
                    neg = mball.elements.new(type="BALL")
                    neg.use_negative = True
                    neg.co = (cx * (0.4 + 0.6 * u), -0.08, cz * (0.4 + 0.6 * u))
                    neg.radius = cr_max * carve

            # Ensure final frame 15 stays crisp & subtle rather than totally empty or abrupt
            fp = os.path.join(tmpdir, f"f_{fi:02d}.png")
            scene.render.filepath = fp
            bpy.ops.render.render(write_still=True)
            frame_paths.append(fp)

        # Pack 4x4 grid into 1024x1024 RGBA using Blender's image API (no external PIL needed inside Blender!)
        atlas_size = 1024
        tile = 256
        atlas = bpy.data.images.new("DustAtlas", width=atlas_size, height=atlas_size, alpha=True)
        atlas_px = [0.0] * (atlas_size * atlas_size * 4)

        for fi, fp in enumerate(frame_paths):
            col_i = fi % 4
            row_from_top = fi // 4
            # Blender image pixels are bottom-to-top; Unity Shuriken TextureSheetAnimation reads row 0 = TOP row!
            row_from_bottom = 3 - row_from_top
            im = bpy.data.images.load(fp)
            src = list(im.pixels)
            for y in range(tile):
                dst_y = row_from_bottom * tile + y
                src_off = y * tile * 4
                dst_off = (dst_y * atlas_size + col_i * tile) * 4
                atlas_px[dst_off : dst_off + tile * 4] = src[src_off : src_off + tile * 4]
            bpy.data.images.remove(im)

        atlas.pixels.foreach_set(atlas_px)
        atlas.filepath_raw = out_path
        atlas.file_format = "PNG"
        atlas.save()
        print(f"  [FLIPBOOK] {out_path} ({os.path.getsize(out_path)} B)")


def main():
    export_all_hit1_meshes()
    if "--meshes-only" not in sys.argv:
        render_cel_dust_flipbook_4x4()


if __name__ == "__main__":
    main()
