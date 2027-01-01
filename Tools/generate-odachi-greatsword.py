r"""
Procedurally generates a dedicated, game-optimized stylized 2H Odachi Greatsword
(`OdachiGreatsword.fbx`) sized specifically for `CombatDummy_XBot` (1.95 m) and sweeping
two-handed spinning cleave movesets.

Design & Optimizations for Pixel_Pass / Ethereal Star (Unity 6 URP Stylized/World Toon Lit):
  - Single watertight mesh, 0 n-gons, 0 non-manifold edges, ~500-750 triangles total
  - Bold stylized silhouette readable at 45.71 deg orthographic gameplay zoom:
      * Total length: 1.96 m (z = -0.44 .. +1.52 m), matched to 1.95 m humanoid fighters
      * Graceful single-edged sori curvature along +X spine, razor cutting edge along -X
      * Broad stylized blade (7.2-8.2 cm width) with crisp shinogi ridge, recessed bo-hi fuller,
        gleaming wavy hamon temper line, and dramatic swept kissaki tip
      * Antique-brass habaki blade collar + dark-iron lobed mokko war-tsuba crossguard
      * Long 2H diamond-wrapped tsuka handle (47 cm: z = -0.38 .. +0.09 m) with primary right
        hand grip centered at (0, 0, 0) and SecondaryGrip pommel socket at Y = -0.220 m
  - Single 512x512 hand-crafted stylized albedo texture

Outputs:
  - Assets/Weapons/Models/OdachiGreatsword.fbx
  - Assets/Weapons/Textures/OdachiGreatsword_Albedo.png
  - Optional studio inspection render when --render-preview <path> is passed

Run from repo root:
  "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" --background --python Tools/generate-odachi-greatsword.py
"""

import math
import os
import sys
import bpy
import bmesh
import mathutils

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT_FBX = os.path.join(REPO_ROOT, "Assets", "Weapons", "Models", "OdachiGreatsword.fbx")
OUT_TEX = os.path.join(REPO_ROOT, "Assets", "Weapons", "Textures", "OdachiGreatsword_Albedo.png")


def hash21(x, y):
    n = math.sin(x * 127.1 + y * 311.7) * 43758.5453123
    return n - math.floor(n)


def value_noise(x, y):
    ix, iy = math.floor(x), math.floor(y)
    fx, fy = x - ix, y - iy
    ux = fx * fx * (3.0 - 2.0 * fx)
    uy = fy * fy * (3.0 - 2.0 * fy)
    a = hash21(ix, iy)
    b = hash21(ix + 1, iy)
    c = hash21(ix, iy + 1)
    d = hash21(ix + 1, iy + 1)
    return (a * (1.0 - ux) + b * ux) * (1.0 - uy) + (c * (1.0 - ux) + d * ux) * uy


def clamp01(v):
    return 0.0 if v < 0.0 else (1.0 if v > 1.0 else v)


def lerp(a, b, t):
    return a + (b - a) * t


