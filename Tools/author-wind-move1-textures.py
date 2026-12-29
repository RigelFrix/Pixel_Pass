"""
Authors high-contrast, crisp stylized anime VFX textures for Move 1 (Checkpoint A / Hit 1 Vertical Slice)
using supersampled vector-stroke & recursive fracture geometry (zero muddy FBM noise):

  1. Assets/VFX/WindMove1/Textures/T_WindSlash_Mask.png (1024x512 linear RGBA)
       R = Razor-sharp anime wind crescent silhouette with swept trailing brush teeth & needle tip
       G = Concentrated hot cutting-lip core spine (drives HDR Bloom highlight)
       B = Directional high-contrast erosion/sliver breakup mask (for Custom1.y dissolve)
       A = Soft volumetric outer wind halo
  2. Assets/VFX/WindMove1/Textures/T_WindStream_Tile.png (512x512 seamless linear RGBA)
       R = Crisp seamless scrolling wind filaments
       G = Fine secondary velocity slivers
       B = Sharp anisotropic dissolve grain
       A = Soft wind sheath gradient
  3. Assets/VFX/WindMove1/Textures/T_GroundCrack_Radial.png (1024x1024 linear RGBA)
       R = Razor-sharp jagged dark fracture chasm mask (recursive polyline crack tree + central impact shatter)
       G = Crushed stone bevel rim / scuffed dust edge flanking every crack branch
       B = Smooth per-branch radial reveal field (0 at center -> 1 at outer crack tips for directional unzip!)
       A = Clean circular coverage mask
  4. Assets/VFX/WindMove1/Textures/T_ImpactStar_Cross.png (512x512 linear RGBA)
       Crisp 4-point asymmetric anime impact star + micro shock ring for the strike origin flash

Run from repo root:
  python Tools/author-wind-move1-textures.py
"""

from pathlib import Path
import math
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.spatial import Voronoi


def smooth(a, b, x):
    t = np.clip((x - a) / np.maximum(b - a, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def author_wind_slash_mask(w: int = 1024, h: int = 512) -> np.ndarray:
    """
    Studio anime calligraphic crescent wind blade mask:
      u (x): 0.0 (swept needle tail) -> 1.0 (razor-sharp leading spear tip)
      v (y): 0.0 (inner wispy wake)  -> 1.0 (razor outer cutting edge)
    R = Crisp calligraphic blade & swept wind-brush silhouette (sharp needle ends, zero boxy cutoff)
    G = Blazing white-hot outer cutting lip + leading tip flash
    B = Anisotropic sliver dissolve map (tail & inner gaps erode first, outer cutting edge last!)
    A = Soft framing wind glow
    """
    rng = np.random.default_rng(7712)
    u = np.linspace(0.0, 1.0, w, dtype=np.float32)[None, :]
    v = np.linspace(1.0, 0.0, h, dtype=np.float32)[:, None]

    # Leading tip tapers sharply to a needle at u = 0.96, v = 0.92; trailing tail whips back into staggered needles!
    lead_cut = 1.0 - smooth(0.92, 0.985, u)
    outer_edge = 0.935 - 0.04 * ((1.0 - u) ** 2.2)

    # Calligraphic sickle core ribbon hugging the outer cutting edge (thickest around u = 0.62..0.82, razor thin at both tips)
    core_arch = np.maximum(0.0, np.sin(np.clip((u - 0.04) / 0.94, 0.0, 1.0) * math.pi)) ** 0.85
    core_w = 0.012 + 0.145 * core_arch * (0.55 + 0.65 * smooth(0.25, 0.82, u))
    core_center = outer_edge - core_w * 0.45
    core_dist = np.abs(v - core_center)
    sickle_core = (1.0 - smooth(core_w * 0.42, core_w * 0.54, core_dist)) * smooth(0.04, 0.18, u) * lead_cut

    # Crisp anime swept trailing brush ribbons (splaying inward & trailing back to staggered needle tips near u = 0.04..0.32!)
    ribbons = np.zeros((h, w), dtype=np.float32)
    ribbon_specs = [
        # (u_start, u_end, v_tail, v_head, thickness, bend, weight)
        (0.04, 0.95, 0.85, 0.915, 0.036,  0.012, 1.00),
        (0.08, 0.92, 0.72, 0.875, 0.030, -0.025, 0.92),
        (0.14, 0.89, 0.56, 0.835, 0.026, -0.045, 0.85),
        (0.06, 0.84, 0.64, 0.855, 0.016,  0.018, 0.78),
        (0.20, 0.86, 0.42, 0.790, 0.022, -0.055, 0.75),
        (0.12, 0.76, 0.49, 0.770, 0.013, -0.022, 0.68),
        (0.26, 0.82, 0.30, 0.740, 0.016, -0.060, 0.62),
        (0.32, 0.78, 0.21, 0.690, 0.012, -0.050, 0.52),
    ]
    for u0, u1, vt, vh, thick, bend, wt in ribbon_specs:
        t = np.clip((u - u0) / max(u1 - u0, 1e-4), 0.0, 1.0)
        in_span = (u >= u0) & (u <= u1)
        # Sharp needle taper at both ends of each ribbon
        taper = np.maximum(0.0, np.sin(t * math.pi)) ** 0.75
        curve_v = vt + (vh - vt) * (t ** 1.35) + bend * (4.0 * t * (1.0 - t))
        w_cur = thick * (0.08 + 0.92 * taper)
        d = np.abs(v - curve_v)
        # Hard-stepped crisp calligraphic ink edge!
        stroke = (1.0 - smooth(w_cur * 0.65, w_cur * 1.05, d)) * taper * wt * in_span.astype(np.float32)
        ribbons = np.maximum(ribbons, stroke)

    # Fine needle speed slivers trailing through the wind wake
    slivers = np.zeros((h, w), dtype=np.float32)
    for _ in range(44):
        u0 = float(rng.uniform(0.03, 0.48))
        u1 = float(rng.uniform(max(u0 + 0.20, 0.52), 0.94))
        vt = float(rng.uniform(0.18, 0.84))
        vh = float(rng.uniform(max(vt, 0.62), 0.92))
        thick = float(rng.uniform(0.0032, 0.0085))
        t = np.clip((u - u0) / max(u1 - u0, 1e-4), 0.0, 1.0)
        in_span = ((u >= u0) & (u <= u1)).astype(np.float32)
        taper = np.maximum(0.0, np.sin(t * math.pi)) ** 0.85
        curve_v = vt + (vh - vt) * (t ** 1.4)
        w_cur = thick * (0.15 + 0.85 * taper)
        s_val = (1.0 - smooth(w_cur * 0.55, w_cur * 1.10, np.abs(v - curve_v))) * taper * in_span
        slivers = np.maximum(slivers, s_val * float(rng.uniform(0.45, 0.95)))

    # Final razor blade silhouette: crisp sickle core + calligraphic swept ribbons + speed slivers
    blade_r = np.clip(np.maximum(sickle_core, np.maximum(ribbons, slivers * 0.88)) * lead_cut, 0.0, 1.0)

    # Channel G: Concentrated hot outer cutting lip + needle tip flare (drives HDR Bloom cleanly!)
    lip_dist = np.abs(v - (outer_edge - 0.022))
    lip_w = 0.008 + 0.028 * core_arch
    lip = (1.0 - smooth(lip_w * 0.40, lip_w * 1.15, lip_dist)) * smooth(0.12, 0.35, u) * lead_cut
    tip_flare = np.exp(-(((u - 0.88) / 0.11) ** 2)) * np.exp(-(((v - 0.90) / 0.085) ** 2)) * lead_cut
    core_g = np.clip(np.maximum(lip, tip_flare), 0.0, 1.0)

    # Channel B: High-contrast directional erosion threshold (outer cutting edge & leading tip stay alive longest!)
    erode_b = np.clip(
        blade_r * 0.45 + core_g * 0.42 + smooth(0.05, 0.92, u) * 0.25 + slivers * 0.22 - 0.14,
        0.0,
        1.0,
    )

    # Channel A: Soft volumetric air halo tightly hugging the razor sickle
    halo_a = np.clip(
        np.exp(-(((v - (outer_edge - 0.11)) / 0.20) ** 2)) * smooth(0.05, 0.35, u) * lead_cut * (0.35 + 0.65 * blade_r),
        0.0,
        1.0,
    )

    rgba = np.stack((blade_r, core_g, erode_b, halo_a), axis=2)
    return np.rint(np.clip(rgba, 0.0, 1.0) * 255.0).astype(np.uint8)


def author_wind_stream_tile(size: int = 512) -> np.ndarray:
    """Seamless 512x512 crisp anime wind filament tile."""
    rng = np.random.default_rng(4421)
    u = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)[None, :]
    v = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)[:, None]

    def wdist(a, b):
        d = np.abs(a - b)
        return np.minimum(d, 1.0 - d)

    prim = np.zeros((size, size), dtype=np.float32)
    fine = np.zeros((size, size), dtype=np.float32)

    for _ in range(22):
        cu = float(rng.uniform(0.0, 1.0))
        cv = float(rng.uniform(0.0, 1.0))
        hl = float(rng.uniform(0.18, 0.44))
        w = float(rng.uniform(0.008, 0.022))
        amp = float(rng.uniform(0.005, 0.016))
        ph = float(rng.uniform(0.0, 2.0 * math.pi))
        t = np.clip(1.0 - wdist(u, cu) / hl, 0.0, 1.0)
        prof = (t ** 1.3) * (3.0 - 2.0 * t)
        dv = wdist(v, (cv + amp * np.sin(2.0 * math.pi * u + ph)) % 1.0)
        prim += np.exp(-((dv / np.maximum(w * (0.25 + 0.75 * prof), 0.0015)) ** 2) * 2.4) * prof * 0.7

    for _ in range(64):
        cu = float(rng.uniform(0.0, 1.0))
        cv = float(rng.uniform(0.0, 1.0))
        hl = float(rng.uniform(0.10, 0.34))
        w = float(rng.uniform(0.0022, 0.0065))
        t = np.clip(1.0 - wdist(u, cu) / hl, 0.0, 1.0)
        prof = t ** 1.5
        dv = wdist(v, cv)
        fine += np.exp(-((dv / w) ** 2) * 2.6) * prof * 0.6

    prim = 1.0 - np.exp(-prim * 1.4)
    fine = 1.0 - np.exp(-fine * 1.3)
    erode = np.clip(prim * 0.65 + fine * 0.45, 0.0, 1.0)
    sheath = np.clip(prim * 0.55 + fine * 0.25 + 0.15, 0.0, 1.0)
    rgba = np.stack((prim, fine, erode, sheath), axis=2)
    return np.rint(np.clip(rgba, 0.0, 1.0) * 255.0).astype(np.uint8)


