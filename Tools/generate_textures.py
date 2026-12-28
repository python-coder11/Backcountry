#!/usr/bin/env python3
"""Generate seamless, high-resolution PBR textures for Backcountry v0.3.

All textures are deterministically generated with NumPy and Pillow (100% original,
zero third-party licensing dependencies) and saved to Assets/Backcountry/Art/Textures/.
"""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "Assets/Backcountry/Art/Textures"
OUT.mkdir(parents=True, exist_ok=True)


def tileable_value_noise(size: int, grid: int, rng: np.random.Generator) -> np.ndarray:
    """Smooth tileable bicubic/Hermite value noise of shape (size, size) in [0, 1]."""
    g = rng.random((grid, grid), dtype=np.float32)
    coords = np.linspace(0, grid, size, endpoint=False, dtype=np.float32)
    ix = np.floor(coords).astype(np.int32)
    fx = coords - ix
    ux = fx * fx * (3.0 - 2.0 * fx)
    ix0 = ix % grid
    ix1 = (ix + 1) % grid

    y0 = ix0[:, None]
    y1 = ix1[:, None]
    x0 = ix0[None, :]
    x1 = ix1[None, :]
    wy = ux[:, None]
    wx = ux[None, :]

    c00 = g[y0, x0]
    c10 = g[y0, x1]
    c01 = g[y1, x0]
    c11 = g[y1, x1]
    return (c00 * (1 - wx) + c10 * wx) * (1 - wy) + (c01 * (1 - wx) + c11 * wx) * wy


def tileable_fbm(size: int, base_grid: int, octaves: int, persistence: float,
                 seed: int, stretch_y: float = 1.0) -> np.ndarray:
    rng = np.random.default_rng(seed)
    acc = np.zeros((size, size), dtype=np.float32)
    amp = 1.0
    total = 0.0
    for o in range(octaves):
        gx = min(size, max(2, int(base_grid * (2 ** o))))
        gy = min(size, max(2, int(round(gx * stretch_y))))
        # Separate axis interpolation when anisotropic
        g = rng.random((gy, gx), dtype=np.float32)
        cy = np.linspace(0, gy, size, endpoint=False, dtype=np.float32)
        cx = np.linspace(0, gx, size, endpoint=False, dtype=np.float32)
        iy = np.floor(cy).astype(np.int32)
        ix = np.floor(cx).astype(np.int32)
        fy = cy - iy
        fx = cx - ix
        wy = (fy * fy * (3.0 - 2.0 * fy))[:, None]
        wx = (fx * fx * (3.0 - 2.0 * fx))[None, :]
        y0, y1 = (iy % gy)[:, None], ((iy + 1) % gy)[:, None]
        x0, x1 = (ix % gx)[None, :], ((ix + 1) % gx)[None, :]
        n = (g[y0, x0] * (1 - wx) + g[y0, x1] * wx) * (1 - wy) + (
            g[y1, x0] * (1 - wx) + g[y1, x1] * wx) * wy
        acc += n * amp
        total += amp
        amp *= persistence
    return acc / total


def tileable_voronoi(size: int, cells: int, seed: int) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """Return (f1, f2 - f1 edge distance, cell_id) on a periodic [0, 1)^2 domain."""
    rng = np.random.default_rng(seed)
    pts_y = (np.arange(cells)[:, None] + rng.uniform(0.15, 0.85, (cells, cells))) / cells
    pts_x = (np.arange(cells)[None, :] + rng.uniform(0.15, 0.85, (cells, cells))) / cells
    cell_val = rng.random((cells, cells), dtype=np.float32)

    ys = np.linspace(0, 1, size, endpoint=False, dtype=np.float32)
    xs = np.linspace(0, 1, size, endpoint=False, dtype=np.float32)
    gy, gx = np.meshgrid(ys, xs, indexing="ij")
    cy = np.floor(gy * cells).astype(np.int32)
    cx = np.floor(gx * cells).astype(np.int32)

    d1 = np.full((size, size), 1e9, dtype=np.float32)
    d2 = np.full((size, size), 1e9, dtype=np.float32)
    cid = np.zeros((size, size), dtype=np.float32)

    for oy in (-1, 0, 1):
        for ox in (-1, 0, 1):
            ny = (cy + oy) % cells
            nx = (cx + ox) % cells
            py = pts_y[ny, nx]
            px = pts_x[ny, nx]
            dy = gy - py
            dx = gx - px
            dy -= np.round(dy)
            dx -= np.round(dx)
            dist = np.sqrt(dx * dx + dy * dy)
            closer = dist < d1
            d2 = np.where(closer, d1, np.minimum(d2, dist))
            d1 = np.where(closer, dist, d1)
            cid = np.where(closer, cell_val[ny, nx], cid)

    scale = float(cells)
    return d1 * scale, (d2 - d1) * scale, cid