def generate_stylized_texture(out_path, size=512):
    """
    Generates a crisp 512x512 stylized atlas with 4 clean UV regions:
      - Left half  (u in [0.00..0.50], v in [0.00..1.00]):
          Forged smoky gunmetal odachi blade, recessed dark bo-hi fuller, crisp shinogi highlight,
          and bright silver-ice cutting bevel with stylized wavy hamon temper line
      - Top-right  (u in [0.50..1.00], v in [0.55..1.00]):
          Blackened war-iron mokko tsuba crossguard with warm tarnished-gold rim & radial flutes
      - Mid-right  (u in [0.50..1.00], v in [0.20..0.55]):
          Deep crimson-charcoal diamond-laced tsuka-ito grip wrap over pale ivory rayskin diamonds
      - Bot-right  (u in [0.50..1.00], v in [0.00..0.20]):
          Brushed antique-gold habaki collar (u in 0.50..0.75) & blackened iron/gold kashira pommel (0.75..1.00)
    """
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    img = bpy.data.images.new("OdachiGreatsword_Albedo", width=size, height=size, alpha=False)
    pixels = [0.0] * (size * size * 4)

    for py in range(size):
        v = (py + 0.5) / size
        for px in range(size):
            u = (px + 0.5) / size

            n_fine = value_noise(u * 68.0, v * 68.0)
            n_streak = value_noise(u * 12.0, v * 128.0)
            n_coarse = value_noise(u * 9.0, v * 12.0)

            if u < 0.50:
                # === REGION 1: ODACHI BLADE ===
                # u_loc: 0.0 = razor cutting edge (-X), 1.0 = flat back spine (+X)
                # v:     0.0 = habaki base, 1.0 = kissaki tip
                u_loc = u / 0.50

                # Deep smoky folded steel flat body (ji)
                base_val = 0.23 + n_streak * 0.055 + n_coarse * 0.045 + v * 0.06
                r, g, b = base_val * 0.92, base_val * 0.96, base_val * 1.07

                # Stylized wavy notare/gunome hamon temper line separating razor edge from dark spine steel
                hamon_wave = (
                    0.34
                    + 0.055 * math.sin(v * 34.0 + 0.4)
                    + 0.025 * math.sin(v * 73.0)
                    + 0.015 * math.cos(v * 118.0)
                )
                # At kissaki tip (v > 0.85), sweep the bright temper line cleanly up around the point
                if v > 0.84:
                    tip_k = clamp01((v - 0.84) / 0.16)
                    hamon_wave = lerp(hamon_wave, 0.52, tip_k * tip_k)

                if u_loc < hamon_wave:
                    edge_t = 1.0 - (u_loc / max(0.05, hamon_wave))
                    # Gleaming pale silver-blue cutting edge that reads boldly under 45.71 deg ortho!
                    bevel_val = lerp(0.66, 0.91, edge_t ** 0.75) + n_streak * 0.035
                    r, g, b = bevel_val * 0.95, bevel_val * 0.99, bevel_val * 1.04

                # Crisp frosty white-silver hamon boundary mist (nioi-guchi)
                d_hamon = abs(u_loc - hamon_wave)
                if d_hamon < 0.028:
                    hk = (1.0 - d_hamon / 0.028) ** 1.4
                    r = lerp(r, 0.94, hk * 0.72)
                    g = lerp(g, 0.96, hk * 0.72)
                    b = lerp(b, 1.00, hk * 0.72)

                # Shinogi ridge highlight at u_loc ~ 0.60
                d_shinogi = abs(u_loc - 0.60)
                if d_shinogi < 0.020:
                    sk = 1.0 - d_shinogi / 0.020
                    r = lerp(r, 0.76, sk * 0.55)
                    g = lerp(g, 0.80, sk * 0.55)
                    b = lerp(b, 0.88, sk * 0.55)

                # Deep recessed bo-hi blood groove along spine (u_loc in [0.68..0.86], v in [0.04..0.82])
                if 0.67 <= u_loc <= 0.87 and 0.035 <= v <= 0.83:
                    groove_c = 1.0 - abs((u_loc - 0.77) / 0.10)
                    end_fade = clamp01((v - 0.035) / 0.03) * clamp01((0.83 - v) / 0.05)
                    dark = 0.42 * groove_c * end_fade
                    r *= (1.0 - dark)
                    g *= (1.0 - dark)
                    b *= (1.0 - dark * 0.90)

                # Crisp spine rim chamfer highlight (u_loc > 0.90)
                if u_loc > 0.90:
                    rim_t = (u_loc - 0.90) / 0.10
                    r = lerp(r, 0.66, rim_t * 0.68)
                    g = lerp(g, 0.70, rim_t * 0.68)
                    b = lerp(b, 0.78, rim_t * 0.68)

                # Grounding AO right above habaki collar
                if v < 0.035:
                    ao = lerp(0.45, 1.0, v / 0.035)
                    r *= ao
                    g *= ao
                    b *= ao

            elif v >= 0.55:
                # === REGION 2: BLACKENED IRON WAR-TSUBA WITH TARNISHED GOLD RIM ===
                u_loc = (u - 0.50) / 0.50
                v_loc = (v - 0.55) / 0.45
                dx = (u_loc - 0.5) * 2.0
                dy = (v_loc - 0.5) * 2.0
                rad = math.hypot(dx, dy)
                ang = math.atan2(dy, dx)

                iron = 0.17 + n_fine * 0.05 + n_coarse * 0.04 + 0.025 * math.sin(ang * 8.0)
                r, g, b = iron * 0.96, iron * 0.97, iron * 1.05

                # Inner engraved ring + outer warm tarnished-gold rim inlay
                if 0.78 <= rad <= 0.94:
                    rim_k = 1.0 - abs((rad - 0.86) / 0.08)
                    r = lerp(r, 0.76 + n_fine * 0.06, rim_k * 0.88)
                    g = lerp(g, 0.58 + n_fine * 0.05, rim_k * 0.88)
                    b = lerp(b, 0.25 + n_fine * 0.03, rim_k * 0.88)
                elif 0.42 <= rad <= 0.52:
                    r, g, b = 0.11, 0.12, 0.15
                elif 0.52 < rad <= 0.57:
                    r, g, b = 0.62, 0.48, 0.24

            elif v >= 0.20:
                # === REGION 3: DIAMOND-LACED TSUKA-ITO GRIP WRAP OVER IVORY RAYSKIN ===
                u_loc = (u - 0.50) / 0.50
                v_loc = (v - 0.20) / 0.35

                # Classic katana/odachi criss-cross diamond cord lattice (12 tight diamonds along long 2H hilt!)
                freq_u = 2.0
                freq_v = 11.0
                pu = (u_loc * freq_u) % 1.0
                pv = (v_loc * freq_v) % 1.0
                du = abs(pu - 0.5) * 2.0
                dv = abs(pv - 0.5) * 2.0
                dia = du + dv  # 0 at diamond center (rayskin), >= 0.58 on silk cord wrap

                if dia < 0.52:
                    # Pale warm aged ivory rayskin (samegawa) with subtle pebbled nodules
                    pebble = 0.5 + 0.5 * math.sin(u_loc * 95.0) * math.sin(v_loc * 190.0)
                    ao_edge = clamp01((0.52 - dia) / 0.14)
                    iv = (0.64 + 0.12 * pebble + (n_fine - 0.5) * 0.06) * (0.48 + 0.52 * ao_edge)
                    r, g, b = iv * 1.02, iv * 0.96, iv * 0.84
                else:
                    # Deep dark-crimson/charcoal braided silk cord (tsuka-ito)
                    cord_ridge = math.sin(clamp01((dia - 0.52) / 0.65) * math.pi)
                    weave = 0.5 + 0.5 * math.sin((u_loc * 42.0 + v_loc * 160.0))
                    grain = (n_fine - 0.5) * 0.05 + (weave - 0.5) * 0.04
                    r = clamp01(0.24 + 0.12 * cord_ridge + grain)
                    g = clamp01(0.06 + 0.035 * cord_ridge + grain * 0.4)
                    b = clamp01(0.07 + 0.040 * cord_ridge + grain * 0.45)

            else:
                # === REGION 4: HABAKI GOLD COLLAR (left) & BLACKENED IRON/GOLD POMMEL (right) ===
                v_loc = v / 0.20
                if u < 0.75:
                    # Brushed antique-gold/brass habaki blade collar
                    br = 0.74 + n_streak * 0.09 + n_coarse * 0.06
                    r, g, b = br * 1.02, br * 0.79, br * 0.34
                    if v_loc < 0.14 or v_loc > 0.86:
                        r *= 0.65
                        g *= 0.62
                        b *= 0.58
                else:
                    # Blackened iron fuchi/kashira pommel cap with twin gold trim bands
                    iron = 0.20 + n_fine * 0.05 + n_coarse * 0.04
                    r, g, b = iron * 0.95, iron * 0.97, iron * 1.05
                    if abs(v_loc - 0.22) < 0.08 or abs(v_loc - 0.78) < 0.08:
                        r, g, b = 0.76, 0.58, 0.26

            idx = (py * size + px) * 4
            pixels[idx] = clamp01(r)
            pixels[idx + 1] = clamp01(g)
            pixels[idx + 2] = clamp01(b)
            pixels[idx + 3] = 1.0

    img.pixels.foreach_set(pixels)
    img.filepath_raw = out_path
    img.file_format = "PNG"
    img.save()
    print(f"  Generated stylized texture: {out_path} ({size}x{size})")
    return img


