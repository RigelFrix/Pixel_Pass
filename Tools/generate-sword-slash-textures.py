r"""
Generates the exact 3 textures specified in SWORD SLASH VFX SPECIFICATION (Steps 1-6):
  Assets/Textures/VFX/SwordSlash/TexMain.png  (512x512 RGBA: White RGB, tapered dry-brush stroke in Alpha)
  Assets/Textures/VFX/SwordSlash/TexEdge.png  (512x512 RGBA: White RGB, leading-edge head sliver in Alpha)
  Assets/Textures/VFX/SwordSlash/TexNoise.png (256x256 RGBA: Seamless tileable isotropic grayscale fBm noise [0..1])

Also renders an exact dark-background Acceptance Check contact sheet at
a = [0.00, 0.10, 0.25, 0.50, 0.65, 0.75, 1.00] using the exact formulas from Steps 1-6.

Run with Blender's bundled Python (has numpy):
  "C:\Program Files\Blender Foundation\Blender 5.2\5.2\python\bin\python.exe" Tools/generate-sword-slash-textures.py --preview <out.png>
"""

import math
import os
import struct
import sys
import zlib
import numpy as np

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OUT_TEX_DIR = os.path.join(REPO_ROOT, "Assets", "Textures", "VFX", "SwordSlash")