def author_radial_ground_crack(size: int = 1024) -> np.ndarray:
    """
    Renders a razor-sharp anime radial floor fracture mask at 2x supersampling (2048 -> 1024)
    using jagged polyline fracture trees, shattered central crater facets, and inner stress rings:
      R = Deep dark fracture chasm core (crisp stepped silhouette)
      G = Crushed stone bevel rim / matte scuffed dust halo
      B = Radial reveal map (0.0 center -> 1.0 outer tips) for snappy outward Decal unzip!
      A = Clean circular coverage mask
    """
    ss = size * 2
    cx = cy = ss * 0.5
    max_r = ss * 0.455
    rng = np.random.default_rng(9103)

    img_chasm = Image.new("L", (ss, ss), 0)
    img_rim = Image.new("L", (ss, ss), 0)
    draw_chasm = ImageDraw.Draw(img_chasm)
    draw_rim = ImageDraw.Draw(img_rim)

    def draw_tapered_jagged_crack(p0, angle, length, w_start, w_end, segments, depth):
        pts = [p0]
        cur = np.array(p0, dtype=np.float64)
        ang = angle
        step = length / max(1, segments)
        for s in range(1, segments + 1):
            frac = s / float(segments)
            # Crisp angular kinks like shattered concrete/stone (NOT wavy sine curves!)
            ang += float(rng.uniform(-0.34, 0.34)) * (0.65 + 0.55 * frac)
            # Gently bias back toward original radial axis so spokes don't tangle
            ang = ang * 0.78 + angle * 0.22
            cur = cur + np.array([math.cos(ang), math.sin(ang)]) * step * float(rng.uniform(0.82, 1.18))
            pts.append((float(cur[0]), float(cur[1])))

            # Spawn angular secondary/tertiary crack forks
            if depth < 2 and 1 <= s <= segments - 2 and float(rng.random()) < (0.58 if depth == 0 else 0.34):
                side = 1.0 if float(rng.random()) < 0.5 else -1.0
                branch_ang = ang + side * float(rng.uniform(0.42, 0.95))
                branch_len = length * float(rng.uniform(0.28, 0.54)) * (1.0 - 0.35 * frac)
                branch_w = max(2.2, (w_start * (1.0 - frac) + w_end * frac) * 0.68)
                draw_tapered_jagged_crack(
                    (float(cur[0]), float(cur[1])),
                    branch_ang,
                    branch_len,
                    branch_w,
                    max(1.2, w_end * 0.7),
                    max(3, segments - 2),
                    depth + 1,
                )

        # Render polygonal tapered crack segments with razor-sharp vertices
        for i in range(len(pts) - 1):
            a = np.array(pts[i], dtype=np.float64)
            b = np.array(pts[i + 1], dtype=np.float64)
            dvec = b - a
            dlen = np.linalg.norm(dvec)
            if dlen < 1e-3:
                continue
            perp = np.array([-dvec[1], dvec[0]]) / dlen
            t0 = i / float(len(pts) - 1)
            t1 = (i + 1) / float(len(pts) - 1)
            hw0 = (w_start * (1.0 - t0) + w_end * t0) * 0.5
            hw1 = (w_start * (1.0 - t1) + w_end * t1) * 0.5

            # Outer crushed stone rim polygon
            rw0, rw1 = hw0 * 2.5 + 3.0, hw1 * 2.3 + 2.0
            rim_poly = [
                tuple(a - perp * rw0), tuple(a + perp * rw0),
                tuple(b + perp * rw1), tuple(b - perp * rw1),
            ]
            draw_rim.polygon(rim_poly, fill=195)

            # Razor-sharp dark chasm core polygon
            core_poly = [
                tuple(a - perp * hw0), tuple(a + perp * hw0),
                tuple(b + perp * hw1), tuple(b - perp * hw1),
            ]
            draw_chasm.polygon(core_poly, fill=255)

    # 1. Central shattered polygonal impact core (irregular jagged 9-gon basin)
    core_pts = []
    for k in range(9):
        a = (k / 9.0) * 2.0 * math.pi + float(rng.uniform(-0.18, 0.18))
        r = max_r * float(rng.uniform(0.11, 0.19))
        core_pts.append((cx + math.cos(a) * r, cy + math.sin(a) * r))
    draw_rim.polygon(
        [(cx + (px - cx) * 1.55, cy + (py - cy) * 1.55) for px, py in core_pts],
        fill=220,
    )
    draw_chasm.polygon(core_pts, fill=245)

    # 2. Inner ring tension cracks connecting adjacent primary spokes (authentic anime spiderweb!)
    spoke_count = 9
    spoke_angles = sorted([(k / float(spoke_count)) * 2.0 * math.pi + float(rng.uniform(-0.20, 0.20)) for k in range(spoke_count)])
    for ring_r_frac, w_ring in [(0.34, 8.5), (0.58, 5.5)]:
        for k in range(spoke_count):
            if float(rng.random()) < 0.28:
                continue
            a0 = spoke_angles[k]
            a1 = spoke_angles[(k + 1) % spoke_count]
            if a1 < a0:
                a1 += 2.0 * math.pi
            r0 = max_r * ring_r_frac * float(rng.uniform(0.84, 1.16))
            r1 = max_r * ring_r_frac * float(rng.uniform(0.84, 1.16))
            am = 0.5 * (a0 + a1) + float(rng.uniform(-0.10, 0.10))
            rm = max_r * ring_r_frac * float(rng.uniform(0.80, 1.18))
            p0 = (cx + math.cos(a0) * r0, cy + math.sin(a0) * r0)
            pm = (cx + math.cos(am) * rm, cy + math.sin(am) * rm)
            p1 = (cx + math.cos(a1) * r1, cy + math.sin(a1) * r1)
            draw_rim.line([p0, pm, p1], fill=175, width=int(w_ring * 2.5))
            draw_chasm.line([p0, pm, p1], fill=255, width=int(w_ring))

    # 3. Nine bold primary radial fracture spokes with jagged angular forks
    for ang in spoke_angles:
        start_r = max_r * float(rng.uniform(0.06, 0.12))
        p0 = (cx + math.cos(ang) * start_r, cy + math.sin(ang) * start_r)
        length = max_r * float(rng.uniform(0.68, 0.92))
        draw_tapered_jagged_crack(p0, ang, length, w_start=26.0, w_end=2.0, segments=7, depth=0)

    # Soften rim slightly for realistic crushed floor bevel, keep chasm RAZOR SHARP!
    img_rim = img_rim.filter(ImageFilter.GaussianBlur(radius=4.0))
    chasm = np.asarray(img_chasm.resize((size, size), Image.Resampling.LANCZOS), dtype=np.float32) / 255.0
    rim = np.asarray(img_rim.resize((size, size), Image.Resampling.LANCZOS), dtype=np.float32) / 255.0

    # Circular boundary clip & radial unzip field (Channel B)
    gy, gx = np.mgrid[0:size, 0:size].astype(np.float32)
    px = (gx / (size - 1.0) - 0.5) * 2.0
    py = (gy / (size - 1.0) - 0.5) * 2.0
    r_norm = np.sqrt(px * px + py * py)
    ang_grid = np.arctan2(py, px)
    radial_jitter = 0.045 * np.sin(ang_grid * 7.0 + 1.2) + 0.03 * np.cos(ang_grid * 13.0)
    reveal_b = np.clip(r_norm + radial_jitter, 0.0, 1.0)

    circle_clip = 1.0 - smooth(0.88, 0.98, r_norm)
    chasm = np.clip(chasm * circle_clip, 0.0, 1.0)
    rim = np.clip(rim * circle_clip, 0.0, 1.0)
    alpha_a = np.clip(np.maximum(chasm, rim * 0.72), 0.0, 1.0)

    rgba = np.stack((chasm, rim, reveal_b, alpha_a), axis=2)
    return np.rint(np.clip(rgba, 0.0, 1.0) * 255.0).astype(np.uint8)