def add_lofted_ring_part(bm, uv_layer, rings, uv_box, cap_bottom=True, cap_top=True, close_u=True):
    """Creates a clean all-quad/tri watertight lofted volume from ordered cross-section rings."""
    u0, v0, u1, v1 = uv_box
    n_rings = len(rings)
    n_seg = len(rings[0])
    v_rings = [[bm.verts.new(p) for p in ring] for ring in rings]

    faces = []
    for ri in range(n_rings - 1):
        ra = v_rings[ri]
        rb = v_rings[ri + 1]
        va = lerp(v0, v1, ri / max(1, n_rings - 1))
        vb = lerp(v0, v1, (ri + 1) / max(1, n_rings - 1))
        seg_count = n_seg if close_u else (n_seg - 1)
        for si in range(seg_count):
            sn = (si + 1) % n_seg
            ua = lerp(u0, u1, si / max(1, seg_count))
            ub = lerp(u0, u1, (si + 1) / max(1, seg_count))
            try:
                f = bm.faces.new((ra[si], ra[sn], rb[sn], rb[si]))
                f.loops[0][uv_layer].uv = (ua, va)
                f.loops[1][uv_layer].uv = (ub, va)
                f.loops[2][uv_layer].uv = (ub, vb)
                f.loops[3][uv_layer].uv = (ua, vb)
                faces.append(f)
            except ValueError:
                pass

    if cap_bottom and n_seg >= 3:
        r0 = v_rings[0]
        c_pos = sum((v.co for v in r0), mathutils.Vector()) / len(r0)
        cv = bm.verts.new(c_pos)
        cu = (u0 + u1) * 0.5
        for si in range(n_seg):
            sn = (si + 1) % n_seg
            f = bm.faces.new((cv, r0[sn], r0[si]))
            f.loops[0][uv_layer].uv = (cu, v0)
            f.loops[1][uv_layer].uv = (lerp(u0, u1, (si + 1) / n_seg), v0)
            f.loops[2][uv_layer].uv = (lerp(u0, u1, si / n_seg), v0)
            faces.append(f)

    if cap_top and n_seg >= 3:
        rt = v_rings[-1]
        c_pos = sum((v.co for v in rt), mathutils.Vector()) / len(rt)
        cv = bm.verts.new(c_pos)
        cu = (u0 + u1) * 0.5
        for si in range(n_seg):
            sn = (si + 1) % n_seg
            f = bm.faces.new((cv, rt[si], rt[sn]))
            f.loops[0][uv_layer].uv = (cu, v1)
            f.loops[1][uv_layer].uv = (lerp(u0, u1, si / n_seg), v1)
            f.loops[2][uv_layer].uv = (lerp(u0, u1, (si + 1) / n_seg), v1)
            faces.append(f)

    return faces


