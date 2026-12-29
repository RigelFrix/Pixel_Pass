r"""
Asset authoring pipeline for Pixel_Pass Anime Punch Impact VFX
(Assets/VFX/AnimePunchImpact/Meshes/ & Assets/VFX/AnimePunchImpact/Textures/).

Supports two modes automatically:
  1. Blender 5.2 headless mode (when executed by blender.exe):
     Exports 3 custom UV-mapped 3D VFX meshes with Unity-matched axes (-Z fwd, +Y up):
       - SM_AnimePunch_AirSwirl.fbx      (Type B 360-deg sweeping flared air veil ribbon, seamless [0..1] UVs)
       - SM_AnimePunch_RingDisc.fbx      (Flared conical-annular radial punch ring facing +Z, planar [0..1] UVs)
       - SM_AnimePunch_GroundWakeQuad.fbx(Flat ground-aligned dash wake strip in XZ plane, [0..1] UVs)
  2. Standard Python mode (NumPy + Pillow):
     Authors 5 crisp graphic textures:
       - T_AirDistortion_FlowNoise.png   (512x512 seamless turbulent flow normal RG + noise B + plume mask A)
       - T_AirSwirl_BrushStreaks.png     (1024x512 seamless-U longitudinal painted wind brush streaks)
       - T_RadialRing_AsymBrush.png      (1024x1024 asymmetric variable-width calligraphy ring SDF + breakup)
       - T_PierceNeedle_Mask.png         (512x512 crisp tapered anime punch pierce needle + ink rim)
       - T_GroundWake_CelSweep.png       (1024x512 jagged wind-torn cel floor wake SDF + tail-to-tip dissolve)

Usage:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/author-anime-punch-vfx-assets.py
  python Tools/author-anime-punch-vfx-assets.py
"""

import math
import os
import sys

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
MESH_OUT_DIR = os.path.join(REPO_ROOT, "Assets", "VFX", "AnimePunchImpact", "Meshes")
TEX_OUT_DIR = os.path.join(REPO_ROOT, "Assets", "VFX", "AnimePunchImpact", "Textures")