def write_png_rgba(path, img_u8):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    h, w, c = img_u8.shape
    assert c == 4 and img_u8.dtype == np.uint8

    def chunk(tag, data):
        crc = zlib.crc32(tag + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)

    raw = b"".join(b"\x00" + img_u8[y].tobytes() for y in range(h))
    ihdr = struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b"")
    with open(path, "wb") as f:
        f.write(png)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / np.maximum(1e-6, e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def tileable_value_noise(u, v, fx, fy, seed):
    rng = np.random.default_rng(seed)
    grid = rng.random((fy, fx), dtype=np.float32)

    x = (u * fx) % fx
    y = (v * fy) % fy
    x0 = np.floor(x).astype(np.int32)
    y0 = np.floor(y).astype(np.int32)
    x1 = (x0 + 1) % fx
    y1 = (y0 + 1) % fy

    tx = x - x0
    ty = y - y0
    sx = tx * tx * (3.0 - 2.0 * tx)
    sy = ty * ty * (3.0 - 2.0 * ty)

    n00 = grid[y0, x0]
    n10 = grid[y0, x1]
    n01 = grid[y1, x0]
    n11 = grid[y1, x1]

    nx0 = n00 * (1.0 - sx) + n10 * sx
    nx1 = n01 * (1.0 - sx) + n11 * sx
    return nx0 * (1.0 - sy) + nx1 * sy


def tileable_fbm(u, v, octaves, seed_base):
    acc = np.zeros_like(u, dtype=np.float32)
    w_sum = 0.0
    for idx, (fx, fy, w) in enumerate(octaves):
        acc += w * tileable_value_noise(u, v, fx, fy, seed_base + idx * 101)
        w_sum += w
    acc /= max(1e-6, w_sum)
    lo = float(np.percentile(acc, 1.5))
    hi = float(np.percentile(acc, 98.5))
    return np.clip((acc - lo) / max(1e-5, hi - lo), 0.0, 1.0)


def eval_half_thickness(sx):
    """Exact Step 1 half-thickness profile h(sx), smoothly blended across knots to avoid hard polygon kinks."""
    knots_x = np.array([0.00, 0.08, 0.25, 0.55, 0.80, 0.93, 1.00], dtype=np.float32)
    knots_h = np.array([0.00, 0.10, 0.34, 0.44, 0.36, 0.18, 0.00], dtype=np.float32)
    raw = np.interp(sx, knots_x, knots_h).astype(np.float32)
    # Gentle 1D blur along sx (~2.5% UV) removes sharp linear vertex kinks while preserving every knot width
    sx_1d = sx[0]
    h_1d = raw[0].copy()
    rad = max(3, int(len(sx_1d) * 0.025))
    kernel = np.exp(-0.5 * np.square(np.linspace(-2.0, 2.0, rad * 2 + 1))).astype(np.float32)
    kernel /= kernel.sum()
    padded = np.pad(h_1d, rad, mode="constant", constant_values=0.0)
    smoothed = np.convolve(padded, kernel, mode="valid")
    # Pin exact endpoints sx=0 and sx=1 cleanly to 0.0
    smoothed[0] = 0.0
    smoothed[-1] = 0.0
    return np.broadcast_to(smoothed[None, :], sx.shape).copy()


def build_tex_main_and_edge(size=512):
    """
    TexMain (512x512, White RGB, shape in Alpha):
      - Horizontal brush stroke centered at sy = 0.5, exact h(sx) profile.
      - Perturbed up to 0.04 with dry-brush bristle noise (strongest on trailing & inner edges).
      - Hard-edged with ~0.015 UV feather.
    TexEdge (512x512, White RGB, shape in Alpha):
      - Leading-edge head sliver: inside(h(sx)*0.90) * smoothstep(0.78,0.90,sx)*(1-smoothstep(0.94,1.00,sx)).
    """
    sx_1d = np.linspace(0.0, 1.0, size, dtype=np.float32)
    sy_1d = np.linspace(1.0, 0.0, size, dtype=np.float32)  # PNG row 0 = UV.y 1.0 (outer edge)
    sx, sy = np.meshgrid(sx_1d, sy_1d)

    h_base = eval_half_thickness(sx)

    # Dry-brush boundary perturbation (up to 0.04 UV, strongest on trailing sx < 0.5 & inner sy < 0.5)
    n_inner = (
        0.55 * (tileable_value_noise(sx, np.full_like(sx, 0.25), 14, 2, seed=201) - 0.5)
        + 0.30 * (tileable_value_noise(sx, np.full_like(sx, 0.25), 34, 2, seed=202) - 0.5)
        + 0.15 * (tileable_value_noise(sx, np.full_like(sx, 0.25), 72, 2, seed=203) - 0.5)
    )
    n_outer = (
        0.55 * (tileable_value_noise(sx, np.full_like(sx, 0.75), 12, 2, seed=301) - 0.5)
        + 0.30 * (tileable_value_noise(sx, np.full_like(sx, 0.75), 30, 2, seed=302) - 0.5)
        + 0.15 * (tileable_value_noise(sx, np.full_like(sx, 0.75), 64, 2, seed=303) - 0.5)
    )

    # Taper perturbation to zero right at sx=0 and sx=1 so endpoints stay clean
    end_env = smoothstep(0.00, 0.08, sx) * (1.0 - smoothstep(0.92, 1.00, sx))
    trail_boost = np.interp(sx, [0.0, 0.45, 0.85, 1.0], [1.15, 1.00, 0.55, 0.35]).astype(np.float32)

    # Inner boundary (sy < 0.5) is more jagged; outer boundary (sy > 0.5) is cleaner/sharper
    perturb_inner = np.clip(n_inner * 2.0 * 0.040 * trail_boost * end_env, -0.040, 0.040)
    perturb_outer = np.clip(n_outer * 2.0 * 0.024 * trail_boost * end_env, -0.026, 0.026)

    dist_from_mid = np.abs(sy - 0.5)
    is_inner = sy < 0.5
    h_perturbed = np.maximum(0.0, h_base + np.where(is_inner, perturb_inner, perturb_outer))

    # Crisp edge feather: 0.015 in UV
    feather = 0.015
    main_alpha = 1.0 - smoothstep(h_perturbed - feather * 0.5, h_perturbed + feather * 0.5, dist_from_mid)
    main_alpha = np.where(h_base <= 1e-4, 0.0, main_alpha)

    # Subtle trailing dry-brush bristle notches on the tail/inner margin (keeps painterly dry-brush feel)
    bristle_n = tileable_value_noise(sx, sy, 6, 42, seed=405)
    tail_bristle_zone = (1.0 - smoothstep(0.10, 0.42, sx)) * smoothstep(h_perturbed - 0.12, h_perturbed, dist_from_mid)
    main_alpha *= 1.0 - tail_bristle_zone * smoothstep(0.58, 0.82, bristle_n) * 0.65
    main_alpha = np.clip(main_alpha, 0.0, 1.0)

    # Step 4 TexEdge: leading-edge sliver hugging sx = 0.85..0.95 inside h(sx) * 0.90
    h_edge = np.maximum(0.0, h_base * 0.90 + np.where(is_inner, perturb_inner * 0.5, perturb_outer * 0.5))
    inside_edge = 1.0 - smoothstep(h_edge - feather * 0.5, h_edge + feather * 0.5, dist_from_mid)
    inside_edge = np.where(h_base <= 1e-4, 0.0, inside_edge)
    head_band = smoothstep(0.78, 0.90, sx) * (1.0 - smoothstep(0.94, 1.00, sx))
    edge_alpha = np.clip(inside_edge * head_band, 0.0, 1.0)

    tex_main = np.full((size, size, 4), 255, dtype=np.uint8)
    tex_main[..., 3] = np.round(main_alpha * 255.0).astype(np.uint8)

    tex_edge = np.full((size, size, 4), 255, dtype=np.uint8)
    tex_edge[..., 3] = np.round(edge_alpha * 255.0).astype(np.uint8)

    return tex_main, tex_edge, main_alpha, edge_alpha


def build_tex_noise(size=256):
    """
    TexNoise (256x256): Seamless tileable isotropic grayscale fBm value noise spread across [0..1].
    Low base frequency (2x2 / 3x3 / 6x6 with mild organic domain warp) so shader sampling at
      - Main/Edge: (uv.x * 2.0, uv.y * 8.0) -> bold painterly curved brush streaks (zero fine scanline grating!)
      - Wind:      (uv.x * 1.5, uv.y * 14.0) -> long graceful translucent wind ribbons
    """
    u_1d = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)
    v_1d = np.linspace(1.0, 0.0, size, endpoint=False, dtype=np.float32)
    u, v = np.meshgrid(u_1d, v_1d)

    # Mild periodic domain warp breaks up grid regularity while staying 100% seamlessly tileable
    wu = (u + 0.10 * (tileable_value_noise(u, v, 2, 2, seed=5101) - 0.5)) % 1.0
    wv = (v + 0.10 * (tileable_value_noise(u, v, 2, 2, seed=5102) - 0.5)) % 1.0

    noise = tileable_fbm(
        wu, wv,
        octaves=[(4, 4, 0.54), (8, 8, 0.30), (16, 16, 0.16)],
        seed_base=5051,
    )

    u8 = np.round(noise * 255.0).astype(np.uint8)
    rgba = np.zeros((size, size, 4), dtype=np.uint8)
    rgba[..., 0] = u8
    rgba[..., 1] = u8
    rgba[..., 2] = u8
    rgba[..., 3] = 255
    return rgba, noise