def author_impact_star(size: int = 512) -> np.ndarray:
    """Razor-sharp 4-point asymmetric anime strike origin flash + micro ring."""
    gy, gx = np.mgrid[0:size, 0:size].astype(np.float32)
    px = (gx / (size - 1.0) - 0.5) * 2.0
    py = (gy / (size - 1.0) - 0.5) * 2.0
    r = np.sqrt(px * px + py * py)

    # Sharp anime cross star (horizontal long blade + vertical crisp lance + faint 45 deg glints)
    h_spike = np.exp(-np.abs(py) * (16.0 + 14.0 * np.abs(px)) - np.abs(px) * 1.9)
    v_spike = np.exp(-np.abs(px) * (20.0 + 16.0 * np.abs(py)) - np.abs(py) * 2.6)
    d1 = (px + py) * 0.7071
    d2 = (px - py) * 0.7071
    diag = (np.exp(-np.abs(d1) * 26.0 - np.abs(d2) * 5.2) + np.exp(-np.abs(d2) * 26.0 - np.abs(d1) * 5.2)) * 0.45
    core = np.exp(-(r * r) * 26.0)
    ring = (1.0 - smooth(0.012, 0.045, np.abs(r - 0.48))) * 0.55
    edge_clip = 1.0 - smooth(0.88, 0.99, r)

    star = np.clip((core * 1.2 + h_spike + v_spike + diag + ring) * edge_clip, 0.0, 1.0)
    hot = np.clip((core * 1.3 + h_spike * 0.75 + v_spike * 0.75) * edge_clip, 0.0, 1.0)
    rgba = np.stack((star, hot, ring * edge_clip, star), axis=2)
    return np.rint(np.clip(rgba, 0.0, 1.0) * 255.0).astype(np.uint8)


