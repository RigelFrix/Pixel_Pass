"""
Authors the 4 crisp 512x512 RGBA PNG textures for Pixel_Pass's reusable Anime Impact Shockwave VFX
(inspired by ParticleFX Studio's Impact Shockwave layer breakdown):
  1. T_Impact_SoftGlow.png    -- Smooth radial flash / hot-core glow (zero quad-edge clipping)
  2. T_Impact_TaperedLine.png -- Crisp forward-head, back-tapered anime speed streak (U=0 head -> U=1 tail)
  3. T_Impact_Shard.png       -- Crisp angular anime diamond/kite debris chip
  4. T_Impact_Twinkle.png     -- Concave 4-point anime star sparkle with bright core glint

Usage: python Tools/author-impact-shockwave-textures.py
"""
import math
import os
import numpy as np
from PIL import Image

OUT_DIR = os.path.join("Assets", "VFX", "ImpactShockwave", "Textures")
SIZE = 512


def save_rgba(filename, alpha_01, rgb_01=None):
    os.makedirs(OUT_DIR, exist_ok=True)
    a = np.clip(alpha_01, 0.0, 1.0)
    if rgb_01 is None:
        r = g = b = np.ones_like(a)
    else:
        r, g, b = [np.clip(c, 0.0, 1.0) for c in rgb_01]
    rgba = np.stack([r, g, b, a], axis=-1)
    img = Image.fromarray((rgba * 255.0 + 0.5).astype(np.uint8), mode="RGBA")
    out_path = os.path.join(OUT_DIR, filename)
    img.save(out_path)
    print(f"[ImpactShockwave] Wrote {out_path} ({SIZE}x{SIZE})")


def smoothstep(edge0, edge1, x):
    t = np.clip((x - edge0) / np.maximum(1e-6, edge1 - edge0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def make_soft_glow():
    lin = np.linspace(-1.0, 1.0, SIZE, dtype=np.float32)
    x, y = np.meshgrid(lin, lin)
    r = np.sqrt(x * x + y * y)
    core = np.exp(-5.4 * (r ** 2))
    halo = np.exp(-2.6 * (r ** 2)) * 0.55
    edge_kill = 1.0 - smoothstep(0.76, 0.98, r)
    alpha = np.clip((core + halo) * edge_kill, 0.0, 1.0)
    save_rgba("T_Impact_SoftGlow.png", alpha)


def make_tapered_line():
    # Unity ParticleSystemRenderMode.Stretch stretches along U: U=0 leading head, U=1 trailing tail!
    u = np.linspace(0.0, 1.0, SIZE, dtype=np.float32)
    v = np.linspace(-1.0, 1.0, SIZE, dtype=np.float32)
    U, V = np.meshgrid(u, v)

    # Sharp anime spearhead at U=0.04..0.16, smoothly tapering backward to razor tip at U=0.96
    head_ramp = smoothstep(0.02, 0.11, U)
    tail_taper = np.power(np.clip(1.0 - (U - 0.10) / 0.88, 0.0, 1.0), 1.45)
    half_width = (0.04 + 0.24 * head_ramp * tail_taper) * (1.0 - smoothstep(0.92, 0.99, U))

    dist_v = np.abs(V)
    # Crisp core spine with soft anti-aliased edge
    edge_mask = 1.0 - smoothstep(np.maximum(0.004, half_width * 0.45), np.maximum(0.012, half_width), dist_v)
    len_fade = head_ramp * np.power(np.clip(1.0 - np.maximum(0.0, U - 0.14) / 0.84, 0.0, 1.0), 0.65)
    alpha = np.clip(edge_mask * len_fade, 0.0, 1.0)
    save_rgba("T_Impact_TaperedLine.png", alpha)


def make_shard():
    # Crisp asymmetric anime diamond/kite debris chip (hard graphic silhouette)
    lin = np.linspace(-1.0, 1.0, SIZE, dtype=np.float32)
    x, y = np.meshgrid(lin, lin)

    # Polygon vertices (counter-clockwise) in [-1, 1] space
    verts = np.array([
        [ 0.00,  0.84],
        [ 0.34,  0.14],
        [ 0.16, -0.78],
        [-0.14, -0.64],
        [-0.38,  0.08],
    ], dtype=np.float32)

    # Signed distance to convex polygon (negative inside)
    max_edge_d = np.full_like(x, -10.0)
    n = len(verts)
    for i in range(n):
        a = verts[i]
        b = verts[(i + 1) % n]
        e = b - a
        # Outward normal for clockwise/ccw check: compute outward pointing away from origin
        nrm = np.array([e[1], -e[0]], dtype=np.float32)
        nrm /= max(1e-6, math.hypot(float(nrm[0]), float(nrm[1])))
        if np.dot(nrm, a) < 0.0:
            nrm = -nrm
        d = (x - a[0]) * nrm[0] + (y - a[1]) * nrm[1]
        max_edge_d = np.maximum(max_edge_d, d)

    # Sharp anti-aliased cel shard (~3px feather)
    alpha = 1.0 - smoothstep(-0.018, 0.018, max_edge_d)
    # Subtle facet luminance modulation inside shard so it catches specular pop
    facet = 0.88 + 0.12 * smoothstep(-0.35, 0.25, x * 0.7 + y * 0.5)
    save_rgba("T_Impact_Shard.png", alpha, (facet, facet, facet))


def make_twinkle():
    # Iconic 4-point concave anime star sparkle
    lin = np.linspace(-1.0, 1.0, SIZE, dtype=np.float32)
    x, y = np.meshgrid(lin, lin)
    ax = np.abs(x)
    ay = np.abs(y)
    r = np.sqrt(x * x + y * y)

    # Astroid concave 4-point rays (horizontal + vertical needles)
    astroid = np.power(ax + 1e-6, 0.48) + np.power(ay + 1e-6, 0.48)
    star_body = 1.0 - smoothstep(0.68, 0.94, astroid)

    # Sharp cross spikes extending further cleanly
    spike_h = np.exp(-np.power(ay / np.maximum(0.018, 0.14 * (1.0 - ax * 0.92)), 2.0)) * (1.0 - smoothstep(0.65, 0.95, ax))
    spike_v = np.exp(-np.power(ax / np.maximum(0.018, 0.14 * (1.0 - ay * 0.92)), 2.0)) * (1.0 - smoothstep(0.65, 0.95, ay))
    center_core = np.exp(-16.0 * (r ** 2))

    edge_kill = 1.0 - smoothstep(0.84, 0.98, r)
    alpha = np.clip(np.maximum(star_body, np.maximum(spike_h, spike_v) * 0.85) + center_core * 0.75, 0.0, 1.0) * edge_kill
    save_rgba("T_Impact_Twinkle.png", alpha)


if __name__ == "__main__":
    make_soft_glow()
    make_tapered_line()
    make_shard()
    make_twinkle()
    print("[ImpactShockwave] All 4 textures authored successfully.")