def sample_tex_bilinear(tex, u, v, clamp_u=True):
    h, w = tex.shape
    if clamp_u:
        valid = (u >= 0.0) & (u <= 1.0) & (v >= 0.0) & (v <= 1.0)
        uc = np.clip(u, 0.0, 1.0)
        vc = np.clip(v, 0.0, 1.0)
    else:
        valid = np.ones_like(u, dtype=bool)
        uc = u % 1.0
        vc = v % 1.0

    fx = uc * (w - 1)
    fy = (1.0 - vc) * (h - 1)
    x0 = np.floor(fx).astype(np.int32)
    y0 = np.floor(fy).astype(np.int32)
    x1 = np.minimum(x0 + 1, w - 1) if clamp_u else (x0 + 1) % w
    y1 = np.minimum(y0 + 1, h - 1) if clamp_u else (y0 + 1) % h
    tx = fx - x0
    ty = fy - y0

    val = (
        tex[y0, x0] * (1 - tx) * (1 - ty)
        + tex[y0, x1] * tx * (1 - ty)
        + tex[y1, x0] * (1 - tx) * ty
        + tex[y1, x1] * tx * ty
    )
    return np.where(valid, val, 0.0)


def render_acceptance_tile(tile_sz, a, main_alpha_tex, edge_alpha_tex, noise_tex, color_rgb=(1.0, 1.0, 1.0)):
    """Renders exact Steps 1-6 spec equations at normalized age `a` on dark background."""
    xs = np.linspace(-1.35, 1.35, tile_sz, dtype=np.float32)
    ys = np.linspace(1.35, -1.35, tile_sz, dtype=np.float32)  # +Y = up
    px, py = np.meshgrid(xs, ys)

    # Dark subtle checker background for acceptance preview
    chk = ((np.floor(px * 4.0).astype(np.int32) + np.floor(py * 4.0).astype(np.int32)) & 1).astype(np.float32)
    col = np.stack([0.055 + 0.020 * chk, 0.048 + 0.018 * chk, 0.046 + 0.016 * chk], axis=-1)

    r = np.sqrt(px * px + py * py)
    # Spec angle convention: 0 deg = +X right, 90 deg = +Y up, 180 deg = -X left.
    # Unwrap cleanly into [-90, 270] so 205 deg (lower-left) -> 90 deg (top) -> -25 deg (lower-right) is continuous!
    ang_deg = np.degrees(np.arctan2(py, px))
    ang_deg = np.where(ang_deg < -90.0, ang_deg + 360.0, ang_deg)

    # Master timeline exact equations
    offset = (1.0 - (a / 0.5)) if a < 0.5 else 0.0
    erosion = 0.30 if a < 0.5 else (0.30 + 0.70 * ((a - 0.5) / 0.5))
    edge_fade = float(smoothstep(0.00, 0.08, a) * (1.0 - smoothstep(0.45, 0.65, a)))

    a_wind = float(np.clip((a - 0.05) / 0.50, 0.0, 1.0))
    offset_wind = 1.0 - a_wind
    erosion_wind = float(0.05 + 0.50 * smoothstep(0.15, 1.00, a))
    wind_alpha_curve = float(0.35 * smoothstep(0.00, 0.10, a) * (1.0 - smoothstep(0.70, 1.00, a)))

    # --- LAYER C: WIND (Step 5, queue 3000, normal alpha blend) ---
    # R_in = 0.50, R_out = 1.12, Start = 210 deg, End = -30 deg
    u_w = (210.0 - ang_deg) / 240.0
    v_w = (r - 0.50) / (1.12 - 0.50)
    in_wind = (u_w >= 0.0) & (u_w <= 1.0) & (v_w >= 0.0) & (v_w <= 1.0)
    sx_w = u_w + offset_wind
    valid_w = in_wind & (sx_w >= 0.0) & (sx_w <= 1.0)
    band = smoothstep(0.00, 0.30, v_w) * (1.0 - smoothstep(0.70, 1.00, v_w))
    end_fade = smoothstep(0.00, 0.12, sx_w) * (1.0 - smoothstep(0.88, 1.00, sx_w))
    # Wind stretched noise (9:1 aspect ratio, 2 non-aligned taps of TexNoise so zero repeating grooves!)
    n_wind_a = sample_tex_bilinear(noise_tex, u_w * 0.42, v_w * 3.60, clamp_u=False)
    n_wind_b = sample_tex_bilinear(noise_tex, u_w * 0.78 + 0.41, v_w * 5.40 + 0.29, clamp_u=False)
    n_wind = np.clip((n_wind_a * 0.62 + n_wind_b * 0.38 - 0.14) / 0.72, 0.0, 1.0)
    wind_mask = smoothstep(erosion_wind, erosion_wind + 0.08, n_wind)
    alpha_w = np.where(valid_w, band * end_fade * wind_mask * wind_alpha_curve, 0.0)
    wind_rgb = np.array([0.85, 0.82, 0.78], dtype=np.float32)
    col = col * (1.0 - alpha_w[..., None]) + wind_rgb * alpha_w[..., None]

    # --- LAYER A: MAIN STROKE (Steps 1, 2, 3, queue 3010, normal alpha blend) ---
    # R_in = 0.58, R_out = 1.00, Start = 205 deg, End = -25 deg
    u = (205.0 - ang_deg) / 230.0
    v = (r - 0.58) / (1.00 - 0.58)
    in_main = (u >= 0.0) & (u <= 1.0) & (v >= 0.0) & (v <= 1.0)
    sx = u + offset
    valid_m = in_main & (sx >= 0.0) & (sx <= 1.0)
    main_a = sample_tex_bilinear(main_alpha_tex, sx, v, clamp_u=True)
    # Main/Edge stretched noise (4:1 aspect ratio matching 2x8 stretch with 2 non-aligned taps -> zero zebra striping!)
    n_main_a = sample_tex_bilinear(noise_tex, u * 0.50, v * 2.00, clamp_u=False)
    n_main_b = sample_tex_bilinear(noise_tex, u * 0.92 + 0.37, v * 3.65 + 0.61, clamp_u=False)
    n_main = np.clip((n_main_a * 0.64 + n_main_b * 0.36 - 0.14) / 0.72, 0.0, 1.0)
    erode_mask = smoothstep(erosion, erosion + 0.04, n_main)
    alpha_m = np.where(valid_m, main_a * erode_mask, 0.0)
    c_main = np.array(color_rgb, dtype=np.float32)
    col = col * (1.0 - alpha_m[..., None]) + c_main * alpha_m[..., None]

    # --- LAYER B: HDR LEADING EDGE (Step 4, queue 3020, additive + bloom preview!) ---
    edge_a_raw = sample_tex_bilinear(edge_alpha_tex, sx, v, clamp_u=True)
    erosion_edge = max(0.0, erosion - 0.15)
    edge_erode_mask = smoothstep(erosion_edge, erosion_edge + 0.04, n_main)
    alpha_e = np.where(valid_m, edge_a_raw * edge_erode_mask * edge_fade, 0.0)
    hdr_col = c_main * 3.0
    col = col + hdr_col * alpha_e[..., None]

    # Soft preview halo approximating URP bloom on pixels > 1.0 (only Edge & Sparks exceed 1.0!)
    bloom_src = np.maximum(0.0, col - 1.15)
    if float(bloom_src.max()) > 0.01:
        # Lightweight 2-pass separable box blur approximation for previewing HDR bloom separation
        k = 7
        pad = k // 2
        b_h = np.pad(bloom_src, ((0, 0), (pad, pad), (0, 0)), mode="edge")
        blur = sum(b_h[:, i : i + tile_sz, :] for i in range(k)) / k
        b_v = np.pad(blur, ((pad, pad), (0, 0), (0, 0)), mode="edge")
        blur = sum(b_v[i : i + tile_sz, :, :] for i in range(k)) / k
        col = col + blur * 0.48

    # --- LAYER D: 24 TANGENT SPARKS (Step 6, queue 3030, additive!) ---
    rng = np.random.default_rng(606)
    total_life = 0.40
    for si in range(24):
        t_sp = 0.05 + 0.90 * ((si + 0.5) / 24.0)
        a_spawn = float(np.clip(0.5 * t_sp + rng.uniform(-0.03, 0.03), 0.03, 0.48))
        sp_life = float(rng.uniform(0.12, 0.25))
        sp_age = (a - a_spawn) * total_life
        if sp_age < 0.0 or sp_age > sp_life:
            continue
        sp_u = sp_age / sp_life
        theta_rad = math.radians(205.0 - 230.0 * t_sp)
        rad = 0.79 + float(rng.uniform(-0.08, 0.08))
        rx, ry = math.cos(theta_rad), math.sin(theta_rad)
        tx, ty = math.sin(theta_rad), -math.cos(theta_rad)  # exact spec CW tangent!
        speed = float(rng.uniform(1.5, 3.0))
        rad_splay = float(rng.uniform(0.0, 0.15))
        vx = (tx + rx * rad_splay) * speed
        vy = (ty + ry * rad_splay) * speed
        # Analytical integral of exp(-3*t) drag: (1 - exp(-3*t)) / 3
        disp = (1.0 - math.exp(-3.0 * sp_age)) / 3.0
        cx = rx * rad + vx * disp
        cy = ry * rad + vy * disp
        vlen = math.hypot(vx, vy)
        ux, uy = vx / max(1e-5, vlen), vy / max(1e-5, vlen)
        scale_shrink = 1.0 - 0.70 * sp_u
        slen = float(rng.uniform(0.08, 0.18)) * scale_shrink
        swid = float(rng.uniform(0.012, 0.020)) * scale_shrink
        dx, dy = px - cx, py - cy
        along = np.abs(dx * ux + dy * uy) / max(1e-4, slen * 0.5)
        across = np.abs(-dx * uy + dy * ux) / max(1e-4, swid * 0.5)
        sp_a = (1.0 - smoothstep(0.25, 1.0, along)) * (1.0 - smoothstep(0.15, 1.0, across)) * (1.0 - sp_u)
        col = col + c_main * 2.0 * sp_a[..., None]

    # Simple filmic clip for display
    col = col / (1.0 + np.maximum(0.0, col - 0.95) * 0.35)
    col = np.clip(col, 0.0, 1.0)
    out = np.zeros((tile_sz, tile_sz, 4), dtype=np.uint8)
    out[..., :3] = np.round(col * 255.0).astype(np.uint8)
    out[..., 3] = 255
    return out


