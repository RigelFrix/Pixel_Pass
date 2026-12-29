"""Bake stroke, flare, floating shards and glow into linear RGBA. Requires numpy and Pillow."""
from pathlib import Path

import numpy as np
from PIL import Image


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def bake():
    rng = np.random.default_rng(9686)
    rand = rng.uniform
    # x is the distance behind the moving tip in fractions of the 230 degree arc.
    # d is depth from the outer cutting edge in fractions of the visible radius.
    x = np.linspace(0, 1, 1024, dtype=np.float32)[None, :]
    d = np.linspace(-0.1, 0.6, 256, dtype=np.float32)[:, None]
    paint = np.zeros((256, 1024), dtype=np.float32)
    flare = np.zeros_like(paint)
    shards = np.zeros_like(paint)

    # Successively finer tufts. Each filament converges into the point but
    # the trailing ends splay outward, with valleys of exposed ground between them.
    for count, thickness, density in [(38, 0.036, 0.40), (120, 0.011, 0.30), (390, 0.0032, 0.38)]:
        for _ in range(count):
            lane = rand() ** 1.35
            start = 0.145 * lane ** 1.45 + rand(-0.022, 0.09)
            end = rand(0.48, 0.95) - 0.12 * lane + 0.048 * np.sin(19 * lane)
            t = np.clip((x - start) / (end - start), 0, 1)
            breadth = (4 * t * (1 - t)) ** 0.78
            center = lane * (0.355 + 0.105 * x) + 0.009 * np.sin(14 * lane + 5 * x)
            center += rand(-0.077, 0.054) * t ** 2 + rand(-0.018, 0.018) * np.sin(15 * x + rand(0, 6))
            center *= smooth(-0.018, 0.24, x) ** 0.70
            center += 0.055 * (1 - smooth(0.0, 0.18, x)) + 0.036 * smooth(0.52, 0.90, x)
            width = thickness * rand(0.47, 1.38) * breadth
            ink = np.clip((width - abs(d - center)) / (0.002 + 0.46 * width) + 0.36, 0, 1)
            ink *= breadth * density * rand(0.5, 1.35)
            paint += ink
            flare += ink * np.exp(-((x - rand(0.088, 0.146)) / rand(0.032, 0.090)) ** 2)

    # A near-continuous sharpened lip. Keep the body dense and the dry tail translucent.
    edge = 0.052 * np.exp(-19 * x) + 0.01 * np.sin(x * 13)
    lip = np.exp(-((d - edge) / (0.002 + 0.038 * smooth(0, 0.23, x))) ** 2)
    lip *= smooth(0, 0.06, x) * (1 - smooth(0.25, 0.68, x))
    paint = (1 - np.exp(-paint * 0.76)) * (1 - smooth(0.27, 0.87, x))
    paint = np.maximum(paint, lip)
    flare = np.minimum(1, flare * 1.18 + lip * 0.32)
    glow = np.exp(-((d - 0.12) / 0.18) ** 2) * smooth(0, 0.11, x) * (1 - smooth(0.26, 0.76, x))

    # Shattered arcs have different curvatures, leaving the silhouette of a cut
    # after the solid brush disappears. This channel uses fixed arc coordinates.
    for mid, length, depth, bend, width in [
        (0.14, 0.24, 0.089, -0.082, 0.018), (0.24, 0.095, -0.009, 0.032, 0.013),
        (0.32, 0.19, 0.128, 0.048, 0.021), (0.19, 0.17, 0.256, 0.068, 0.012),
        (0.41, 0.10, 0.206, -0.047, 0.017), (0.28, 0.09, 0.335, 0.076, 0.012),
    ]:
        along = (x - mid) * 2 / length
        profile = np.maximum(0, 1 - along ** 2)
        dist = d - depth - bend * along - 0.04 * along ** 2
        shards += profile * np.exp(-(dist / (width * profile + 0.001)) ** 2)
        shards += 0.25 * profile * np.exp(-(dist / 0.058) ** 2)
    for _ in range(95):
        along = (x - rand(0.055, 0.51)) / rand(0.002, 0.035)
        dist = d - rand(0.005, 0.37) - rand(-0.035, 0.035) * along
        shards += rand(0.1, 0.82) * np.maximum(0, 1 - along ** 2 - (dist / rand(0.002, 0.013)) ** 2)

    data = np.stack((paint, flare, shards, glow), axis=2)
    return np.rint(np.clip(data, 0, 1) * 255).astype(np.uint8)


if __name__ == "__main__":
    root = Path(__file__).resolve().parents[1]
    Image.fromarray(bake()).save(root / "Assets/Textures/VFX/GildedBrush.png")