def run_blender_mesh_export():
    import bpy
    import bmesh
    from mathutils import Vector
    from bpy_extras.io_utils import axis_conversion

    os.makedirs(MESH_OUT_DIR, exist_ok=True)
    m_b2fbx = axis_conversion(to_forward="-Z", to_up="Y").to_3x3()
    m_fbx2b = m_b2fbx.inverted()

    def to_b(ux: float, uy: float, uz: float) -> Vector:
        # Unity FBX import negates X when converting RH FBX -> LH Unity
        return m_fbx2b @ Vector((-ux, uy, uz))

    def clear_scene():
        bpy.ops.wm.read_factory_settings(use_empty=True)

    def build_uv_grid(name: str, u_segs: int, v_segs: int, eval_fn, flip_winding: bool = False):
        bm = bmesh.new()
        uv_layer = bm.loops.layers.uv.new("UVMap")
        grid = []
        for iv in range(v_segs + 1):
            v = iv / float(v_segs)
            row = []
            for iu in range(u_segs + 1):
                u = iu / float(u_segs)
                row.append(bm.verts.new(eval_fn(u, v)))
            grid.append(row)

        for iv in range(v_segs):
            v0 = iv / float(v_segs)
            v1 = (iv + 1) / float(v_segs)
            for iu in range(u_segs):
                u0 = iu / float(u_segs)
                u1 = (iu + 1) / float(u_segs)
                verts = (grid[iv][iu], grid[iv][iu + 1], grid[iv + 1][iu + 1], grid[iv + 1][iu])
                uvs = ((u0, v0), (u1, v0), (u1, v1), (u0, v1))
                if flip_winding:
                    verts = (verts[0], verts[3], verts[2], verts[1])
                    uvs = (uvs[0], uvs[3], uvs[2], uvs[1])
                try:
                    f = bm.faces.new(verts)
                except ValueError:
                    continue
                f.smooth = True
                for loop, uv in zip(f.loops, uvs):
                    loop[uv_layer].uv = uv

        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        return mesh

    def export_single_mesh(name: str, u_segs: int, v_segs: int, eval_fn, filename: str):
        clear_scene()
        mesh = build_uv_grid(name, u_segs=u_segs, v_segs=v_segs, eval_fn=eval_fn)
        obj = bpy.data.objects.new(mesh.name, mesh)
        bpy.context.collection.objects.link(obj)
        bpy.context.view_layer.objects.active = obj
        obj.select_set(True)

        out_path = os.path.join(MESH_OUT_DIR, filename)
        bpy.ops.export_scene.fbx(
            filepath=out_path,
            use_selection=True,
            global_scale=1.0,
            apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_ALL",
            axis_forward="-Z",
            axis_up="Y",
            object_types={"MESH"},
            use_mesh_modifiers=True,
            mesh_smooth_type="FACE",
            use_tspace=True,
            bake_anim=False,
            add_leaf_bones=False,
        )
        print(f"[AnimePunchVFX/Blender] Exported {out_path} ({len(mesh.vertices)} verts, {len(mesh.polygons)} faces)")

    # 1. SM_AnimePunch_AirSwirl.fbx
    # Wide sweeping flared air-veil ribbon wrapping 330 deg around Y with subtle helical rise & organic flare
    # (matches Plate 1 Type B 00:05.51-00:05.67 curved air veil where floor grid reads clearly through streaks)
    def eval_air_swirl(u: float, v: float) -> Vector:
        # u in [0..1] sweeps 345 deg around Y; v in [0..1] goes from inner-bottom skirt to outer-flared rim
        angle = u * math.radians(345.0)
        # Flared bowl profile: tighter around waist/knees at v=0, sweeping outward into wide ribbon veil at v=1
        r_base = 0.62 + 0.92 * (v ** 1.15)
        # Gentle spiral expansion as the wind sweeps around the character
        r_spiral = r_base * (0.88 + 0.24 * math.sin(u * math.pi))
        # Subtle aerodynamic ripple
        r = r_spiral + 0.05 * math.sin(u * 4.0 * math.pi) * math.sin(v * math.pi)
        # Helical height tilt so the air ribbon reads dynamically from an angled orthographic camera
        y = -0.32 + 0.96 * v + 0.22 * math.sin(angle * 1.0 + 0.6) * (0.35 + 0.65 * v)
        ux = math.cos(angle) * r
        uz = math.sin(angle) * r
        return to_b(ux, y, uz)

    export_single_mesh("SM_AnimePunch_AirSwirl", 56, 10, eval_air_swirl, "SM_AnimePunch_AirSwirl.fbx")

    # 2. SM_AnimePunch_RingDisc.fbx
    # Planar radial disc in XY facing +Z with subtle forward aerodynamic camber (+Z dish) so rings never
    # vanish to a 1px sliver from angled isometric/orthographic cameras. Planar UVs in [0..1] x [0..1].
    def eval_ring_disc(u: float, v: float) -> Vector:
        # u in [0..1] maps x in [-1..1], v in [0..1] maps y in [-1..1]
        ux = (u - 0.5) * 2.0
        uy = (v - 0.5) * 2.0
        r = min(1.42, math.hypot(ux, uy))
        # Subtle forward pressure dish peaking near the ring crest (r ~ 0.78)
        uz = 0.16 * math.exp(-((r - 0.72) ** 2) / 0.18) - 0.06 * (r ** 2)
        return to_b(ux, uy, uz)

    export_single_mesh("SM_AnimePunch_RingDisc", 16, 16, eval_ring_disc, "SM_AnimePunch_RingDisc.fbx")

    # 3. SM_AnimePunch_GroundWakeQuad.fbx
    # Ground-aligned flat XZ wake ribbon trailing behind the punching character:
    # u=0 -> leading foot/punch front (z = +0.55m), u=1 -> trailing wind-torn tail (z = -3.85m)
    # v=0..1 -> lateral width (flaring slightly wider toward the rear sweep)
    def eval_ground_wake(u: float, v: float) -> Vector:
        uz = 0.55 - u * 4.40
        half_w = 0.58 + 0.68 * (u ** 0.75)
        ux = (v - 0.5) * 2.0 * half_w
        # Stay razor-flat at y=0 (runner offsets +0.03m above raycast floor normal)
        uy = 0.008 * math.sin(v * math.pi) * (1.0 - u)
        return to_b(ux, uy, uz)

    export_single_mesh("SM_AnimePunch_GroundWakeQuad", 24, 8, eval_ground_wake, "SM_AnimePunch_GroundWakeQuad.fbx")