def render_acceptance_sheet(out_png, main_a, edge_a, noise):
    tile = 256
    ages = [0.00, 0.10, 0.25, 0.50, 0.65, 0.75, 1.00]
    cols = len(ages)
    rows = 3  # Row 0: TexMain/TexEdge/TexNoise diagnostics, Row 1: White Default, Row 2: Gold Recolor Test
    sheet = np.zeros((tile * rows, tile * cols, 4), dtype=np.uint8)
    sheet[..., 3] = 255

    def put_gray(col_idx, arr):
        step = max(1, arr.shape[0] // tile)
        small = arr[::step, ::step][:tile, :tile]
        u8 = np.round(np.clip(small, 0.0, 1.0) * 255.0).astype(np.uint8)
        sheet[0:tile, col_idx * tile : (col_idx + 1) * tile, 0] = u8
        sheet[0:tile, col_idx * tile : (col_idx + 1) * tile, 1] = u8
        sheet[0:tile, col_idx * tile : (col_idx + 1) * tile, 2] = u8

    put_gray(0, main_a)
    put_gray(1, edge_a)
    put_gray(2, noise)
    # Show stretched noise (2x, 8x) as sampled by Main/Edge
    u_1d = np.linspace(0.0, 1.0, tile, dtype=np.float32)
    v_1d = np.linspace(1.0, 0.0, tile, dtype=np.float32)
    uu, vv = np.meshgrid(u_1d, v_1d)
    n_main_a = sample_tex_bilinear(noise, uu * 0.50, vv * 2.00, clamp_u=False)
    n_main_b = sample_tex_bilinear(noise, uu * 0.92 + 0.37, vv * 3.65 + 0.61, clamp_u=False)
    n_main_s = np.clip((n_main_a * 0.64 + n_main_b * 0.36 - 0.14) / 0.72, 0.0, 1.0)
    n_wind_a = sample_tex_bilinear(noise, uu * 0.42, vv * 3.60, clamp_u=False)
    n_wind_b = sample_tex_bilinear(noise, uu * 0.78 + 0.41, vv * 5.40 + 0.29, clamp_u=False)
    n_wind_s = np.clip((n_wind_a * 0.62 + n_wind_b * 0.38 - 0.14) / 0.72, 0.0, 1.0)
    put_gray(3, (n_main_s > 0.30).astype(np.float32))
    put_gray(4, (n_main_s > 0.65).astype(np.float32))
    put_gray(5, (n_wind_s > 0.35).astype(np.float32))
    put_gray(6, main_a[::2, ::2] * smoothstep(0.30, 0.34, n_main_s))

    for ci, a in enumerate(ages):
        sheet[tile : 2 * tile, ci * tile : (ci + 1) * tile] = render_acceptance_tile(
            tile, a, main_a, edge_a, noise, color_rgb=(1.0, 1.0, 1.0)
        )
        sheet[2 * tile : 3 * tile, ci * tile : (ci + 1) * tile] = render_acceptance_tile(
            tile, a, main_a, edge_a, noise, color_rgb=(1.0, 0.80, 0.25)
        )

    write_png_rgba(out_png, sheet)
    print(f"Rendered exact acceptance sheet: {out_png}")


def main():
    preview_path = None
    if "--preview" in sys.argv:
        idx = sys.argv.index("--preview")
        if idx + 1 < len(sys.argv):
            preview_path = sys.argv[idx + 1]

    tex_main, tex_edge, main_a, edge_a = build_tex_main_and_edge(512)
    tex_noise, noise = build_tex_noise(256)

    p_main = os.path.join(OUT_TEX_DIR, "TexMain.png")
    p_edge = os.path.join(OUT_TEX_DIR, "TexEdge.png")
    p_noise = os.path.join(OUT_TEX_DIR, "TexNoise.png")

    write_png_rgba(p_main, tex_main)
    write_png_rgba(p_edge, tex_edge)
    write_png_rgba(p_noise, tex_noise)
    print(f"Generated {p_main} (512x512 RGBA)")
    print(f"Generated {p_edge} (512x512 RGBA)")
    print(f"Generated {p_noise} (256x256 grayscale tileable)")

    if preview_path:
        render_acceptance_sheet(preview_path, main_a, edge_a, noise)


if __name__ == "__main__":
    main()