def oval_ring(cx, z, rx, ry, segs=8):
    pts = []
    for i in range(segs):
        a = (i / segs) * math.tau
        pts.append((cx + math.cos(a) * rx, math.sin(a) * ry, z))
    return pts


def build_odachi_blade(bm, uv_layer):
    """
    Gracefully curved, broad stylized Odachi Greatblade:
      - Spans z = +0.165 m (embedded in habaki) to z = +1.520 m (swept kissaki point) -> 1.355 m blade!
      - Smooth parabolic sori curvature curving toward spine (+X), cutting edge along -X
      - Crisp 5-vertex shinogi-zukuri cross-section (razor edge -> shinogi ridge -> flat spine)
        giving dramatic cel-shaded bevel separation with zero wasted edge loops!
    """
    # Stations: (z, sori_x_offset, width_edge_side, width_spine_side, shinogi_frac, t_shinogi, t_spine, v_uv)
    # 15 smooth stations along the 1.355 m blade (~9 cm spacing) so curved vertex smear
    # produces silky, jagged anime smear ridges all along the blade with zero polygon chunkiness!
    raw_stations = [
        (0.165, 0.000, 0.040, 0.034, 0.24, 0.0096, 0.0084, 0.00),  # Base seated in habaki
        (0.420, 0.005, 0.041, 0.034, 0.24, 0.0092, 0.0080, 0.19),
        (0.700, 0.017, 0.043, 0.035, 0.25, 0.0088, 0.0076, 0.40),  # Mid-blade subtle authoritative swell
        (0.980, 0.036, 0.045, 0.035, 0.26, 0.0084, 0.0070, 0.61),
        (1.230, 0.058, 0.046, 0.035, 0.28, 0.0078, 0.0064, 0.80),  # Yokote / kissaki shoulder (broadest read!)
        (1.380, 0.072, 0.030, 0.033, 0.34, 0.0062, 0.0050, 0.91),  # Sweeping curved kissaki bevel
    ]
    stations = []
    for i in range(len(raw_stations) - 1):
        a = raw_stations[i]
        b = raw_stations[i + 1]
        subdivs = 3 if i < 4 else 2
        for s in range(subdivs):
            t = s / float(subdivs)
            stations.append(tuple(lerp(av, bv, t) for av, bv in zip(a, b)))
    stations.append(raw_stations[-1])

    # 5-vertex sharp blade cross-section:
    #  0: razor cutting edge (-X, 0)         -> u = 0.00
    #  1: front shinogi ridge (x_sh, +t_sh)  -> u = 0.28
    #  2: front spine corner (x_sp, +t_sp)   -> u = 0.485
    #  3: back spine corner (x_sp, -t_sp)    -> u = 0.485
    #  4: back shinogi ridge (x_sh, -t_sh)   -> u = 0.28
    u_map = [0.00, 0.28, 0.485, 0.485, 0.28]

    rings = []
    vs = []
    for z, cx, w_e, w_s, sh_f, t_sh, t_sp, v_uv in stations:
        x_e = cx - w_e
        x_s = cx + w_s
        x_sh = lerp(x_e, x_s, 0.58)
        ring = [
            bm.verts.new((x_e,  0.0,   z)),
            bm.verts.new((x_sh, +t_sh, z)),
            bm.verts.new((x_s,  +t_sp, z)),
            bm.verts.new((x_s,  -t_sp, z)),
            bm.verts.new((x_sh, -t_sh, z)),
        ]
        rings.append(ring)
        vs.append(v_uv)

    for ri in range(len(rings) - 1):
        ra, rb = rings[ri], rings[ri + 1]
        va, vb = vs[ri], vs[ri + 1]
        for si in range(5):
            sn = (si + 1) % 5
            f = bm.faces.new((ra[si], ra[sn], rb[sn], rb[si]))
            ua = 0.465 if si == 2 else u_map[si]
            ub = 0.495 if si == 2 else u_map[sn]
            f.loops[0][uv_layer].uv = (ua, va)
            f.loops[1][uv_layer].uv = (ub, va)
            f.loops[2][uv_layer].uv = (ub, vb)
            f.loops[3][uv_layer].uv = (ua, vb)

    # Cap base inside habaki cleanly (3 tris, 0 n-gons)
    r0 = rings[0]
    for a, b, c in ((r0[0], r0[4], r0[1]), (r0[1], r0[4], r0[2]), (r0[2], r0[4], r0[3])):
        f = bm.faces.new((a, b, c))
        for lp in f.loops:
            lp[uv_layer].uv = (0.25, 0.01)

    # Swept lethal kissaki tip converging onto curved spine at (+0.092, 0.0, 1.520)
    tip_v = bm.verts.new((0.092, 0.0, 1.520))
    rt = rings[-1]
    vt = vs[-1]
    for si in range(5):
        sn = (si + 1) % 5
        f = bm.faces.new((rt[si], rt[sn], tip_v))
        ua = 0.465 if si == 2 else u_map[si]
        ub = 0.495 if si == 2 else u_map[sn]
        f.loops[0][uv_layer].uv = (ua, vt)
        f.loops[1][uv_layer].uv = (ub, vt)
        f.loops[2][uv_layer].uv = ((ua + ub) * 0.5, 0.995)