def height_to_normal(height: np.ndarray, strength: float = 2.0) -> np.ndarray:
    """Convert periodic heightmap in [0, 1] to uint8 tangent-space normal RGB."""
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    nx = -dx
    ny = -dy
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz)
    rgb = np.stack([(nx * inv_len) * 0.5 + 0.5,
                    (ny * inv_len) * 0.5 + 0.5,
                    (nz * inv_len) * 0.5 + 0.5], axis=-1)
    return np.clip(rgb * 255.0, 0, 255).astype(np.uint8)


def save_rgb(arr: np.ndarray, name: str):
    Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGB").save(OUT / name, optimize=True)
    print(f"Wrote {name} ({arr.shape[1]}x{arr.shape[0]})")


def save_rgba(arr: np.ndarray, name: str):
    Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), mode="RGBA").save(OUT / name, optimize=True)
    print(f"Wrote {name} ({arr.shape[1]}x{arr.shape[0]} RGBA)")


def dilate_rgb_by_alpha(rgba: np.ndarray, iterations: int = 10) -> np.ndarray:
    """Bleed opaque edge colors into transparent pixels to prevent mipmap halos."""
    out = rgba.astype(np.float32).copy()
    mask = out[:, :, 3] > 20
    rgb = out[:, :, :3]
    for _ in range(iterations):
        # Average valid 4-neighbors into invalid pixels
        valid = mask.astype(np.float32)
        acc_rgb = np.zeros_like(rgb)
        acc_w = np.zeros_like(valid)
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, 1), (-1, 1), (1, -1)):
            sv = np.roll(np.roll(valid, dy, axis=0), dx, axis=1)
            sr = np.roll(np.roll(rgb, dy, axis=0), dx, axis=1)
            acc_rgb += sr * sv[:, :, None]
            acc_w += sv
        fill = (~mask) & (acc_w > 0)
        rgb[fill] = acc_rgb[fill] / acc_w[fill, None]
        mask = mask | fill
    out[:, :, :3] = rgb
    return np.clip(out, 0, 255).astype(np.uint8)