def author_voronoi_corridor_crack(w: int = 2048, h: int = 1024) -> np.ndarray:
    """
    Authors ONE continuous, tapered, razor-thin Voronoi polygon floor fracture corridor
    (2048x1024 linear RGBA) in true metric space (5.0m wide x 9.4m long) so Voronoi polygons
    project completely unstretched onto a single elongated URP DecalProjector:
      u (x): 0..1 across corridor width (-2.5m .. +2.5m)
      v (y): 0 (bottom of PNG, strike origin) -> 1 (top of PNG, +9.4m forward tip)
      R = Razor-thin recessed Voronoi polygon fracture seams (ZERO thick black blobs!)
      G = Subtle crushed floor bevel / scuffed fracture recess hugging each seam
      B = Smooth forward unzip reveal field (0 at origin -> 1 at tip, synced to 0.16s wavefront)
      A = Clean tapered corridor coverage mask (0 at all borders)
    """
    rng = np.random.default_rng(202604)
    width_m = 5.0
    length_m = 9.4

    # 1. Build true organic non-grid Poisson-disc Voronoi sites in metric space:
    #    Denser shattered 4-to-7-sided shards near the central pierce axis, larger shards along outer flanks.
    sites = []
    for _ in range(4200):
        zm = float(rng.uniform(0.18, length_m - 0.18))
        xm = float(rng.uniform(-width_m * 0.49, width_m * 0.49))
        # Target spacing smaller along central impact axis (0.48m), wider toward outer flanks (0.95m)
        center_bias = min(1.0, abs(xm) / 2.2)
        min_dist = 0.46 + 0.48 * (center_bias ** 1.2)
        min_d2 = min_dist * min_dist
        ok = True
        for sx, sz in sites:
            dx = xm - sx
            dz = zm - sz
            if dx * dx + dz * dz < min_d2:
                ok = False
                break
        if ok:
            sites.append((xm, zm))
            if len(sites) >= 135:
                break

    # Guard ring outside bounds so all interior Voronoi cells are closed finite polygons
    for iz in range(12):
        zm = -0.8 + iz * ((length_m + 1.6) / 11.0)
        sites.append((-3.8, zm))
        sites.append((3.8, zm))
    for ix in range(8):
        xm = -3.6 + ix * (7.2 / 7.0)
        sites.append((xm, -1.0))
        sites.append((xm, length_m + 1.0))

    vor = Voronoi(np.array(sites, dtype=np.float64))

    ss_w, ss_h = w * 2, h * 2
    img_seam = Image.new("L", (ss_w, ss_h), 0)
    img_rim = Image.new("L", (ss_w, ss_h), 0)
    draw_seam = ImageDraw.Draw(img_seam)
    draw_rim = ImageDraw.Draw(img_rim)

    def m_to_px(xm: float, zm: float):
        u = (xm + width_m * 0.5) / width_m
        v = zm / length_m
        return (u * (ss_w - 1.0), (1.0 - v) * (ss_h - 1.0))

    def corridor_weight(xm: float, zm: float) -> float:
        v = zm / length_m
        if v <= 0.04 or v >= 0.965:
            return 0.0
        # Teardrop/lance corridor envelope: narrow near Niko (v=0.05), widest mid-corridor, tapering cleanly to tip
        vt = min(1.0, max(0.0, (v - 0.04) / 0.925))
        half_w = 0.36 + 1.72 * (math.sin(math.pi * (vt ** 0.82)) ** 0.72)
        asym = 0.16 * math.sin(v * 9.7 + 0.5) + 0.09 * math.cos(v * 18.4)
        nx = abs(xm - asym) / max(half_w, 0.22)
        edge_fade = 1.0 - max(0.0, min(1.0, (nx - 0.52) / 0.56))
        edge_fade = edge_fade * edge_fade * (3.0 - 2.0 * edge_fade)
        end_fade = min(1.0, (v - 0.04) / 0.10) * min(1.0, (0.965 - v) / 0.14)
        return max(0.0, min(1.0, edge_fade * end_fade))

    def draw_tapered_poly_line(p0_m, p1_m, w0_m, w1_m, intensity_seam, intensity_rim):
        p0 = np.array(p0_m, dtype=np.float64)
        p1 = np.array(p1_m, dtype=np.float64)
        d = p1 - p0
        seg_len = float(np.linalg.norm(d))
        if seg_len < 1e-4:
            return
        perp_m = np.array([-d[1], d[0]]) / seg_len
        mid = 0.5 * (p0 + p1) + perp_m * float(rng.uniform(-0.024, 0.024)) * min(1.0, seg_len)
        pts = [p0, mid, p1]
        ws = [w0_m, 0.5 * (w0_m + w1_m), w1_m]

        for k in range(2):
            a, b = pts[k], pts[k + 1]
            dd = b - a
            dl = float(np.linalg.norm(dd))
            if dl < 1e-4:
                continue
            pr = np.array([-dd[1], dd[0]]) / dl
            hw0, hw1 = ws[k] * 0.5, ws[k + 1] * 0.5
            rw0, rw1 = hw0 * 2.1 + 0.008, hw1 * 2.1 + 0.008
            rim_quad = [
                m_to_px(*(a - pr * rw0)), m_to_px(*(a + pr * rw0)),
                m_to_px(*(b + pr * rw1)), m_to_px(*(b - pr * rw1)),
            ]
            draw_rim.polygon(rim_quad, fill=int(max(0, min(255, intensity_rim))))
            seam_quad = [
                m_to_px(*(a - pr * hw0)), m_to_px(*(a + pr * hw0)),
                m_to_px(*(b + pr * hw1)), m_to_px(*(b - pr * hw1)),
            ]
            draw_seam.polygon(seam_quad, fill=int(max(0, min(255, intensity_seam))))

    # 2. Rasterize every Voronoi polygon ridge with razor-thin hairline tapering!
    for v_idx0, v_idx1 in vor.ridge_vertices:
        if v_idx0 < 0 or v_idx1 < 0:
            continue
        p0 = vor.vertices[v_idx0]
        p1 = vor.vertices[v_idx1]
        w0 = corridor_weight(float(p0[0]), float(p0[1]))
        w1 = corridor_weight(float(p1[0]), float(p1[1]))
        w_max = max(w0, w1)
        if w_max <= 0.04:
            continue

        # Razor-thin recessed seam widths: 0.006m hairlines -> 0.028m crisp primary cracks
        seam_w0 = (0.005 + 0.023 * (w0 ** 1.15)) * float(rng.uniform(0.84, 1.16))
        seam_w1 = (0.005 + 0.023 * (w1 ** 1.15)) * float(rng.uniform(0.84, 1.16))
        if w0 <= 0.05:
            seam_w0 = 0.0025
        if w1 <= 0.05:
            seam_w1 = 0.0025

        seam_val = 255.0 * (0.48 + 0.52 * (w_max ** 0.7))
        rim_val = 185.0 * (0.35 + 0.65 * (w_max ** 0.8))
        draw_tapered_poly_line(p0, p1, seam_w0, seam_w1, seam_val, rim_val)

        if w_max > 0.65 and float(rng.random()) < 0.30:
            t_fork = float(rng.uniform(0.25, 0.75))
            pf = p0 * (1.0 - t_fork) + p1 * t_fork
            ang = float(rng.uniform(0.0, 2.0 * math.pi))
            flen = float(rng.uniform(0.16, 0.36))
            p_end = pf + np.array([math.cos(ang), math.sin(ang)]) * flen
            draw_tapered_poly_line(pf, p_end, 0.011, 0.002, 210.0 * w_max, 130.0 * w_max)

    # Subtle soften on rim bevel ONLY; keep fracture seams razor-crisp!
    img_rim = img_rim.filter(ImageFilter.GaussianBlur(radius=3.0))
    seam = np.asarray(img_seam.resize((w, h), Image.Resampling.LANCZOS), dtype=np.float32) / 255.0
    rim = np.asarray(img_rim.resize((w, h), Image.Resampling.LANCZOS), dtype=np.float32) / 255.0

    # Clean border fade & monotonic V = 0 -> 1 forward unzip field (Channel B)
    u_grid = np.linspace(0.0, 1.0, w, dtype=np.float32)[None, :]
    v_grid = np.linspace(1.0, 0.0, h, dtype=np.float32)[:, None]

    border_u = smooth(0.015, 0.065, u_grid) * (1.0 - smooth(0.935, 0.985, u_grid))
    border_v = smooth(0.015, 0.055, v_grid) * (1.0 - smooth(0.945, 0.985, v_grid))
    border_clip = border_u * border_v

    seam = np.clip(seam * border_clip, 0.0, 1.0)
    rim = np.clip(rim * border_clip, 0.0, 1.0)

    # Forward unzip V=0 (origin) -> V=1 (tip) with tiny organic lateral lag so center cracks slightly ahead of outer wings!
    lateral_lag = 0.065 * ((u_grid - 0.5) * 2.0) ** 2
    wave_jitter = 0.018 * np.sin(u_grid * 19.0 + v_grid * 9.0)
    reveal_b = np.clip(v_grid * 0.93 + lateral_lag + wave_jitter, 0.0, 1.0)

    alpha_a = np.clip(np.maximum(seam, rim * 0.65), 0.0, 1.0)
    rgba = np.stack((seam, rim, reveal_b, alpha_a), axis=2)
    return np.rint(np.clip(rgba, 0.0, 1.0) * 255.0).astype(np.uint8)