def run_python_texture_authoring():
    import numpy as np
    from PIL import Image

    os.makedirs(TEX_OUT_DIR, exist_ok=True)

    def smoothstep(edge0, edge1, x):
        t = np.clip((x - edge0) / np.maximum(1e-6, edge1 - edge0), 0.0, 1.0)
        return t * t * (3.0 - 2.0 * t)

    def periodic_fbm(u_grid, v_grid, seed: int, octaves=4, freq_u=4, freq_v=4):
        """Deterministic seamless periodic value noise on [0..1) x [0..1) using Fourier harmonics."""
        rng = np.random.default_rng(seed)
        acc = np.zeros_like(u_grid, dtype=np.float32)
        amp_sum = 0.0
        amp = 1.0
        for o in range(octaves):
            scale = 2 ** o
            fu = max(1, int(freq_u * scale))
            fv = max(1, int(freq_v * scale))
            layer = np.zeros_like(u_grid, dtype=np.float32)
            # Sum 6 random periodic directional waves per octave -> guaranteed tileable & smooth
            for _ in range(6):
                ku = int(rng.integers(-fu, fu + 1))
                kv = int(rng.integers(-fv, fv + 1))
                if ku == 0 and kv == 0:
                    ku = max(1, fu // 2)
                phase = float(rng.uniform(0.0, 2.0 * math.pi))
                layer += np.sin(2.0 * math.pi * (ku * u_grid + kv * v_grid) + phase).astype(np.float32)
            acc += (layer / 6.0) * amp
            amp_sum += amp
            amp *= 0.52
        val = acc / max(1e-6, amp_sum)
        # Normalize cleanly into [0..1]
        vmin = float(val.min())
        vmax = float(val.max())
        return (val - vmin) / max(1e-6, vmax - vmin)

    def save_rgba(filename: str, r, g, b, a):
        rgba = np.stack([
            np.clip(r, 0.0, 1.0),
            np.clip(g, 0.0, 1.0),
            np.clip(b, 0.0, 1.0),
            np.clip(a, 0.0, 1.0),
        ], axis=-1)
        out_path = os.path.join(TEX_OUT_DIR, filename)
        Image.fromarray((rgba * 255.0 + 0.5).astype(np.uint8), mode="RGBA").save(out_path)
        print(f"[AnimePunchVFX/Tex] Wrote {out_path} ({rgba.shape[1]}x{rgba.shape[0]})")

    # 1. T_AirDistortion_FlowNoise.png (512x512)
    # RG: seamless tangent-like refraction offset normal (centered 0.5), B: turbulence mask, A: soft plume alpha
    w, h = 512, 512
    u = np.linspace(0.0, 1.0, w, endpoint=False, dtype=np.float32)
    v = np.linspace(0.0, 1.0, h, endpoint=False, dtype=np.float32)
    U, V = np.meshgrid(u, v)
    height_field = periodic_fbm(U, V, seed=101, octaves=4, freq_u=3, freq_v=3)
    # Periodic central finite differences for clean refraction normal RG
    dh_du = np.roll(height_field, -1, axis=1) - np.roll(height_field, 1, axis=1)
    dh_dv = np.roll(height_field, -1, axis=0) - np.roll(height_field, 1, axis=0)
    grad_scale = 8.5
    nx = np.clip(0.5 + dh_du * grad_scale, 0.0, 1.0)
    ny = np.clip(0.5 + dh_dv * grad_scale, 0.0, 1.0)
    # Vertical wisp turbulence for rising thermal haze shimmer
    wisp = periodic_fbm(U, V, seed=202, octaves=3, freq_u=4, freq_v=2)
    wisp_mask = smoothstep(0.32, 0.78, wisp)
    save_rgba("T_AirDistortion_FlowNoise.png", nx, ny, height_field, wisp_mask)

    # 2. T_AirSwirl_BrushStreaks.png (1024x512)
    # Seamless-U longitudinal painted anime brush-stroke wind streaks with generous negative space (Plate 1 Type B)
    w, h = 1024, 512
    u = np.linspace(0.0, 1.0, w, endpoint=False, dtype=np.float32)
    v = np.linspace(0.0, 1.0, h, dtype=np.float32)
    U, V = np.meshgrid(u, v)

    # Slight vertical flow undulation so streaks curve organically instead of looking like ruler lines
    v_warp = V + 0.032 * np.sin(2.0 * math.pi * U * 2.0 + 0.7) + 0.016 * np.sin(2.0 * math.pi * U * 5.0 - 1.1)
    streaks_primary = np.zeros_like(U, dtype=np.float32)
    streaks_fine = np.zeros_like(U, dtype=np.float32)

    # Hand-designed staggered curved anime wind bands (v_center, half_width, u_center, u_half_len, weight, is_fine)
    bands = [
        (0.18, 0.022, 0.22, 0.28, 0.72, True),
        (0.27, 0.044, 0.56, 0.36, 0.95, False),
        (0.36, 0.018, 0.84, 0.26, 0.82, True),
        (0.47, 0.056, 0.34, 0.40, 1.00, False),
        (0.56, 0.024, 0.72, 0.32, 0.88, True),
        (0.66, 0.048, 0.14, 0.35, 0.92, False),
        (0.75, 0.020, 0.50, 0.29, 0.78, True),
        (0.84, 0.030, 0.86, 0.25, 0.65, False),
    ]
    fine_grain = periodic_fbm(U, V, seed=303, octaves=3, freq_u=3, freq_v=14)
    for vc, vw, uc, ulen, wt, is_fine in bands:
        # Periodic angular distance along U
        du = np.abs(((U - uc + 0.5) % 1.0) - 0.5)
        u_env = 1.0 - smoothstep(ulen * 0.25, ulen, du)
        # Taper brush width smoothly toward both ends so streaks terminate in razor anime tips!
        local_vw = vw * (0.28 + 0.72 * np.power(np.maximum(0.0, u_env), 0.75))
        dv = np.abs(v_warp - vc)
        profile = 1.0 - smoothstep(local_vw * 0.32, local_vw, dv)
        # Paint bristle break-up along length
        bristle = 0.72 + 0.28 * smoothstep(0.28, 0.72, fine_grain)
        contrib = profile * u_env * bristle * wt
        if is_fine:
            streaks_fine = np.maximum(streaks_fine, contrib)
        else:
            streaks_primary = np.maximum(streaks_primary, contrib)

    # Vertical envelope killing top/bottom seam edges cleanly
    v_fade = smoothstep(0.02, 0.16, V) * (1.0 - smoothstep(0.84, 0.98, V))
    primary_out = np.clip((streaks_primary + streaks_fine * 0.65) * v_fade, 0.0, 1.0)
    fine_out = np.clip(streaks_fine * v_fade, 0.0, 1.0)
    erode_var = periodic_fbm(U, V, seed=404, octaves=3, freq_u=4, freq_v=6)
    save_rgba("T_AirSwirl_BrushStreaks.png", primary_out, fine_out, erode_var, v_fade)

    # 3. T_RadialRing_AsymBrush.png (1024x1024)
    # Plate 2 [D]-[E] Asymmetric calligraphy brush ring:
    # Thick leading arc -> tapered ink gap (NOT a uniform torus!) + breakup field in G for hair-thin erosion!
    size = 1024
    lin = np.linspace(-1.0, 1.0, size, dtype=np.float32)
    X, Y = np.meshgrid(lin, lin)
    R = np.sqrt(X * X + Y * Y)
    Theta = np.arctan2(Y, X)  # [-pi, pi]
    Theta01 = (Theta + math.pi) / (2.0 * math.pi)  # [0, 1)

    # Subtle hand-drawn organic radial wobble so ring looks illustrated, not CAD-stamped
    r_wobble = 0.016 * np.sin(Theta * 2.0 + 0.4) + 0.009 * np.cos(Theta * 3.0 - 0.8) + 0.005 * np.sin(Theta * 5.0 + 1.3)
    r_center = 0.77 + r_wobble

    # Asymmetric calligraphy width: bold ~0.105 on leading half, tapering down to thin crescent + 2 sharp ink gaps!
    thick_wave = 0.5 + 0.5 * np.cos(Theta - 0.35)
    # Intentional calligraphy gap around theta ~ -2.65 rad and micro-nick around theta ~ +1.85 rad
    def angular_dist(a, b):
        return np.abs(((a - b + math.pi) % (2.0 * math.pi)) - math.pi)

    gap_main = smoothstep(0.14, 0.48, angular_dist(Theta, -2.55))
    gap_nick = 0.42 + 0.58 * smoothstep(0.06, 0.22, angular_dist(Theta, 1.75))
    half_width = (0.018 + 0.088 * np.power(thick_wave, 1.15)) * gap_main * gap_nick

    # Distance from ring centerline normalized by local half_width (0 at spine, 1 at edge)
    dr = np.abs(R - r_center)
    norm_d = dr / np.maximum(0.004, half_width)
    # Smooth field: 1.0 at spine -> 0.5 at exact ring silhouette -> 0.0 outside (clean SDF-like band!)
    ring_sdf = np.clip(1.0 - 0.5 * norm_d, 0.0, 1.0) * smoothstep(0.06, 0.24, gap_main)

    # Secondary razor-thin inner echo arc (like Plate 2 14.85s multi-band shock ring)
    r_inner = 0.61 - 0.012 * np.cos(Theta * 2.0)
    inner_gap = smoothstep(0.45, 0.95, angular_dist(Theta, 0.90)) * smoothstep(0.30, 0.70, angular_dist(Theta, -1.95))
    inner_hw = (0.009 + 0.022 * np.power(0.5 + 0.5 * np.cos(Theta + 2.3), 1.3)) * inner_gap
    inner_sdf = np.clip(1.0 - 0.5 * (np.abs(R - r_inner) / np.maximum(0.004, inner_hw)), 0.0, 1.0) * smoothstep(0.08, 0.25, inner_gap)

    # Angular calligraphy brush-filament breakup mask (G): causes erosion to leave crisp curved hair-thin ink arcs!
    brush_break = (
        0.52 * (0.5 + 0.5 * np.cos(Theta - 0.35))
        + 0.26 * (0.5 + 0.5 * np.sin(Theta * 3.0 + 0.9))
        + 0.22 * (0.5 + 0.5 * np.cos(Theta * 7.0 - 0.5))
    )
    # Radial core bias so outer/inner edges erode cleanly toward razor filament
    erode_field = np.clip(brush_break * 0.65 + ring_sdf * 0.35, 0.0, 1.0)
    outer_kill = 1.0 - smoothstep(0.94, 0.99, R)
    save_rgba("T_RadialRing_AsymBrush.png", ring_sdf * outer_kill, erode_field * outer_kill, inner_sdf * outer_kill, np.maximum(ring_sdf, inner_sdf) * outer_kill)

    # 4. T_PierceNeedle_Mask.png (512x512)
    # Velocity-aligned stretched anime pierce needle / radial pressure spike (U=0 leading head -> U=1 tail)
    size = 512
    u = np.linspace(0.0, 1.0, size, dtype=np.float32)
    v = np.linspace(-1.0, 1.0, size, dtype=np.float32)
    U, V = np.meshgrid(u, v)
    # Sharp diamond-spear profile: pin-point front tip at U=0.02, widest crisp shoulder at U=0.14, razor taper to U=0.98
    front_ramp = smoothstep(0.015, 0.13, U)
    tail_taper = np.power(np.clip(1.0 - np.maximum(0.0, U - 0.11) / 0.87, 0.0, 1.0), 1.55)
    hw = (0.008 + 0.26 * front_ramp * tail_taper) * (1.0 - smoothstep(0.94, 0.99, U))
    dv = np.abs(V)
    # Core spine (R), outer ink contour zone (G), clean alpha (A)
    core_mask = 1.0 - smoothstep(np.maximum(0.004, hw * 0.52), np.maximum(0.010, hw * 0.68), dv)
    ink_outer = 1.0 - smoothstep(np.maximum(0.008, hw * 0.88), np.maximum(0.016, hw * 1.06), dv)
    len_fade = smoothstep(0.01, 0.08, U) * (1.0 - smoothstep(0.90, 0.99, U))
    save_rgba("T_PierceNeedle_Mask.png", core_mask * len_fade, ink_outer * len_fade, (1.0 - U) * ink_outer, ink_outer * len_fade)

    # 5. T_GroundWake_CelSweep.png (1024x512)
    # Plate 2 [C] & Plate 3 1.64s-2.50s: Crisp pure-white cel floor wind wake with dramatic swept jagged teeth!
    # U=0 -> leading foot sweep (front), U=1 -> jagged wind-torn trailing tail
    # V=0..1 -> lateral width across floor
    w, h = 1024, 512
    u = np.linspace(0.0, 1.0, w, dtype=np.float32)
    v = np.linspace(-1.0, 1.0, h, dtype=np.float32)
    U, V = np.meshgrid(u, v)

    # Curved lateral spine sweeping gracefully like an anime ground-skid wake
    spine_v = 0.14 * np.sin(U * math.pi * 1.15 - 0.35) + 0.08 * (U ** 1.6)
    # Leading nose rounds cleanly at U=0.04, swells to wide dramatic floor arc around U=0.45..0.75
    nose_env = smoothstep(0.02, 0.16, U)
    body_half_w = (0.14 + 0.56 * np.power(np.clip(U, 0.0, 1.0), 0.62)) * nose_env

    # Dramatic swept-back anime wind-torn cutout teeth biting inward from the trailing tail (U > 0.50)
    # Creates 3 unmistakable curved jagged white tongues trailing behind the dashing feet!
    rel_v = V - spine_v
    # Left tooth, center main sweep, right sharp horn (keeps every tongue cleanly attached with zero floating slivers)
    tooth_cut_1 = np.exp(-((rel_v + 0.24) ** 2) / 0.015) * 0.34
    tooth_cut_2 = np.exp(-((rel_v - 0.14) ** 2) / 0.012) * 0.42
    tooth_cut_3 = np.exp(-((rel_v - 0.42) ** 2) / 0.010) * 0.24
    tail_boundary = 0.94 - tooth_cut_1 - tooth_cut_2 - tooth_cut_3

    # Lateral edge crispness + subtle side wind flicks
    side_flick = 0.05 * np.sin(U * 14.0 + np.sign(rel_v) * 1.2) * smoothstep(0.25, 0.80, U)
    d_lat = (np.abs(rel_v) - (body_half_w + side_flick)) / 0.12
    d_front = (0.045 - U) / 0.06
    d_tail = (U - tail_boundary) / 0.08

    # Smooth union/intersection signed distance (negative inside silhouette, positive outside)
    signed_d = np.maximum(np.maximum(d_lat, d_front), d_tail)
    # Map signed_d into [0..1] SDF centered at 0.5 so shader can draw exact fwidth()-based black ink outline!
    sdf_01 = np.clip(0.5 - signed_d * 0.42, 0.0, 1.0)
    # Keep safe border margin inside [0..1] UV so clamp never bleeds an outline to quad edge
    border_kill = smoothstep(0.01, 0.04, U) * (1.0 - smoothstep(0.96, 0.99, U)) * (1.0 - smoothstep(0.88, 0.97, np.abs(V)))
    sdf_01 = sdf_01 * border_kill

    # Tail-to-tip dissolve field (G): 0 at rear tail -> 1 at front tip, perturbed by swept wind streaks
    wind_noise = periodic_fbm(U, (V + 1.0) * 0.5, seed=505, octaves=3, freq_u=3, freq_v=5)
    dissolve_grad = np.clip((1.0 - U) * 0.80 + wind_noise * 0.28, 0.0, 1.0)
    save_rgba("T_GroundWake_CelSweep.png", sdf_01, dissolve_grad, wind_noise, smoothstep(0.46, 0.54, sdf_01))


if __name__ == "__main__":
    try:
        import bpy  # noqa: F401
        in_blender = True
    except ImportError:
        in_blender = False

    if in_blender:
        run_blender_mesh_export()
    else:
        run_python_texture_authoring()