def build_habaki_and_tsuba(bm, uv_layer):
    """
    Brushed antique-brass habaki blade collar + bold 12-sided beveled mokko war-tsuba disc.
    """
    # 1. Brushed antique-gold habaki collar gripping the blade base (z = 0.132 .. 0.215)
    hab_rings = [
        [(-0.044, 0.0, 0.132), (0.004, +0.0155, 0.132), (+0.039, +0.0135, 0.132), (+0.039, -0.0135, 0.132), (0.004, -0.0155, 0.132)],
        [(-0.043, 0.0, 0.175), (0.004, +0.0145, 0.175), (+0.038, +0.0125, 0.175), (+0.038, -0.0125, 0.175), (0.004, -0.0145, 0.175)],
        [(-0.041, 0.0, 0.215), (0.004, +0.0115, 0.215), (+0.036, +0.0102, 0.215), (+0.036, -0.0102, 0.215), (0.004, -0.0115, 0.215)],
    ]
    add_lofted_ring_part(bm, uv_layer, hab_rings, (0.52, 0.02, 0.73, 0.18), cap_bottom=True, cap_top=True)

    # 2. Bold 12-sided lobed war-tsuba disc (z = 0.104 .. 0.138, width 15.6 cm x 11.2 cm!)
    def tsuba_ring(z_val, scale_xy):
        pts = []
        segs = 12
        for i in range(segs):
            a = (i / segs) * math.tau
            # Subtle 4-lobe mokko silhouette modulation
            lobe = 1.0 + 0.08 * math.cos(a * 4.0)
            rx = 0.078 * scale_xy * lobe
            ry = 0.056 * scale_xy * lobe
            pts.append((math.cos(a) * rx, math.sin(a) * ry, z_val))
        return pts

    tsuba_rings = [
        tsuba_ring(0.104, 0.86),
        tsuba_ring(0.112, 1.00),
        tsuba_ring(0.130, 1.00),
        tsuba_ring(0.138, 0.86),
    ]
    t_faces = add_lofted_ring_part(bm, uv_layer, tsuba_rings, (0.52, 0.57, 0.98, 0.98), cap_bottom=True, cap_top=True)
    # Planar XY projection on top/bottom tsuba faces so circular gold rim inlays align concentrically!
    for f in t_faces:
        for lp in f.loops:
            co = lp.vert.co
            uu = clamp01(co.x / 0.168 + 0.5)
            vv = clamp01(co.y / 0.124 + 0.5)
            lp[uv_layer].uv = (lerp(0.51, 0.99, uu), lerp(0.56, 0.99, vv))