def generate_snow_textures():
    # 1. SnowMicroNormal (512): crisp fine granular snow crystals + delicate wind micro-ripples
    size = 512
    grain = tileable_fbm(size, 32, 4, 0.62, seed=101)
    fine = tileable_fbm(size, 96, 3, 0.55, seed=102)
    ripple = tileable_fbm(size, 12, 3, 0.5, seed=103, stretch_y=0.35)
    h_micro = 0.42 * grain + 0.33 * fine + 0.25 * ripple
    save_rgb(height_to_normal(h_micro, strength=5.5), "SnowMicroNormal.png")

    # 2. SnowMacroNormal (1024): wind-carved sastrugi & soft undulating alpine drifts
    size = 1024
    warp_x = tileable_fbm(size, 6, 3, 0.5, seed=201) - 0.5
    warp_y = tileable_fbm(size, 6, 3, 0.5, seed=202) - 0.5
    base = tileable_fbm(size, 8, 5, 0.54, seed=203, stretch_y=0.45)
    # Domain warp to create sinuous wind-scoured sastrugi ridges
    ys, xs = np.meshgrid(np.arange(size), np.arange(size), indexing="ij")
    wy = (ys + warp_y * 75.0).astype(np.int32) % size
    wx = (xs + warp_x * 45.0).astype(np.int32) % size
    warped = base[wy, wx]
    # Soft ridged wind scoops
    sastrugi = 1.0 - np.abs(warped * 2.0 - 1.0)
    sastrugi = np.power(sastrugi, 1.35)
    pillow = tileable_fbm(size, 4, 4, 0.52, seed=204)
    h_macro = 0.62 * sastrugi + 0.38 * pillow
    save_rgb(height_to_normal(h_macro, strength=7.5), "SnowMacroNormal.png")

    # 3. CorduroyNormal (512): authentic ski groomer corduroy ribs + pressed snow micro-grain
    size = 512
    xs = np.linspace(0, 1, size, endpoint=False, dtype=np.float32)
    # 12 groomer ribs across tile width (~1.5m tile => ~12.5cm rib pitch)
    phase = xs[None, :] * 12.0 * 2.0 * np.pi
    # Asymmetric slight wobble along trail direction
    wobble = (tileable_fbm(size, 4, 3, 0.5, seed=301, stretch_y=0.25) - 0.5) * 0.28
    # Sharp comb crest + slightly rounded trough (more realistic than pure sine)
    wave = np.cos(phase + wobble)
    rib = 0.55 * wave + 0.16 * np.cos(2.0 * (phase + wobble))
    rib = (rib - rib.min()) / (rib.max() - rib.min() + 1e-6)
    grain = tileable_fbm(size, 48, 3, 0.58, seed=302)
    h_cord = 0.78 * rib + 0.22 * grain
    save_rgb(height_to_normal(h_cord, strength=6.5), "CorduroyNormal.png")

    # 4. IceNormal (512): wind-glazed hardpack + ski-edge scrape chatter lines
    size = 512
    glaze = tileable_fbm(size, 6, 4, 0.5, seed=401)
    scrapes1 = tileable_fbm(size, 18, 4, 0.55, seed=402, stretch_y=0.14)
    scrapes2 = tileable_fbm(size, 24, 3, 0.52, seed=403, stretch_y=0.22)
    # Rotate/shear scrapes2 slightly via integer roll per row
    ys = np.arange(size)
    xs = np.arange(size)
    shear_x = (xs[None, :] + (ys[:, None] // 2)) % size
    scrapes2_s = scrapes2[ys[:, None], shear_x]
    h_ice = 0.48 * glaze + 0.30 * scrapes1 + 0.22 * scrapes2_s
    save_rgb(height_to_normal(h_ice, strength=4.2), "IceNormal.png")

    # 5. SnowSparkleNoise (256): random crystal micro-facet directions in RGB + phase in A
    size = 256
    rng = np.random.default_rng(501)
    theta = rng.uniform(0, 2 * np.pi, (size, size)).astype(np.float32)
    # Mostly upward-biased random facets for realistic grazing + direct glints
    z = rng.uniform(0.35, 1.0, (size, size)).astype(np.float32)
    r = np.sqrt(np.maximum(0.0, 1.0 - z * z))
    nx = r * np.cos(theta)
    ny = r * np.sin(theta)
    phase = rng.uniform(0, 1, (size, size)).astype(np.float32)
    rgba = np.stack([nx * 0.5 + 0.5, ny * 0.5 + 0.5, z * 0.5 + 0.5, phase], axis=-1) * 255.0
    save_rgba(rgba, "SnowSparkleNoise.png")


def generate_alpine_rock():
    """High-alpine fractured granite/gneiss albedo + normal (1024x1024 seamless).

    Uses domain-warped anisotropic strata, ridged multifractal cleavage planes, and
    irregular mineral grain to avoid cobblestone/Voronoi polygon artifacts.
    """
    size = 1024
    # Strong multi-scale domain warp to break all regularity
    wx = tileable_fbm(size, 6, 4, 0.55, seed=611) - 0.5
    wy = tileable_fbm(size, 6, 4, 0.55, seed=612) - 0.5
    ys, xs = np.meshgrid(np.arange(size), np.arange(size), indexing="ij")

    def warp_field(field: np.ndarray, amp_x: float, amp_y: float) -> np.ndarray:
        sy = (ys + wy * amp_y).astype(np.int32) % size
        sx = (xs + wx * amp_x).astype(np.int32) % size
        return field[sy, sx]

    # Stratified diagonal alpine gneiss ledges + intersecting vertical fracture fissures
    strata_raw = tileable_fbm(size, 7, 5, 0.56, seed=613, stretch_y=3.2)
    strata = warp_field(strata_raw, 95.0, 48.0)
    ledge = 1.0 - np.abs(strata * 2.0 - 1.0)
    ledge = np.power(ledge, 1.6)

    fissure_raw = tileable_fbm(size, 9, 5, 0.58, seed=614, stretch_y=0.35)
    fissure = warp_field(fissure_raw, 65.0, 90.0)
    cracks = np.clip((np.abs(fissure * 2.0 - 1.0) - 0.04) / 0.24, 0.0, 1.0)

    # Secondary ridged crags & fine granite crystal grain
    crags = warp_field(tileable_fbm(size, 14, 5, 0.60, seed=615), 42.0, 42.0)
    crag_ridge = 1.0 - np.abs(crags * 2.0 - 1.0)
    detail = tileable_fbm(size, 32, 5, 0.62, seed=616)
    speckle = tileable_fbm(size, 128, 3, 0.65, seed=617)

    # Combined cliff heightfield with deep irregular crevices and angular facets
    h = (0.36 * ledge + 0.28 * crag_ridge + 0.22 * detail + 0.14 * strata) * (0.45 + 0.55 * cracks)
    h = (h - h.min()) / (h.max() - h.min() + 1e-6)
    save_rgb(height_to_normal(h, strength=16.0), "AlpineRockNormal.png")

    # Photographic high-alpine granite palette (cool charcoal/slate, pale quartz veins, subtle ochre lichen/iron)
    cavity = 0.28 + 0.72 * np.power(np.clip(cracks * (0.5 + 0.5 * h), 0.0, 1.0), 0.7)
    base_lum = 0.14 + 0.28 * (0.45 * strata + 0.35 * crag_ridge + 0.20 * detail) + 0.09 * (speckle - 0.5)
    quartz = np.clip((ledge - 0.68) * 3.0, 0.0, 1.0) * 0.14
    iron = np.clip((crags - 0.56) * 2.2, 0.0, 1.0) * 0.055

    r = (base_lum * 0.92 + quartz * 0.96 + iron * 1.25) * cavity
    g = (base_lum * 0.95 + quartz * 0.97 + iron * 0.80) * cavity
    b = (base_lum * 1.04 + quartz * 1.02 - iron * 0.25) * cavity
    albedo = np.stack([r, g, b], axis=-1) * 255.0
    save_rgb(albedo, "AlpineRockAlbedo.png")


def generate_bark_textures():
    """Deeply furrowed dark alpine spruce/fir bark (512x512 seamless)."""
    size = 512
    f1, edge, cid = tileable_voronoi(size, 14, seed=701)
    # Stretch vertically by tiling vertically stretched fBm
    furrow = tileable_fbm(size, 22, 5, 0.56, seed=702, stretch_y=0.22)
    fine = tileable_fbm(size, 64, 3, 0.6, seed=703)
    plates = np.clip(edge / 0.22, 0.0, 1.0)
    h = 0.55 * furrow + 0.30 * plates + 0.15 * fine
    save_rgb(height_to_normal(h, strength=12.0), "ConiferBarkNormal.png")

    cavity = 0.42 + 0.58 * h
    r = (0.14 + 0.09 * cid + 0.04 * fine) * cavity
    g = (0.10 + 0.06 * cid + 0.03 * fine) * cavity
    b = (0.08 + 0.04 * cid + 0.02 * fine) * cavity
    save_rgb(np.stack([r, g, b], axis=-1) * 255.0, "ConiferBarkAlbedo.png")


def generate_wood_sign_textures():
    """Weathered alpine cedar/larch wood grain (512x512 seamless)."""
    size = 512
    grain = tileable_fbm(size, 8, 5, 0.55, seed=801, stretch_y=0.12)
    rings = np.sin(grain * 28.0) * 0.5 + 0.5
    fine = tileable_fbm(size, 48, 3, 0.55, seed=802, stretch_y=0.15)
    h = 0.65 * rings + 0.35 * fine
    save_rgb(height_to_normal(h, strength=5.0), "WoodSignNormal.png")
    r = 0.34 + 0.14 * rings - 0.05 * fine
    g = 0.24 + 0.10 * rings - 0.04 * fine
    b = 0.16 + 0.07 * rings - 0.03 * fine
    save_rgb(np.stack([r, g, b], axis=-1) * 255.0, "WoodSignAlbedo.png")


def generate_conifer_branch_atlas():
    """Botanical spruce/fir bough atlas (1024x1024 RGBA + Normal + SnowMask).

    Draws a lush, realistic alpine Engelmann spruce / subalpine fir bough spraying
    upward from bottom-center (u=0.5, v=0) toward top (v=1), with woody branching
    twigs and thousands of dense radiating needles, crisp feathery silhouette,
    color-dilated RGB for clean mipmaps, 3D thickness normal map, and organic snow cushion mask.
    """
    size = 1024
    rng = np.random.default_rng(901)

    albedo_img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    height_img = Image.new("L", (size, size), 0)
    snow_img = Image.new("L", (size, size), 0)

    ad = ImageDraw.Draw(albedo_img)
    hd = ImageDraw.Draw(height_img)
    sd = ImageDraw.Draw(snow_img)

    def draw_needle_shoot(x0, y0, x1, y1, width, needle_len, density, shade_bias, snow_prob):
        dx, dy = x1 - x0, y1 - y0
        length = float(np.hypot(dx, dy))
        if length < 4:
            return
        ang = np.arctan2(dy, dx)
        # Draw back-layer needles (darker interior)
        steps = max(8, int(length * density))
        for i in range(steps):
            t = i / max(1, steps - 1)
            bx = x0 + dx * t
            by = y0 + dy * t
            taper = 1.0 - 0.58 * (t ** 1.3)
            for side in (-1, 1):
                for layer in range(2):
                    spread = rng.uniform(0.42, 0.92) * side
                    n_ang = ang + spread + rng.uniform(-0.12, 0.12)
                    n_len = needle_len * taper * rng.uniform(0.72, 1.18) * (0.85 if layer == 0 else 1.0)
                    nx = bx + np.cos(n_ang) * n_len
                    ny = by + np.sin(n_ang) * n_len

                    # Rich realistic alpine spruce/fir needle palette (dark blue-green to forest spruce)
                    val = rng.uniform(0.75, 1.15) * (0.72 if layer == 0 else 1.0) * shade_bias
                    val *= (0.78 + 0.28 * t)  # brighter toward growing tips
                    r = int(np.clip(22 * val + rng.uniform(-4, 5), 8, 68))
                    g = int(np.clip(48 * val + rng.uniform(-6, 8), 16, 108))
                    b = int(np.clip(31 * val + rng.uniform(-5, 6), 12, 74))
                    nw = max(2, int(round(width * rng.uniform(0.85, 1.25))))
                    ad.line([(bx, by), (nx, ny)], fill=(r, g, b, 255), width=nw)
                    h_val = int(np.clip((115 if layer == 0 else 185) + 45 * (1.0 - abs(t - 0.5)), 40, 245))
                    hd.line([(bx, by), (nx, ny)], fill=h_val, width=nw)

                    # Snow settles on central & upper cushions of boughs, tapering near tips
                    if snow_prob > 0 and layer == 1 and rng.random() < snow_prob * (1.0 - 0.35 * t):
                        s_val = int(np.clip(195 + rng.uniform(-35, 55), 110, 255))
                        sd.line([(bx, by), (bx + (nx - bx) * 0.72, by + (ny - by) * 0.72)],
                                fill=s_val, width=nw + 2)

        # Draw woody brown inner stem
        stem_w = max(2, int(round(width * 1.4)))
        ad.line([(x0, y0), (x1, y1)], fill=(66, 48, 34, 255), width=stem_w)
        hd.line([(x0, y0), (x1, y1)], fill=230, width=stem_w)

    # Main central bough spine (bottom-center x=512, y=995 -> top tip x=512, y=42)
    spine_pts = [
        (512, 995), (506, 820), (516, 630), (508, 430), (514, 230), (512, 48)
    ]

    # Build rich hierarchical side boughs (lower wider, upper narrower, natural organic asymmetry)
    bough_specs = []
    num_pairs = 11
    for idx in range(num_pairs):
        t = idx / (num_pairs - 1)  # 0 at base, 1 near tip
        y_base = 935 - t * 795
        x_base = 512 + np.sin(t * 5.0) * 10.0
        # Silhouette envelope: full spruce fan shape
        env = np.sin(np.clip(t * 0.88 + 0.14, 0.0, 1.0) * np.pi) * (1.05 - 0.32 * t)
        for side in (-1, 1):
            reach = (150 + 285 * env) * rng.uniform(0.86, 1.12)
            angle_up = -np.pi * 0.5 + side * rng.uniform(0.58, 0.92) * (1.05 - 0.35 * t)
            x_end = x_base + np.cos(angle_up) * reach
            y_end = y_base + np.sin(angle_up) * reach
            bough_specs.append((x_base, y_base, x_end, y_end, t, side, reach))

    # Draw secondary sub-shoots off each side bough first (for depth)
    for x_b, y_b, x_e, y_e, t, side, reach in bough_specs:
        ang = np.arctan2(y_e - y_b, x_e - x_b)
        sub_count = 4 if reach > 240 else 3
        for s in range(1, sub_count + 1):
            st = s / (sub_count + 0.6)
            sx = x_b + (x_e - x_b) * st
            sy = y_b + (y_e - y_b) * st
            for sub_side in (-1, 1):
                s_ang = ang + sub_side * rng.uniform(0.45, 0.78)
                s_len = reach * (0.42 - 0.16 * st) * rng.uniform(0.75, 1.15)
                ex = np.clip(sx + np.cos(s_ang) * s_len, 22, size - 22)
                ey = np.clip(sy + np.sin(s_ang) * s_len, 22, size - 22)
                draw_needle_shoot(sx, sy, ex, ey,
                                  width=3.2 - 0.8 * t,
                                  needle_len=36 - 10 * t,
                                  density=0.52,
                                  shade_bias=0.88 + 0.18 * st,
                                  snow_prob=0.55)
        # Main side bough shoot
        draw_needle_shoot(x_b, y_b, np.clip(x_e, 20, size - 20), np.clip(y_e, 20, size - 20),
                          width=3.8 - 1.0 * t,
                          needle_len=44 - 12 * t,
                          density=0.62,
                          shade_bias=1.02,
                          snow_prob=0.72)

    # Central leader shoots along main spine
    for i in range(len(spine_pts) - 1):
        p0, p1 = spine_pts[i], spine_pts[i + 1]
        t = i / (len(spine_pts) - 1)
        draw_needle_shoot(p0[0], p0[1], p1[0], p1[1],
                          width=4.5 - 1.2 * t,
                          needle_len=48 - 14 * t,
                          density=0.68,
                          shade_bias=1.06,
                          snow_prob=0.82)

    # Thicker woody central stem at bottom-center
    for i in range(len(spine_pts) - 1):
        w = int(round(12 * (1.0 - 0.65 * i / (len(spine_pts) - 1))))
        ad.line([spine_pts[i], spine_pts[i + 1]], fill=(58, 42, 30, 255), width=max(3, w))

    # Soften height & snow slightly for realistic pillowy normal/snow masks
    height_arr = np.array(height_img.filter(ImageFilter.GaussianBlur(radius=1.4)), dtype=np.float32) / 255.0
    snow_blur = np.array(snow_img.filter(ImageFilter.GaussianBlur(radius=3.5)), dtype=np.float32) / 255.0

    # Add organic patchy snow clump noise so snow breaks up realistically across needles
    clump = tileable_fbm(size, 10, 4, 0.55, seed=909)
    rgba = np.array(albedo_img)
    alpha_mask = (rgba[:, :, 3] > 25).astype(np.float32)
    snow_final = np.clip((snow_blur * (0.65 + 0.65 * clump) - 0.12) * 1.45, 0.0, 1.0) * alpha_mask

    # Compute branch normal map
    nrm = height_to_normal(height_arr, strength=9.0)
    # Dilate RGB into transparent areas for crisp alpha-tested mipmaps
    rgba_clean = dilate_rgb_by_alpha(rgba, iterations=12)

    save_rgba(rgba_clean, "ConiferBranchAlbedo.png")
    save_rgb(nrm, "ConiferBranchNormal.png")
    # Save snow mask as single-channel RGB grayscale PNG
    snow_rgb = np.repeat((snow_final * 255.0)[:, :, None], 3, axis=-1)
    save_rgb(snow_rgb, "ConiferBranchSnowMask.png")


if __name__ == "__main__":
    generate_snow_textures()
    generate_alpine_rock()
    generate_bark_textures()
    generate_wood_sign_textures()
    generate_conifer_branch_atlas()
    print("All PBR textures generated successfully.")