def _fbm_tileable(h: int, w: int, seed: int, freq_x: int = 4, freq_y: int = 4, octaves: int = 4) -> np.ndarray:
    """Fast deterministic periodic 2D value noise via FFT-filtered spectrum (smooth, seamless)."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), dtype=np.float32)
    amp = 1.0
    norm = 0.0
    yy = np.linspace(0.0, 2.0 * math.pi, h, endpoint=False, dtype=np.float32)[:, None]
    xx = np.linspace(0.0, 2.0 * math.pi, w, endpoint=False, dtype=np.float32)[None, :]
    for oct_i in range(octaves):
        fx = freq_x * (2 ** oct_i)
        fy = freq_y * (2 ** oct_i)
        layer = np.zeros((h, w), dtype=np.float32)
        for _ in range(5):
            kx = int(rng.integers(max(1, fx // 2), fx + 1)) * (1 if rng.random() < 0.5 else -1)
            ky = int(rng.integers(max(1, fy // 2), fy + 1)) * (1 if rng.random() < 0.5 else -1)
            ph = float(rng.uniform(0.0, 2.0 * math.pi))
            layer += np.sin(xx * kx + yy * ky + ph)
        acc += (layer / 5.0) * amp
        norm += amp
        amp *= 0.52
    out = 0.5 + 0.5 * (acc / max(norm, 1e-5))
    return np.clip(out, 0.0, 1.0)


def _wrap_angle_diff(a: np.ndarray, b: float) -> np.ndarray:
    return (a - b + math.pi) % (2.0 * math.pi) - math.pi


def author_wind_shock_ring_flipbook_4x4(atlas_size: int = 1024) -> np.ndarray:
    """
    T_WindShockRing_Flipbook_4x4.png (1024x1024, 4x4 OneShot, 256px cells with >=18px transparent padding):
    Animates an expanding, asymmetrical anime shock-ring bursting from a crisp bright circular loop (frames 0-3)
    into sweeping, shredded tangential anime wind-crescent arcs (frames 4-9) and wispy dissipating filaments (frames 10-15).
    Zero polygonal bumps, zero polka-dots, clean transparent cell margin!
    """
    cell = atlas_size // 4
    atlas = np.zeros((atlas_size, atlas_size, 4), dtype=np.float32)

    gy, gx = np.mgrid[0:cell, 0:cell].astype(np.float32)
    px = (gx / (cell - 1.0) - 0.5) * 2.0
    py = -(gy / (cell - 1.0) - 0.5) * 2.0
    r = np.sqrt(px * px + py * py)
    ang = np.arctan2(py, px)
    pad_clip = 1.0 - smooth(0.76, 0.85, r)

    # 8 sweeping, overlapping calligraphic anime crescent arcs spiraling tangentially outward!
    arc_specs = [
        # (base_ang, span_rad, r_off, width_mul, spin_dir, fade_start, bright_w, spiral_curl)
        ( 0.15, 2.50,  0.00, 1.15,  1.25, 0.64, 1.00,  0.075),
        ( 2.25, 2.20,  0.03, 1.00,  1.05, 0.58, 0.90,  0.065),
        (-1.75, 2.05, -0.02, 0.95,  1.35, 0.54, 0.85,  0.080),
        ( 1.20, 1.55,  0.06, 0.72,  1.50, 0.46, 0.70,  0.095),
        (-0.55, 1.65, -0.05, 0.68,  0.95, 0.48, 0.72,  0.070),
        ( 2.95, 1.35,  0.08, 0.52,  1.60, 0.38, 0.55,  0.105),
        (-2.60, 1.40, -0.08, 0.48,  1.30, 0.42, 0.50,  0.085),
        ( 0.70, 1.15, -0.11, 0.38,  1.75, 0.34, 0.45,  0.110),
    ]

    for fi in range(16):
        u = fi / 15.0
        expo = 1.0 - (2.0 ** (-5.4 * u))
        base_r = 0.22 + 0.47 * expo
        base_w = (0.088 * (1.0 - 0.52 * u)) + 0.012
        spin = u * 1.95

        # Gentle organic circular sway (low-frequency harmonic ONLY so ring stays gracefully round, never polygonal!)
        r_warped = r + (0.018 * np.sin(ang * 2.0 - spin * 1.4) + 0.010 * np.cos(ang * 3.0 + spin * 1.1)) * (0.3 + 0.8 * u)

        # Purely tangential ribbon-shredding modulation (smoothly peels ribbons apart along circumference, zero polka dots!)
        tang_shred = 0.55 + 0.30 * np.sin(ang * 4.0 - spin * 2.6) + 0.15 * np.cos(ang * 7.0 - spin * 3.8)

        body = np.zeros((cell, cell), dtype=np.float32)
        hot = np.zeros((cell, cell), dtype=np.float32)

        # Frames 0..4: Crisp energetic circular wind-shock loop with asymmetrical thick/thin calligraphy!
        cohesive = 1.0 - smooth(0.10, 0.42, u)
        if cohesive > 0.01:
            asym_w = base_w * (0.62 + 0.60 * (0.5 + 0.5 * np.cos(ang - 0.8 - spin)))
            dr = r_warped - base_r
            outer_cut = 1.0 - smooth(0.0, asym_w * 0.38, dr)
            inner_tail = 1.0 - smooth(0.0, asym_w * 1.85, -dr)
            ring_prof = np.where(dr >= 0.0, outer_cut, inner_tail) * cohesive
            gap = 1.0 - 0.55 * np.exp(-(_wrap_angle_diff(ang, -2.3 + spin) / 0.38) ** 2) * smooth(0.04, 0.24, u)
            body = np.maximum(body, ring_prof * gap)
            lip = np.exp(-((dr / np.maximum(asym_w * 0.30, 0.010)) ** 2)) * cohesive * gap
            hot = np.maximum(hot, lip)

        # 8 calligraphic sweeping anime crescent arcs spiraling outward & peeling cleanly into air wisps!
        for a0, span, roff, wmul, sdir, fstart, bw, curl in arc_specs:
            life_fade = 1.0 - smooth(fstart, 1.00, u)
            if life_fade <= 0.01:
                continue
            cur_ang = a0 + spin * sdir
            cur_span = span * (1.0 - 0.46 * smooth(0.20, 0.96, u))
            cur_r = base_r + roff * (0.25 + 1.15 * u)
            da = _wrap_angle_diff(ang, cur_ang)
            ang_norm = np.abs(da) / max(cur_span * 0.5, 0.14)
            # Swept calligraphic crescent taper (leading head bolder, trailing tail whips into razor needle!)
            arc_taper = np.clip(1.0 - ang_norm * ang_norm, 0.0, 1.0) ** 0.78
            head_bias = smooth(-1.0, 0.35, da / max(cur_span * 0.5, 0.14))
            # Spiral trajectory: trailing tail curves inward while leading tip flings outward!
            spiral_r = cur_r + (da / max(cur_span, 0.2)) * curl * (0.35 + 0.95 * u)
            dr = r_warped - spiral_r
            w_cur = base_w * wmul * (0.14 + 0.86 * arc_taper) * (0.45 + 0.55 * head_bias) * (0.38 + 0.62 * life_fade)
            outer_e = 1.0 - smooth(0.0, np.maximum(w_cur * 0.38, 0.005), dr)
            inner_e = 1.0 - smooth(0.0, np.maximum(w_cur * 1.90, 0.010), -dr)
            stroke = np.where(dr >= 0.0, outer_e, inner_e) * arc_taper * life_fade
            # Smoothly thin/break mid-arcs late in lifetime (cleanly, zero dots!)
            erode = smooth(u * 0.70 - 0.24, u * 0.70 + 0.24, tang_shred * 0.65 + arc_taper * 0.45)
            stroke = stroke * erode
            body = np.maximum(body, stroke * 0.95)
            hot_line = np.exp(-((dr / np.maximum(w_cur * 0.28, 0.007)) ** 2)) * (arc_taper ** 1.1) * life_fade * erode * bw * (1.0 - 0.58 * u)
            hot = np.maximum(hot, hot_line)

        end_fade = 1.0 - smooth(0.76, 1.01, u)
        body = np.clip(body * pad_clip * end_fade, 0.0, 1.0)
        hot = np.clip(hot * pad_clip * end_fade, 0.0, 1.0)
        depth_b = np.clip(body * (1.0 - hot * 0.72), 0.0, 1.0)
        alpha = np.clip(np.maximum(body, hot * 0.95), 0.0, 1.0)

        col_i = fi % 4
        row_i = fi // 4
        y0, x0 = row_i * cell, col_i * cell
        atlas[y0 : y0 + cell, x0 : x0 + cell, 0] = body
        atlas[y0 : y0 + cell, x0 : x0 + cell, 1] = hot
        atlas[y0 : y0 + cell, x0 : x0 + cell, 2] = depth_b
        atlas[y0 : y0 + cell, x0 : x0 + cell, 3] = alpha

    return np.rint(np.clip(atlas, 0.0, 1.0) * 255.0).astype(np.uint8)


def author_wind_slash_arch_flipbook_4x4(atlas_size: int = 1024) -> np.ndarray:
    """
    T_WindSlashArch_Flipbook_4x4.png (1024x1024, 4x4 OneShot, 256px cells with >=18px transparent padding):
    2D sweeping crescent wind-arch sprite with feathered needle tips and razor-clean concentric anime shredding.
    Zero polka-dot breakup, zero top-edge clipping, silky feathered trails!
    """
    cell = atlas_size // 4
    atlas = np.zeros((atlas_size, atlas_size, 4), dtype=np.float32)

    gy, gx = np.mgrid[0:cell, 0:cell].astype(np.float32)
    px = (gx / (cell - 1.0) - 0.5) * 2.0
    py = -(gy / (cell - 1.0) - 0.5) * 2.0
    # Center the horseshoe arch pivot cleanly inside cell so max radius (0.68) stays well inside 0.84 padding!
    py_c = py + 0.08
    r = np.sqrt(px * px + py_c * py_c)
    ang = np.arctan2(py_c, px)  # +pi/2 is forward crest
    pad_clip = 1.0 - smooth(0.78, 0.87, np.sqrt(px * px + py * py))

    # 9 overlapping layered anime crescent wind ribbons (peeling cleanly along the arc — ZERO polka dots!)
    ribbon_layers = [
        # (ang_off, span_mul, r_off, width, inner_tail_mul, fade_start, bright_w, spiral)
        ( 0.00, 1.00,  0.00, 0.115, 2.2, 0.72, 1.00,  0.015),
        (-0.08, 0.94, -0.06, 0.085, 2.0, 0.62, 0.72, -0.035),
        ( 0.12, 0.88, -0.11, 0.068, 1.9, 0.54, 0.55,  0.045),
        (-0.22, 0.80, -0.16, 0.052, 1.8, 0.46, 0.40, -0.055),
        ( 0.24, 0.74,  0.05, 0.042, 1.6, 0.66, 0.62,  0.050),
        (-0.32, 0.66,  0.07, 0.034, 1.5, 0.58, 0.48, -0.045),
        ( 0.06, 0.68, -0.22, 0.036, 1.7, 0.38, 0.30,  0.060),
        (-0.16, 0.56,  0.10, 0.024, 1.5, 0.60, 0.38, -0.040),
        ( 0.36, 0.52, -0.09, 0.026, 1.6, 0.50, 0.32,  0.065),
    ]

    for fi in range(16):
        u = fi / 15.0
        expo = 1.0 - (2.0 ** (-5.8 * u))
        r_outer = 0.24 + 0.42 * expo  # 0.24 -> 0.66 (leaves generous clean padding around full arch!)
        half_span = math.radians(56.0 + 62.0 * expo)
        crest_ang = math.pi * 0.5 + math.radians(-14.0 * (1.0 - expo) + 5.0 * u)

        body = np.zeros((cell, cell), dtype=np.float32)
        hot = np.zeros((cell, cell), dtype=np.float32)

        for a_off, smul, roff, width, tmul, fstart, bw, sp in ribbon_layers:
            life = 1.0 - smooth(fstart, 1.01, u)
            if life <= 0.01:
                continue
            # Slight angular slide creates living sweeping airflow across the 16 frames!
            cur_crest = crest_ang + a_off + sp * u * 3.5
            cur_half = half_span * smul * (1.0 - 0.28 * smooth(0.35, 1.0, u))
            da = _wrap_angle_diff(ang, cur_crest)
            ta = da / max(cur_half, 0.20)
            in_a = np.clip(1.0 - ta * ta, 0.0, 1.0)
            env = in_a ** 0.68

            # Concentric radial separation increases over time so sheets peel apart into airy wisps!
            cur_r = r_outer + roff * (0.42 + 0.85 * u) + sp * (da / max(cur_half, 0.25))
            dr = r - cur_r
            w_cur = width * (0.16 + 0.84 * env) * (0.35 + 0.65 * life) * (1.0 - 0.38 * u)

            outer_e = 1.0 - smooth(0.0, np.maximum(w_cur * 0.42, 0.006), dr)
            inner_e = 1.0 - smooth(0.0, np.maximum(w_cur * tmul, 0.012), -dr)
            # Clean tangential thinning (only 1-2 sweeping wind gaps late in life, NEVER dots!)
            tang_gap = smooth(u * 0.62 - 0.22, u * 0.62 + 0.22, 0.58 + 0.28 * np.sin(da * 3.0 + a_off * 7.0 - u * 3.0) + 0.20 * env)
            ribbon = np.where(dr >= 0.0, outer_e, inner_e) * (in_a ** 0.40) * life * tang_gap
            body = np.maximum(body, ribbon * 0.92)

            lip = np.exp(-((dr / np.maximum(w_cur * 0.28, 0.007)) ** 2)) * (env ** 1.05) * life * tang_gap * bw * (1.0 - 0.55 * u)
            hot = np.maximum(hot, lip)

        end_fade = 1.0 - smooth(0.78, 1.01, u)
        body = np.clip(body * pad_clip * end_fade, 0.0, 1.0)
        hot = np.clip(hot * pad_clip * end_fade, 0.0, 1.0)
        depth_b = np.clip(body * (1.0 - hot * 0.72), 0.0, 1.0)
        alpha = np.clip(np.maximum(body, hot * 0.92), 0.0, 1.0)

        col_i = fi % 4
        row_i = fi // 4
        y0, x0 = row_i * cell, col_i * cell
        atlas[y0 : y0 + cell, x0 : x0 + cell, 0] = body
        atlas[y0 : y0 + cell, x0 : x0 + cell, 1] = hot
        atlas[y0 : y0 + cell, x0 : x0 + cell, 2] = depth_b
        atlas[y0 : y0 + cell, x0 : x0 + cell, 3] = alpha

    return np.rint(np.clip(atlas, 0.0, 1.0) * 255.0).astype(np.uint8)


def author_wind_burst_core_flipbook_2x2(atlas_size: int = 1024) -> np.ndarray:
    """
    T_WindBurstCore_Flipbook_2x2.png (1024x1024, 2x2 OneShot, 512px cells with >=32px transparent padding):
    Ultra-snappy 4-frame anime wind-punch & origin glint sprite (zero NaNs, zero round geometric polygons!):
      Frame 0: Intense pinpoint compression star + sweeping tight crescent air-snap
      Frame 1: Explosive asymmetric anime wind-punch bloom with curved blade jets & wispy shock halo
      Frame 2: Wide shredded curved wind arcs flying outward
      Frame 3: Delicate dissipating wispy arcs & micro glints
    """
    cell = atlas_size // 2
    atlas = np.zeros((atlas_size, atlas_size, 4), dtype=np.float32)

    gy, gx = np.mgrid[0:cell, 0:cell].astype(np.float32)
    px = (gx / (cell - 1.0) - 0.5) * 2.0
    py = -(gy / (cell - 1.0) - 0.5) * 2.0
    r = np.sqrt(px * px + py * py)
    ang = np.arctan2(py, px)
    pad_clip = 1.0 - smooth(0.74, 0.85, r)

    # Asymmetric curved calligraphic wind-whip jets (NOT uniform clock spokes!)
    jets = [
        # (angle, r_start, r_end, width_rad, curl_rad)
        ( 0.22, 0.04, 0.74, 0.16,  0.34),
        ( 1.52, 0.06, 0.62, 0.13, -0.26),
        ( 2.68, 0.05, 0.68, 0.14,  0.28),
        (-2.15, 0.08, 0.54, 0.11, -0.30),
        (-0.98, 0.04, 0.70, 0.15,  0.32),
        (-0.28, 0.10, 0.48, 0.09, -0.22),
    ]

    for fi in range(4):
        body = np.zeros((cell, cell), dtype=np.float32)
        hot = np.zeros((cell, cell), dtype=np.float32)

        if fi == 0:
            # Frame 0: Sharp pinpoint wind-compression glint + tight asymmetric crescent snap
            core = np.exp(-(r * r) * 26.0)
            halo = np.exp(-(r * r) * 7.5) * 0.58
            # Asymmetric crisp anamorphic glint (clean, compact, NEVER floor starburst!)
            h_glint = np.exp(-np.abs(py) * (20.0 + 18.0 * np.abs(px)) - np.abs(px) * 2.8) * 0.92
            v_glint = np.exp(-np.abs(px) * (24.0 + 20.0 * np.abs(py)) - np.abs(py) * 3.8) * 0.68
            # Two tight swirling wind arcs snapping inward around the glint
            for a0, sp_rad in [(0.4, 2.2), (-2.3, 1.9)]:
                da = _wrap_angle_diff(ang, a0)
                env = np.clip(1.0 - (da / (sp_rad * 0.5)) ** 2, 0.0, 1.0) ** 0.75
                dr = np.abs(r - (0.28 + 0.03 * da))
                arc = (1.0 - smooth(0.012, 0.048 * (0.25 + 0.75 * env), dr)) * env
                body = np.maximum(body, arc * 0.90)
                hot = np.maximum(hot, arc * 0.60)
            body = np.clip(np.maximum(body, halo + h_glint * 0.7 + v_glint * 0.5), 0.0, 1.0)
            hot = np.clip(np.maximum(hot, core * 1.15 + h_glint * 0.85 + v_glint * 0.65), 0.0, 1.0)
        elif fi == 1:
            # Frame 1: Explosive anime wind-punch splash + curved blade jets + ragged circular shock crescent
            core = np.exp(-(r * r) * 14.0) * 0.95
            body = np.exp(-(r * r) * 4.8) * 0.45
            hot = core
            for a0, sp_rad, r0 in [(0.1, 2.6, 0.46), (-2.4, 2.3, 0.49), (1.8, 1.8, 0.42)]:
                da = _wrap_angle_diff(ang, a0)
                env = np.clip(1.0 - (da / (sp_rad * 0.5)) ** 2, 0.0, 1.0) ** 0.70
                dr = r - (r0 + 0.04 * da)
                w = 0.058 * (0.20 + 0.80 * env)
                arc = np.where(dr >= 0.0, 1.0 - smooth(0.0, w * 0.45, dr), 1.0 - smooth(0.0, w * 1.8, -dr)) * env
                body = np.maximum(body, arc * 0.92)
                hot = np.maximum(hot, np.exp(-((dr / np.maximum(w * 0.35, 0.01)) ** 2)) * env * 0.75)
            for a0, r0, r1, w_rad, curl in jets:
                t = np.clip((r - r0) / max(r1 - r0, 0.1), 0.0, 1.0)
                in_s = ((r >= r0) & (r <= r1)).astype(np.float32)
                da = _wrap_angle_diff(ang, a0 + curl * t)
                taper = (1.0 - t) * smooth(0.02, 0.22, t)
                w_cur = w_rad * (1.0 - 0.70 * t)
                jet = (1.0 - smooth(w_cur * 0.30, w_cur, np.abs(da))) * taper * in_s
                body = np.maximum(body, jet * 0.85)
                hot = np.maximum(hot, jet * 0.55 * (1.0 - t))
        elif fi == 2:
            # Frame 2: Expanding shredded crescent arcs & flying curved wind slivers (ZERO circular clipping!)
            body = np.exp(-(r * r) * 7.0) * 0.18
            hot = np.exp(-(r * r) * 18.0) * 0.35
            for a0, sp_rad, r0 in [(0.35, 2.1, 0.60), (-2.15, 1.9, 0.63), (2.05, 1.45, 0.56), (-0.85, 1.55, 0.64)]:
                da = _wrap_angle_diff(ang, a0)
                env = np.clip(1.0 - (da / (sp_rad * 0.5)) ** 2, 0.0, 1.0) ** 0.75
                dr = r - (r0 + 0.045 * da)
                w = 0.044 * (0.18 + 0.82 * env)
                arc = np.where(dr >= 0.0, 1.0 - smooth(0.0, w * 0.45, dr), 1.0 - smooth(0.0, w * 1.9, -dr)) * env
                body = np.maximum(body, arc * 0.82)
                hot = np.maximum(hot, np.exp(-((dr / np.maximum(w * 0.32, 0.008)) ** 2)) * env * 0.48)
            for a0, r0, r1, w_rad, curl in jets:
                ra = r0 + 0.24
                rb = min(0.76, r1 + 0.06)
                t = np.clip((r - ra) / max(rb - ra, 0.12), 0.0, 1.0)
                in_s = ((r >= ra) & (r <= rb)).astype(np.float32)
                da = _wrap_angle_diff(ang, a0 + curl * (t + 0.25))
                taper = np.maximum(0.0, np.sin(t * math.pi)) ** 0.75
                w_cur = w_rad * 0.65 * (0.25 + 0.75 * taper)
                jet = (1.0 - smooth(w_cur * 0.25, w_cur, np.abs(da))) * taper * in_s
                body = np.maximum(body, jet * 0.62)
                hot = np.maximum(hot, jet * 0.28)
        else:
            # Frame 3: Fine fading calligraphic wisps
            for a0, sp_rad, r0 in [(0.55, 1.45, 0.68), (-1.90, 1.35, 0.70), (2.25, 1.10, 0.66), (-0.65, 1.20, 0.71)]:
                da = _wrap_angle_diff(ang, a0)
                env = np.clip(1.0 - (da / (sp_rad * 0.5)) ** 2, 0.0, 1.0) ** 0.85
                dr = np.abs(r - (r0 + 0.04 * da))
                w = 0.024 * (0.20 + 0.80 * env)
                arc = (1.0 - smooth(w * 0.30, w * 1.4, dr)) * env
                body = np.maximum(body, arc * 0.50)
                hot = np.maximum(hot, arc * 0.22)

        body = np.clip(body * pad_clip, 0.0, 1.0)
        hot = np.clip(hot * pad_clip, 0.0, 1.0)
        depth_b = np.clip(body * (1.0 - hot * 0.7), 0.0, 1.0)
        alpha = np.clip(np.maximum(body, hot), 0.0, 1.0)

        col_i = fi % 2
        row_i = fi // 2
        y0, x0 = row_i * cell, col_i * cell
        atlas[y0 : y0 + cell, x0 : x0 + cell, 0] = body
        atlas[y0 : y0 + cell, x0 : x0 + cell, 1] = hot
        atlas[y0 : y0 + cell, x0 : x0 + cell, 2] = depth_b
        atlas[y0 : y0 + cell, x0 : x0 + cell, 3] = alpha

    return np.rint(np.clip(atlas, 0.0, 1.0) * 255.0).astype(np.uint8)


def author_wind_streak_ribbon(size: int = 1024) -> np.ndarray:
    """
    T_WindStreak_Ribbon.png (1024x1024, tileable seamlessly along U = length, feathered cleanly to 0 at V=0 & V=1):
    High-contrast wispy wind-stream texture for Stretched Billboard intake/corridor lines (z=-1.5m -> +9.5m)
    and asymmetric scrolling world-space TrailRenderer ribbons. Zero hard geometric strip borders!
      R = Soft wispy layered wind ribbon body
      G = Crisp narrow inner velocity highlight vein
      B = Directional stretched erosion noise (for smooth wispy dissolution along trail tail)
      A = Clean feathered strip alpha (strictly 0 at top/bottom edges)
    """
    rng = np.random.default_rng(202612)
    u = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)[None, :]
    v = np.linspace(1.0, 0.0, size, dtype=np.float32)[:, None]

    # Seamless cross-profile with strict top/bottom edge feather so ribbons NEVER show straight quad edges!
    edge_env = smooth(0.05, 0.24, v) * (1.0 - smooth(0.76, 0.95, v))

    def wdist_u(a, b):
        d = np.abs(a - b)
        return np.minimum(d, 1.0 - d)

    meander = (
        0.045 * np.sin(2.0 * math.pi * u + 0.6)
        + 0.022 * np.cos(4.0 * math.pi * u - 1.1)
    )

    body = np.zeros((size, size), dtype=np.float32)
    core = np.zeros((size, size), dtype=np.float32)

    dv_main = np.abs(v - (0.50 + meander))
    veil_w = 0.22 + 0.05 * np.sin(4.0 * math.pi * u + 0.2)
    veil = np.exp(-((dv_main / veil_w) ** 2) * 2.2) * (0.48 + 0.24 * np.sin(6.0 * math.pi * u + 1.4))
    body = np.maximum(body, veil)

    for idx in range(28):
        cu = float(rng.uniform(0.0, 1.0))
        cv = float(rng.normal(0.50, 0.14))
        cv = max(0.16, min(0.84, cv))
        hl = float(rng.uniform(0.18, 0.46))
        w = float(rng.uniform(0.014, 0.044))
        amp = float(rng.uniform(0.012, 0.036))
        freq = int(rng.choice([1, 2]))
        ph = float(rng.uniform(0.0, 2.0 * math.pi))
        t = np.clip(1.0 - wdist_u(u, cu) / hl, 0.0, 1.0)
        taper = (t ** 1.15) * (3.0 - 2.0 * t)
        curve_v = cv + meander * 0.7 + amp * np.sin(2.0 * math.pi * freq * u + ph)
        dv = np.abs(v - curve_v)
        w_cur = w * (0.20 + 0.80 * taper)
        fil = np.exp(-((dv / np.maximum(w_cur, 0.004)) ** 2) * 2.6) * taper
        wt = float(rng.uniform(0.55, 0.96))
        body = np.maximum(body, fil * wt)
        if idx < 10 and abs(cv - 0.50) < 0.16:
            core = np.maximum(core, np.exp(-((dv / np.maximum(w_cur * 0.42, 0.0025)) ** 2) * 3.0) * taper * 0.92)

    for _ in range(42):
        cu = float(rng.uniform(0.0, 1.0))
        cv = float(rng.normal(0.50, 0.17))
        cv = max(0.12, min(0.88, cv))
        hl = float(rng.uniform(0.10, 0.34))
        w = float(rng.uniform(0.004, 0.011))
        t = np.clip(1.0 - wdist_u(u, cu) / hl, 0.0, 1.0)
        taper = t ** 1.3
        dv = np.abs(v - (cv + meander * 0.6))
        sliver = np.exp(-((dv / w) ** 2) * 2.8) * taper * float(rng.uniform(0.45, 0.88))
        body = np.maximum(body, sliver)
        if abs(cv - 0.50) < 0.12:
            core = np.maximum(core, sliver * 0.65)

    erode_noise = _fbm_tileable(size, size, seed=9091, freq_x=2, freq_y=9, octaves=4)
    erode_b = np.clip(body * 0.55 + erode_noise * 0.55, 0.0, 1.0)

    body = np.clip(body * edge_env, 0.0, 1.0)
    core = np.clip(core * edge_env, 0.0, 1.0)
    alpha = np.clip(np.maximum(body, core * 0.95), 0.0, 1.0)

    rgba = np.stack((body, core, erode_b, alpha), axis=2)
    return np.rint(np.clip(rgba, 0.0, 1.0) * 255.0).astype(np.uint8)


def author_lingering_mist_8x8(atlas_size: int = 1024) -> np.ndarray:
    """
    T_LingeringMist_8x8.png (1024x1024, 8x8 OneShot = 64 frames, 128px cells with >=12px transparent padding):
    Silky, weightless curling atmospheric wind vapor (ZERO overlapping hard spheres!) for Beat 4's 2.0s+ aftermath.
    """
    cell = atlas_size // 8
    atlas = np.zeros((atlas_size, atlas_size, 4), dtype=np.float32)

    gy, gx = np.mgrid[0:cell, 0:cell].astype(np.float32)
    px = (gx / (cell - 1.0) - 0.5) * 2.0
    py = -(gy / (cell - 1.0) - 0.5) * 2.0
    r = np.sqrt(px * px + py * py)
    pad_clip = 1.0 - smooth(0.58, 0.80, r)

    # Smooth continuous swirling vapor field (advected gently upward + curled organically across 64 frames)
    for fi in range(64):
        u = fi / 63.0
        grow = smooth(0.00, 0.16, u)
        life_out = 1.0 - smooth(0.62, 1.01, u)

        # Gentle upward advection + silky swirl curl
        drift_y = py - 0.24 * u
        swirl_a = 0.45 * u * np.exp(-r * r * 1.6)
        sx = px * np.cos(swirl_a) - drift_y * np.sin(swirl_a)
        sy = px * np.sin(swirl_a) + drift_y * np.cos(swirl_a)

        # Multi-octave smooth organic mist wisps (zero circular ball boundaries!)
        wisp = (
            0.50
            + 0.24 * np.sin(sx * 3.1 + sy * 2.2 - u * 2.4 + 0.5)
            + 0.16 * np.cos(sx * 5.2 - sy * 4.4 + u * 3.1)
            + 0.10 * np.sin(sx * 8.4 + sy * 7.6 - u * 4.0)
        )
        # Soft radial mist cloud dome expanding gently across lifetime
        rad = 0.42 + 0.26 * (u ** 0.70)
        envelope = np.exp(-((sx * sx + (sy + 0.08) ** 2) / max(rad * rad, 0.05)) * 1.45)
        # Late wispy dissipation eats from the lower density valleys first so vapor turns into delicate filaments!
        dissolve = smooth(u * 0.58 - 0.18, u * 0.58 + 0.34, wisp * 0.68 + envelope * 0.46)

        alpha = np.clip(envelope * (0.45 + 0.55 * wisp) * dissolve * pad_clip * (0.30 + 0.70 * grow) * life_out, 0.0, 1.0)
        # Smooth upper-left sunlit vapor shading (continuous, zero stepped rings!)
        lum = np.clip(0.62 + 0.26 * np.clip(sy * 0.7 - sx * 0.4, -1.0, 1.0) + 0.12 * (wisp - 0.5), 0.40, 0.96)

        col_i = fi % 8
        row_i = fi // 8
        y0_p, x0_p = row_i * cell, col_i * cell
        atlas[y0_p : y0_p + cell, x0_p : x0_p + cell, 0] = lum
        atlas[y0_p : y0_p + cell, x0_p : x0_p + cell, 1] = lum
        atlas[y0_p : y0_p + cell, x0_p : x0_p + cell, 2] = lum
        atlas[y0_p : y0_p + cell, x0_p : x0_p + cell, 3] = alpha

    return np.rint(np.clip(atlas, 0.0, 1.0) * 255.0).astype(np.uint8)


def main():
    root = Path(__file__).resolve().parents[1]
    out_dir = root / "Assets/VFX/WindMove1/Textures"
    out_dir.mkdir(parents=True, exist_ok=True)

    outputs = [
        ("T_WindSlash_Mask.png", author_wind_slash_mask(1024, 512)),
        ("T_WindStream_Tile.png", author_wind_stream_tile(512)),
        ("T_WindShockRing_Flipbook_4x4.png", author_wind_shock_ring_flipbook_4x4(1024)),
        ("T_WindSlashArch_Flipbook_4x4.png", author_wind_slash_arch_flipbook_4x4(1024)),
        ("T_WindBurstCore_Flipbook_2x2.png", author_wind_burst_core_flipbook_2x2(1024)),
        ("T_WindStreak_Ribbon.png", author_wind_streak_ribbon(1024)),
        ("T_LingeringMist_8x8.png", author_lingering_mist_8x8(1024)),
        ("T_GroundCrack_Radial.png", author_radial_ground_crack(1024)),
        ("T_GroundCrack_VoronoiCorridor.png", author_voronoi_corridor_crack(2048, 1024)),
        ("T_ImpactStar_Cross.png", author_impact_star(512)),
    ]
    for name, arr in outputs:
        p = out_dir / name
        Image.fromarray(arr, mode="RGBA").save(p)
        print(f"  [TEX] {p.relative_to(root)} ({p.stat().st_size} B)")


if __name__ == "__main__":
    main()