def build_2h_tsuka_and_kashira(bm, uv_layer):
    """
    Long, athletic Two-Handed Odachi tsuka (hilt):
      - Right hand primary grip centered at Z = 0.000 m
      - Left hand SecondaryGrip at Z = -0.220 m
      - Slight ergonomic sori back-curve toward pommel so the whole sword flows as one unified S-arc!
      - Heavy blackened-iron & tarnished-gold fuchi collar and kashira pommel cap (z = -0.440 m)
    """
    # 1. Fuchi iron-and-gold collar right under the tsuba (z = 0.072 .. 0.108)
    fuchi_rings = [
        oval_ring(0.000, 0.072, 0.0245, 0.0175, 8),
        oval_ring(0.000, 0.090, 0.0265, 0.0190, 8),
        oval_ring(0.000, 0.108, 0.0285, 0.0205, 8),
    ]
    add_lofted_ring_part(bm, uv_layer, fuchi_rings, (0.77, 0.02, 0.98, 0.18), cap_bottom=True, cap_top=True)

    # 2. Long 2H diamond-wrapped tsuka grip (z = -0.375 .. +0.078, length = 45.3 cm!)
    # Slight graceful curve (+X) mirroring the blade's sori!
    grip_rings = [
        oval_ring(+0.018, -0.375, 0.0235, 0.0170, 8),  # Lower pommel swell
        oval_ring(+0.010, -0.250, 0.0210, 0.0155, 8),  # SecondaryGrip zone (-0.220)
        oval_ring(+0.003, -0.120, 0.0202, 0.0150, 8),  # Mid-handle hourglass waist
        oval_ring( 0.000,  0.000, 0.0215, 0.0158, 8),  # Primary right-hand palm center (0, 0, 0)
        oval_ring( 0.000, +0.078, 0.0240, 0.0172, 8),  # Seats cleanly into fuchi
    ]
    add_lofted_ring_part(bm, uv_layer, grip_rings, (0.52, 0.21, 0.98, 0.54), cap_bottom=True, cap_top=True)

    # 3. Heavy blackened-iron & gold-banded kashira pommel cap (z = -0.440 .. -0.370)
    kashira_rings = [
        oval_ring(+0.018, -0.370, 0.0250, 0.0180, 8),
        oval_ring(+0.021, -0.398, 0.0285, 0.0200, 8),
        oval_ring(+0.023, -0.425, 0.0240, 0.0170, 8),
        oval_ring(+0.024, -0.440, 0.0130, 0.0095, 8),
    ]
    add_lofted_ring_part(bm, uv_layer, kashira_rings, (0.77, 0.02, 0.98, 0.18), cap_bottom=True, cap_top=True)


def build_odachi_object(tex_img):
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    build_odachi_blade(bm, uv_layer)
    build_habaki_and_tsuba(bm, uv_layer)
    build_2h_tsuka_and_kashira(bm, uv_layer)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    tris = sum(1 for f in bm.faces if len(f.verts) == 3)
    quads = sum(1 for f in bm.faces if len(f.verts) == 4)
    ngons = sum(1 for f in bm.faces if len(f.verts) > 4)
    non_man = sum(1 for e in bm.edges if not e.is_manifold)
    tri_total = tris + quads * 2
    print(f"  Topology audit: verts={len(bm.verts)} faces={len(bm.faces)} (tris={tris}, quads={quads}, ngons={ngons}) total_tris={tri_total} non_manifold={non_man}")
    assert ngons == 0, f"Expected 0 n-gons, got {ngons}"
    assert non_man == 0, f"Expected 0 non-manifold edges, got {non_man}"

    mesh = bpy.data.meshes.new("OdachiGreatsword_Mesh")
    bm.to_mesh(mesh)
    bm.free()

    for poly in mesh.polygons:
        poly.use_smooth = False

    obj = bpy.data.objects.new("OdachiGreatsword", mesh)
    bpy.context.scene.collection.objects.link(obj)

    mat = bpy.data.materials.new("OdachiGreatsword_Mat")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex_node = nt.nodes.new("ShaderNodeTexImage")
    tex_node.image = tex_img
    nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Metallic"].default_value = 0.58
    bsdf.inputs["Roughness"].default_value = 0.38
    mesh.materials.append(mat)

    pts = [obj.matrix_world @ v.co for v in mesh.vertices]
    mn = [min(p[i] for p in pts) for i in range(3)]
    mx = [max(p[i] for p in pts) for i in range(3)]
    print(f"  Bounds (Blender): min={[round(x,4) for x in mn]} max={[round(x,4) for x in mx]} total_len={mx[2]-mn[2]:.4f} m")
    return obj


def export_fbx(obj):
    os.makedirs(os.path.dirname(OUT_FBX), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=OUT_FBX,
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
    print(f"  Exported FBX: {OUT_FBX} ({os.path.getsize(OUT_FBX)} bytes)")


def render_preview(obj, preview_path):
    col = bpy.context.scene.collection
    pts = [obj.matrix_world @ v.co for v in obj.data.vertices]
    z_mid = (min(p.z for p in pts) + max(p.z for p in pts)) * 0.5
    h = max(p.z for p in pts) - min(p.z for p in pts)

    c_front = obj
    c_front.location = (0.0, 0.0, -z_mid)
    c_side = obj.copy(); c_side.data = obj.data.copy(); col.objects.link(c_side)
    c_side.location = (-h * 0.28, 0.0, -z_mid)
    c_side.rotation_euler.z = math.radians(90)
    c_iso = obj.copy(); c_iso.data = obj.data.copy(); col.objects.link(c_iso)
    c_iso.location = (+h * 0.28, 0.0, -z_mid)
    c_iso.rotation_euler.z = math.radians(38)

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = h * 1.12
    cam = bpy.data.objects.new("Cam", cam_d)
    col.objects.link(cam)
    cam.location = (0.0, -h * 2.4, 0.0)
    cam.rotation_euler = (math.pi / 2, 0.0, 0.0)
    bpy.context.scene.camera = cam

    w = bpy.data.worlds.new("W")
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.14, 0.16, 0.20, 1.0)
    bpy.context.scene.world = w

    for name, loc, energy in (("Key", (h, -h * 1.5, h), 140 * h * h), ("Fill", (-h * 1.2, -h, -h * 0.2), 70 * h * h), ("Rim", (0.0, h * 1.4, h * 0.6), 90 * h * h)):
        ld = bpy.data.lights.new(name, type="AREA")
        ld.energy = max(20.0, energy)
        ld.size = h * 0.9
        lo = bpy.data.objects.new(name, ld)
        col.objects.link(lo)
        lo.location = loc
        lo.rotation_euler = (mathutils.Vector((0, 0, 0)) - lo.location).to_track_quat("-Z", "Y").to_euler()

    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x = 1100
    sc.render.resolution_y = 1200
    sc.render.filepath = preview_path
    bpy.ops.render.render(write_still=True)
    print(f"  Rendered preview: {preview_path}")


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    print("=== Generating Dedicated 2H OdachiGreatsword ===")
    tex_img = generate_stylized_texture(OUT_TEX, size=512)
    sword_obj = build_odachi_object(tex_img)
    export_fbx(sword_obj)

    if "--render-preview" in sys.argv:
        idx = sys.argv.index("--render-preview")
        if idx + 1 < len(sys.argv):
            render_preview(sword_obj, sys.argv[idx + 1])


if __name__ == "__main__":
    main()
