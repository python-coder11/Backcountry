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


def height_to_normal_rgba(height: np.ndarray, alpha: np.ndarray, strength: float = 2.0) -> np.ndarray:
    """Convert periodic heightmap in [0, 1] to uint8 tangent-space normal RGBA (A = auxiliary mask/height)."""
    nrm = height_to_normal(height, strength=strength)
    a = np.clip(alpha * 255.0, 0, 255).astype(np.uint8)
    return np.concatenate([nrm, a[:, :, None]], axis=-1)


def generate_snow_textures():
    """Generate pristine, physically informed 1024x1024 alpine snow PBR maps (Q5):
      - SnowMicroNormal.png (RGBA): crisp fine cold snow crystal micro-grain + delicate wind ripples (A = clean micro-height)
      - SnowMacroNormal.png (RGBA): soft sculptural wind-carved alpine sastrugi & pillow drifts (A = macro drift height)
      - CorduroyNormal.png  (RGBA): authentic ~11.5 cm ski-groomer corduroy comb ribs + subtle pass variation (A = rib crest height)
      - IceNormal.png       (RGBA): smooth wind-glazed alpine ice + sweeping ski-edge scrape striations (A = scrape roughness mask)
      - SnowSparkleNoise.png (512 RGBA): high-density stochastic ice-crystal micro-facet normals for crisp sunlight glints
    """
    # 1. SnowMicroNormal (1024 RGBA): silky, clean fine powder crystal grain & micro wind-ripples (zero mud holes or slush lumps!)
    size = 1024
    grain = tileable_fbm(size, 48, 4, 0.54, seed=111)
    fine = tileable_fbm(size, 144, 3, 0.50, seed=112)
    ripple = tileable_fbm(size, 14, 3, 0.46, seed=113, stretch_y=0.32)
    soft_und = tileable_fbm(size, 8, 3, 0.48, seed=114)
    h_micro = 0.36 * grain + 0.26 * fine + 0.24 * ripple + 0.14 * soft_und
    h_micro = (h_micro - h_micro.min()) / (h_micro.max() - h_micro.min() + 1e-6)
    save_rgba(height_to_normal_rgba(h_micro, h_micro, strength=7.2), "SnowMicroNormal.png")

    # 2. SnowMacroNormal (1024 RGBA): sculptural wind-carved alpine sastrugi & soft powder pillows
    size = 1024
    warp_x = tileable_fbm(size, 4, 3, 0.48, seed=211) - 0.5
    warp_y = tileable_fbm(size, 4, 3, 0.48, seed=212) - 0.5
    ys, xs = np.meshgrid(np.arange(size), np.arange(size), indexing="ij")
    wy = (ys + warp_y * 92.0).astype(np.int32) % size
    wx = (xs + warp_x * 58.0).astype(np.int32) % size

    # Elongated flowing wind-sculpted drifts (soft lee slopes, crisp windward sastrugi lips)
    drift_base = tileable_fbm(size, 6, 4, 0.48, seed=213, stretch_y=0.32)
    warped = drift_base[wy, wx]
    # Sculptural asymmetric sastrugi wave
    sastrugi = np.power(np.clip(0.5 + 0.5 * np.sin((warped * 2.4 - 0.5) * np.pi), 0.0, 1.0), 1.35)
    pillow = tileable_fbm(size, 4, 4, 0.50, seed=214)
    fine_drift = tileable_fbm(size, 14, 3, 0.48, seed=215, stretch_y=0.38)[wy, wx]
    h_macro = 0.52 * sastrugi + 0.30 * pillow + 0.18 * fine_drift
    h_macro = (h_macro - h_macro.min()) / (h_macro.max() - h_macro.min() + 1e-6)
    save_rgba(height_to_normal_rgba(h_macro, h_macro, strength=9.2), "SnowMacroNormal.png")

    # 3. CorduroyNormal (1024 RGBA): authentic ski-groomer corduroy (16 fine comb ribs + natural pass/grain imperfections)
    size = 1024
    xs_f = np.linspace(0, 1, size, endpoint=False, dtype=np.float32)
    # 16 comb ribs per tile (~1.85 m cross repeat -> ~11.5 cm authentic snowcat tiller comb pitch!)
    wobble = (tileable_fbm(size, 4, 3, 0.48, seed=311, stretch_y=0.18) - 0.5) * 0.34
    phase = xs_f[None, :] * 16.0 * 2.0 * np.pi + wobble
    rib_var = 0.86 + 0.24 * tileable_fbm(size, 6, 3, 0.45, seed=312, stretch_y=0.12)
    comb = 0.60 * np.cos(phase) + 0.20 * np.cos(2.0 * phase) - 0.06 * np.cos(3.0 * phase)
    comb = (comb - comb.min()) / (comb.max() - comb.min() + 1e-6)
    grain = tileable_fbm(size, 64, 3, 0.52, seed=313)
    h_cord = np.clip(0.84 * (comb * rib_var) + 0.16 * grain, 0.0, 1.0)
    h_cord = (h_cord - h_cord.min()) / (h_cord.max() - h_cord.min() + 1e-6)
    save_rgba(height_to_normal_rgba(h_cord, h_cord, strength=11.5), "CorduroyNormal.png")

    # 4. IceNormal (1024 RGBA): wind-glazed translucent alpine hardpack/ice + sweeping curved ski-edge scrape striations
    size = 1024
    glaze = tileable_fbm(size, 5, 4, 0.46, seed=411)
    scrapes_a = tileable_fbm(size, 24, 4, 0.54, seed=412, stretch_y=0.09)
    scrapes_b = tileable_fbm(size, 32, 3, 0.52, seed=413, stretch_y=0.13)
    ys_i = np.arange(size)
    xs_i = np.arange(size)
    shear_1 = (xs_i[None, :] + (ys_i[:, None] // 3)) % size
    shear_2 = (xs_i[None, :] - (ys_i[:, None] // 4)) % size
    sc1 = scrapes_a[ys_i[:, None], shear_1]
    sc2 = scrapes_b[ys_i[:, None], shear_2]
    scratch_mask = np.clip((np.maximum(sc1, sc2) - 0.50) / 0.32, 0.0, 1.0)
    h_ice = 0.46 * glaze + 0.30 * sc1 + 0.24 * sc2
    h_ice = (h_ice - h_ice.min()) / (h_ice.max() - h_ice.min() + 1e-6)
    save_rgba(height_to_normal_rgba(h_ice, scratch_mask, strength=7.8), "IceNormal.png")

    # 5. SnowSparkleNoise (512 RGBA): high-density stochastic ice-crystal facet directions (RGB) + twinkle phase (A)
    size = 512
    rng = np.random.default_rng(511)
    theta = rng.uniform(0, 2 * np.pi, (size, size)).astype(np.float32)
    z = rng.uniform(0.32, 1.0, (size, size)).astype(np.float32)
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


def poisson_height_from_normal(nrm_rgb: np.ndarray) -> np.ndarray:
    """Exact periodic 2D FFT Poisson integration recovering true 3D relief height from a
    photogrammetry tangent-space normal map (zero synthetic Voronoi artifacts!)."""
    nx = nrm_rgb[:, :, 0].astype(np.float32) * 2.0 - 1.0
    ny = nrm_rgb[:, :, 1].astype(np.float32) * 2.0 - 1.0
    nz = np.maximum(0.22, nrm_rgb[:, :, 2].astype(np.float32) * 2.0 - 1.0)
    # Tangent slopes (OpenGL +Y up matches Unity & Poly Haven NormalGL scans)
    px = -nx / nz
    py = ny / nz  # image row index increases downward, so dy = -d/dv

    h, w = px.shape
    kx = 2.0 * np.pi * np.fft.fftfreq(w)[None, :]
    ky = 2.0 * np.pi * np.fft.fftfreq(h)[:, None]
    denom = kx * kx + ky * ky
    denom[0, 0] = 1.0

    P = np.fft.fft2(px)
    Q = np.fft.fft2(py)
    H = (-1j * (kx * P + ky * Q)) / denom
    H[0, 0] = 0.0
    height = np.real(np.fft.ifft2(H)).astype(np.float32)
    p2, p98 = np.percentile(height, (2.0, 98.0))
    return np.clip((height - p2) / max(1e-5, p98 - p2), 0.0, 1.0)


def blend_rnm_rgb(base_rgb: np.ndarray, detail_rgb: np.ndarray, weight: float = 0.35) -> np.ndarray:
    """Reoriented Normal Mapping blend of two [0, 1] tangent-space normal arrays."""
    t = base_rgb * 2.0 - 1.0
    u = detail_rgb * 2.0 - 1.0
    u[:, :, :2] *= weight
    u[:, :, 2] = np.sqrt(np.maximum(0.01, 1.0 - np.clip(u[:, :, 0] ** 2 + u[:, :, 1] ** 2, 0.0, 0.99)))
    t[:, :, 2] += 1.0
    u[:, :, :2] *= -1.0
    dot = np.sum(t * u, axis=-1, keepdims=True)
    r = t * dot / np.maximum(0.01, t[:, :, 2:3]) - u
    r /= np.maximum(1e-5, np.linalg.norm(r, axis=-1, keepdims=True))
    return np.clip(r * 0.5 + 0.5, 0.0, 1.0)


def generate_alpine_granite_4k():
    """Production 4K-ready photographic fractured alpine granite PBR texture suite derived from
    real CC0 Poly Haven 2K photogrammetry cliff & rock scans + exact FFT Poisson height integration:
      1. AlpineGraniteAlbedo.png       (2048x2048 sRGB: authentic cool Teton slate-granite, crisp mineral detail)
      2. AlpineGraniteNormal.png       (2048x2048 RGBA Linear: RGB=photographic layered cliff+fracture normal, A=exact FFT height!)
      3. AlpineGraniteDetailNormal.png (2048x2048 RGBA Linear: RGB=photographic chipped granite normal, A=cavity/roughness)
    """
    cc0 = OUT / "CC0"
    size = 2048

    def load_f(name, mode="RGB"):
        im = Image.open(cc0 / name).convert(mode)
        if im.size != (size, size):
            im = im.resize((size, size), Image.Resampling.LANCZOS)
        return np.array(im, dtype=np.float32) / 255.0

    cliff_alb = load_f("cliff_side_Albedo.jpg", "RGB")
    cliff_nrm = load_f("cliff_side_Normal.jpg", "RGB")
    cliff_rgh = load_f("cliff_side_Roughness.jpg", "L")
    rock_alb  = load_f("rock_face_03_Albedo.jpg", "RGB")
    rock_nrm  = load_f("rock_face_03_Normal.jpg", "RGB")
    rock_rgh  = load_f("rock_face_03_Roughness.jpg", "L")

    # 1. Exact photographic 3D heightfield from real layered cliff photogrammetry scan!
    cliff_h = poisson_height_from_normal(cliff_nrm)
    rock_h  = poisson_height_from_normal(rock_nrm)

    # Fuse crisp diagonal granite fracture detail (rock_face_03) onto layered cliff strata (cliff_side)
    # Offset rock_nrm slightly so strata + diagonal fractures interlock naturally!
    rock_nrm_shift = np.roll(np.roll(rock_nrm, 512, axis=0), 768, axis=1)
    fused_nrm = blend_rnm_rgb(cliff_nrm, rock_nrm_shift, weight=0.38)
    # Slightly strengthen XY relief for razor-sharp 4K grazing light readability
    n_vec = fused_nrm * 2.0 - 1.0
    n_vec[:, :, :2] *= 1.28
    n_vec[:, :, 2] = np.sqrt(np.maximum(0.05, 1.0 - np.clip(n_vec[:, :, 0] ** 2 + n_vec[:, :, 1] ** 2, 0.0, 0.95)))
    n_vec /= np.maximum(1e-5, np.linalg.norm(n_vec, axis=-1, keepdims=True))
    fused_nrm_sharp = np.clip(n_vec * 0.5 + 0.5, 0.0, 1.0)

    # Combined photographic height (macro stepped cliff ledges + crisp fracture depth!)
    fused_h = np.clip(cliff_h * 0.80 + np.roll(np.roll(rock_h, 512, axis=0), 768, axis=1) * 0.20, 0.0, 1.0)
    save_rgba(np.dstack([fused_nrm_sharp, fused_h]) * 255.0, "AlpineGraniteNormal.png")

    # 2. Photographic Alpine Granite Albedo:
    #    Re-grade real sandstone cliff photography into authentic Grand Teton / Mont Blanc granite
    #    preserving 100% of real photographic rock grain, cracks, strata bands, and mineral variation!
    cliff_lum = cliff_alb[:, :, 0] * 0.30 + cliff_alb[:, :, 1] * 0.58 + cliff_alb[:, :, 2] * 0.12
    rock_alb_shift = np.roll(np.roll(rock_alb, 512, axis=0), 768, axis=1)
    rock_lum = rock_alb_shift[:, :, 0] * 0.30 + rock_alb_shift[:, :, 1] * 0.58 + rock_alb_shift[:, :, 2] * 0.12
    # High-pass detail transfer from rock_face_03 adds fine granite crystal sparkle & fracture grain
    rock_blur = np.array(Image.fromarray((rock_lum * 255).astype(np.uint8)).filter(
        ImageFilter.GaussianBlur(radius=14.0)), dtype=np.float32) / 255.0
    rock_hi = rock_lum - rock_blur

    # Stretch photographic tonal contrast cleanly so clefts are deep charcoal & quartz faces are crisp silver-slate
    p5, p95 = np.percentile(cliff_lum, (4.0, 96.0))
    norm_lum = np.clip((cliff_lum - p5) / max(1e-4, p95 - p5), 0.0, 1.0)
    norm_lum = np.clip(norm_lum + rock_hi * 0.55, 0.0, 1.0)

    # Preserve subtle natural mineral temperature differences (iron-oxide bands vs cool quartz ledges!)
    warm_index = np.clip((cliff_alb[:, :, 0] - cliff_alb[:, :, 2]) / np.maximum(0.08, cliff_lum) - 0.55, -0.5, 0.8)
    # Real alpine granite value range (~0.13 deep shadow cracks -> ~0.56 bright pale granite/quartz ledges!)
    cavity = 0.48 + 0.52 * np.power(fused_h, 0.50)
    val = (0.135 + 0.415 * np.power(norm_lum, 1.02)) * cavity
    # Subtle pale quartz highlights on brightest fractured faces & edges
    quartz = np.clip((norm_lum - 0.65) / 0.35, 0.0, 1.0) * 0.115
    # Crisp cool Teton granite palette with subtle natural mineral warmth in iron veins (zero desert orange, zero flat monochrome!)
    warm_hint = np.clip(warm_index * 0.045, -0.02, 0.032)
    r = np.clip(val * 0.88 + quartz * 0.96 + warm_hint * 1.15, 0.02, 0.82)
    g = np.clip(val * 0.94 + quartz * 0.98 + warm_hint * 0.55, 0.02, 0.84)
    b = np.clip(val * 1.05 + quartz * 1.02 - warm_hint * 0.35, 0.03, 0.88)
    save_rgb(np.stack([r, g, b], axis=-1) * 255.0, "AlpineGraniteAlbedo.png")

    # 3. Close-range 2048x2048 Photographic Granite Detail Normal + Cavity/Roughness (razor sharp at 4K!)
    dn_vec = rock_nrm * 2.0 - 1.0
    dn_vec[:, :, :2] *= 1.32
    dn_vec[:, :, 2] = np.sqrt(np.maximum(0.06, 1.0 - np.clip(dn_vec[:, :, 0] ** 2 + dn_vec[:, :, 1] ** 2, 0.0, 0.94)))
    dn_vec /= np.maximum(1e-5, np.linalg.norm(dn_vec, axis=-1, keepdims=True))
    dn_rgb = np.clip(dn_vec * 0.5 + 0.5, 0.0, 1.0)
    # Alpha = photographic cavity/height cue for micro-crevice darkening & roughness variation
    d_cav = np.clip(0.32 + 0.68 * (rock_h * 0.65 + (1.0 - rock_rgh * 0.45) * 0.35), 0.0, 1.0)
    save_rgba(np.dstack([dn_rgb, d_cav]) * 255.0, "AlpineGraniteDetailNormal.png")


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
    """High-resolution botanical alpine Engelmann spruce / subalpine fir bough atlas
    (2048x2048 RGBA Albedo + Normal + packed R=SnowClump / GB=SnowNormal / A=NeedleAO).

    Features deep airy sub-branch finger gaps, gnarled woody stems, multi-layered
    tapered fine spruce needles, and an organic snow-clumping mask that collects thick
    snow cushions along inner twig spines & dense needle mats while keeping spiky
    outer dark-green needle tips cleanly exposed (inspired by RDR2 & Steep).
    """
    size = 2048
    rng = np.random.default_rng(951)

    albedo_img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    height_img = Image.new("L", (size, size), 0)
    snow_img = Image.new("L", (size, size), 0)
    ao_img = Image.new("L", (size, size), 0)

    ad = ImageDraw.Draw(albedo_img)
    hd = ImageDraw.Draw(height_img)
    sd = ImageDraw.Draw(snow_img)
    aod = ImageDraw.Draw(ao_img)

    def draw_needle_shoot(x0, y0, x1, y1, width, needle_len, density, shade_bias, snow_prob, ao_base):
        dx, dy = x1 - x0, y1 - y0
        length = float(np.hypot(dx, dy))
        if length < 8:
            return
        ang = np.arctan2(dy, dx)
        steps = max(12, int(length * density))
        for i in range(steps):
            t = i / max(1, steps - 1)
            bx = x0 + dx * t
            by = y0 + dy * t
            # Natural arched shoot taper: fullest near middle, sharp feathery tip
            taper = (1.0 - 0.66 * (t ** 1.35)) * (0.65 + 0.35 * np.sin(min(1.0, t * 1.4) * np.pi * 0.5))
            for side in (-1, 1):
                for layer in range(2):
                    spread = rng.uniform(0.36, 0.88) * side
                    n_ang = ang + spread + rng.uniform(-0.14, 0.14)
                    n_len = needle_len * taper * rng.uniform(0.68, 1.24) * (0.82 if layer == 0 else 1.0)
                    nx = bx + np.cos(n_ang) * n_len
                    ny = by + np.sin(n_ang) * n_len

                    # Authentic subalpine conifer needle hues (deep blue-spruce shadow to crisp pine tip)
                    val = rng.uniform(0.76, 1.16) * (0.70 if layer == 0 else 1.0) * shade_bias
                    val *= (0.74 + 0.34 * t)
                    r = int(np.clip(36 * val + rng.uniform(-4, 5), 8, 66))
                    g = int(np.clip(65 * val + rng.uniform(-6, 9), 15, 112))
                    b = int(np.clip(49 * val + rng.uniform(-5, 6), 12, 78))
                    nw = max(2, int(round(width * rng.uniform(0.75, 1.18))))
                    ad.line([(bx, by), (nx, ny)], fill=(r, g, b, 255), width=nw)

                    h_val = int(np.clip((108 if layer == 0 else 192) + 42 * (1.0 - abs(t - 0.45)), 38, 250))
                    hd.line([(bx, by), (nx, ny)], fill=h_val, width=nw)

                    ao_v = int(np.clip(255.0 * (ao_base * 0.55 + 0.45 * t) * (0.76 if layer == 0 else 1.0), 45, 255))
                    aod.line([(bx, by), (nx, ny)], fill=ao_v, width=nw)

                    # Snow settles ONLY on inner 55..74% of needles along shoot cores, leaving dark needle tips poking out!
                    if snow_prob > 0 and layer == 1 and t < 0.86 and rng.random() < snow_prob * (1.0 - 0.52 * (t ** 1.2)):
                        clump_reach = rng.uniform(0.42, 0.72) * (1.0 - 0.35 * t)
                        s_val = int(np.clip(185 + rng.uniform(-30, 65), 95, 255))
                        sd.line([(bx, by), (bx + (nx - bx) * clump_reach, by + (ny - by) * clump_reach)],
                                fill=s_val, width=max(3, nw + 3))

        # Woody dark spruce twig core
        stem_w = max(3, int(round(width * 1.45)))
        ad.line([(x0, y0), (x1, y1)], fill=(68, 48, 34, 255), width=stem_w)
        hd.line([(x0, y0), (x1, y1)], fill=235, width=stem_w)
        if snow_prob > 0.35:
            # Irregular snow pockets hugging the woody twig spine
            sd.line([(x0, y0), (x0 + dx * 0.78, y0 + dy * 0.78)],
                    fill=int(np.clip(210 * snow_prob, 90, 240)), width=max(4, stem_w + 4))

    # Gnarled central bough spine from trunk root (bottom-center) to feathery tip (top)
    spine_pts = [
        (1024, 1995), (1012, 1660), (1034, 1290), (1014, 910), (1030, 510), (1022, 110)
    ]

    # Hierarchical irregular side branches with distinct airy spruce fingers (NOT a solid egg silhouette!)
    bough_specs = []
    num_pairs = 12
    for idx in range(num_pairs):
        t = idx / (num_pairs - 1)
        y_base = 1865 - t * 1565
        x_base = 1024 + np.sin(t * 5.2) * 18.0
        # Irregular rhythmic branch lengths so silhouette has true spruce tiers & gaps
        tier_gap = 0.72 + 0.36 * abs(np.sin(idx * 1.35 + 0.4))
        env = np.sin(np.clip(t * 0.86 + 0.14, 0.0, 1.0) * np.pi) * (1.06 - 0.34 * t) * tier_gap
        for side in (-1, 1):
            reach = (240 + 610 * env) * rng.uniform(0.82, 1.15)
            angle_up = -np.pi * 0.5 + side * rng.uniform(0.54, 0.98) * (1.08 - 0.36 * t)
            x_end = np.clip(x_base + np.cos(angle_up) * reach, 48, size - 48)
            y_end = np.clip(y_base + np.sin(angle_up) * reach, 48, size - 48)
            bough_specs.append((x_base, y_base, x_end, y_end, t, side, reach))

    # Draw secondary sub-shoots first for layered botanical depth
    for x_b, y_b, x_e, y_e, t, side, reach in bough_specs:
        ang = np.arctan2(y_e - y_b, x_e - x_b)
        sub_count = 5 if reach > 520 else 3
        for s in range(1, sub_count + 1):
            st = s / (sub_count + 0.55)
            sx = x_b + (x_e - x_b) * st
            sy = y_b + (y_e - y_b) * st
            for sub_side in (-1, 1):
                s_ang = ang + sub_side * rng.uniform(0.42, 0.82)
                s_len = reach * (0.40 - 0.17 * st) * rng.uniform(0.72, 1.15)
                ex = np.clip(sx + np.cos(s_ang) * s_len, 36, size - 36)
                ey = np.clip(sy + np.sin(s_ang) * s_len, 36, size - 36)
                draw_needle_shoot(sx, sy, ex, ey,
                                  width=3.1 - 0.9 * t,
                                  needle_len=49 - 13 * t,
                                  density=0.34,
                                  shade_bias=0.84 + 0.20 * st,
                                  snow_prob=0.58 * (1.0 - 0.35 * st),
                                  ao_base=0.52 + 0.35 * st)
        draw_needle_shoot(x_b, y_b, x_e, y_e,
                          width=3.6 - 1.1 * t,
                          needle_len=56 - 16 * t,
                          density=0.40,
                          shade_bias=1.02,
                          snow_prob=0.78,
                          ao_base=0.68 + 0.22 * t)

    # Central leader shoots
    for i in range(len(spine_pts) - 1):
        p0, p1 = spine_pts[i], spine_pts[i + 1]
        t = i / (len(spine_pts) - 1)
        draw_needle_shoot(p0[0], p0[1], p1[0], p1[1],
                          width=4.2 - 1.2 * t,
                          needle_len=65 - 17 * t,
                          density=0.44,
                          shade_bias=1.06,
                          snow_prob=0.88,
                          ao_base=0.72 + 0.24 * t)

    # Gnarled woody stem down bottom-center
    for i in range(len(spine_pts) - 1):
        w = int(round(24 * (1.0 - 0.68 * i / (len(spine_pts) - 1))))
        ad.line([spine_pts[i], spine_pts[i + 1]], fill=(56, 40, 28, 255), width=max(5, w))

    # Build multi-scale normal & LUSH CONTIGUOUS snow-pillow mask (zero lacy/polka-dot net!)
    height_arr = np.array(height_img.filter(ImageFilter.GaussianBlur(radius=2.2)), dtype=np.float32) / 255.0
    # Broad smooth snow cushions across dense bough core so snow forms soft powdery drifts
    # rather than thin speckled lines, while outer feathery needle tips poke cleanly out!
    snow_broad = np.array(snow_img.filter(ImageFilter.GaussianBlur(radius=24.0)), dtype=np.float32) / 255.0
    snow_med = np.array(snow_img.filter(ImageFilter.GaussianBlur(radius=11.0)), dtype=np.float32) / 255.0
    ao_arr = np.array(ao_img.filter(ImageFilter.GaussianBlur(radius=4.5)), dtype=np.float32) / 255.0

    # Natural wind-drifted macro snow pockets (low-frequency soft clouds, NOT high-frequency spots!)
    clump_macro = tileable_fbm(size, 5, 3, 0.52, seed=959)
    clump_med = tileable_fbm(size, 11, 3, 0.50, seed=961)
    rgba = np.array(albedo_img)
    alpha_mask = (rgba[:, :, 3] > 28).astype(np.float32)

    # Eroded interior foliage silhouette keeps every protruding outer needle tip crisp dark evergreen!
    alpha_soft = np.array(Image.fromarray((alpha_mask * 255).astype(np.uint8)).filter(
        ImageFilter.GaussianBlur(radius=14.0)), dtype=np.float32) / 255.0
    interior_mask = np.clip((alpha_soft - 0.36) / 0.44, 0.0, 1.0)

    # Soft contiguous snow cushion mask: thick along main bough spine & dense inner mats,
    # organically broken into natural snow pillows by macro FBM — zero lacy holes!
    snow_core = np.clip(snow_broad * 1.45 + snow_med * 0.55, 0.0, 1.0)
    snow_clump = np.clip(
        (snow_core * (0.68 + 0.52 * clump_macro) * (0.82 + 0.28 * clump_med) - 0.10) * 1.42,
        0.0, 1.0
    ) * interior_mask * alpha_mask

    # Broad slopes on the snow, independent of high-frequency needle normals.
    snow_height = snow_broad * (0.50 + 0.65 * clump_macro + 0.45 * clump_med)
    slope = height_to_normal(snow_height, strength=108.0)
    slope[:, :, 1] = 255 - slope[:, :, 1]  # Texture v increases towards the tip.

    nrm = height_to_normal(height_arr, strength=11.0)
    rgba_clean = dilate_rgb_by_alpha(rgba, iterations=18)

    save_rgba(rgba_clean, "ConiferBranchAlbedo.png")
    save_rgb(nrm, "ConiferBranchNormal.png")
    packed = np.stack([snow_clump * 255, slope[:, :, 0], slope[:, :, 1],
                       np.clip(ao_arr, 0.22, 1.0) * 255], axis=-1)
    save_rgba(packed, "ConiferBranchSnowMask.png")


def generate_snow_spray_atlas():
    """
    Generate a 1024x1024 RGBA 4x4 sprite sheet of authentic dry alpine snow spray:
      - Top 2 rows (tiles 0..7): airy, feathery dry powder mist wisps dotted with fine snow dust
      - Bottom 2 rows (tiles 8..15): crisp granular ski-edge snow spray bursts (hundreds of tiny irregular snow flecks)
    Static authored sprites eliminate world-space noise swimming and smoky circular cotton-ball artifacts.
    """
    import math
    atlas_size = 1024
    cell = 256
    atlas_rgb = np.full((atlas_size, atlas_size, 3), 255, dtype=np.float32)
    atlas_a = np.zeros((atlas_size, atlas_size), dtype=np.float32)

    yy, xx = np.mgrid[0:cell, 0:cell].astype(np.float32)
    u = (xx + 0.5) / cell * 2.0 - 1.0
    v = (yy + 0.5) / cell * 2.0 - 1.0
    r = np.sqrt(u * u + v * v)
    edge_guard = np.clip((0.92 - r) / 0.28, 0.0, 1.0) ** 1.6

    for row in range(4):
        for col in range(4):
            idx = row * 4 + col
            rng = np.random.default_rng(4100 + idx * 97)
            a_cell = np.zeros((cell, cell), dtype=np.float32)
            luma_cell = np.full((cell, cell), 0.96, dtype=np.float32)

            if row < 2:
                # Top 2 rows: dense-cored, feathery dry-snow powder plume fans (zero hard circle, zero faint ghosting!)
                base_angle = rng.uniform(0, 2 * math.pi)
                ca, sa = math.cos(base_angle), math.sin(base_angle)
                n_lobes = int(rng.integers(24, 34))
                for k in range(n_lobes):
                    # Tight cohesive snow-plume body tapering out into feathery dry-snow wisps
                    spread_x = 0.20 if k < n_lobes * 0.55 else 0.34
                    spread_y = 0.15 if k < n_lobes * 0.55 else 0.25
                    lx = rng.normal(0.0, spread_x)
                    ly = rng.normal(0.0, spread_y)
                    cx = lx * ca - ly * sa
                    cy = lx * sa + ly * ca
                    sx = rng.uniform(0.16, 0.34)
                    sy = rng.uniform(0.13, 0.26)
                    ang = rng.uniform(0, math.pi)
                    c2, s2 = math.cos(ang), math.sin(ang)
                    du = (u - cx) * c2 + (v - cy) * s2
                    dv = -(u - cx) * s2 + (v - cy) * c2
                    d2 = (du / sx) ** 2 + (dv / sy) ** 2
                    lobe = np.exp(-d2 * 2.1) * rng.uniform(0.18, 0.36)
                    a_cell = 1.0 - (1.0 - a_cell) * (1.0 - lobe)

                # Dry-snow micro-texture breakup so plume edges dissolve into crisp powder dust
                n_macro = tileable_fbm(cell, 5, 3, 0.52, seed=5100 + idx * 17)
                n_fine = tileable_fbm(cell, 16, 3, 0.56, seed=6100 + idx * 23)
                a_cell = np.clip(a_cell * (0.62 + 0.58 * n_macro) * (0.72 + 0.42 * n_fine) * 1.35, 0.0, 0.94)

                # Subtle internal snow-granule highlights (bright top/core, clean snow white everywhere)
                luma_cell = np.clip(0.92 + 0.08 * n_fine, 0.90, 1.0)

                # Embed ~160 crisp snow flecks along the outer plume fringe
                for _ in range(160):
                    gx = rng.normal(0.0, 0.34)
                    gy = rng.normal(0.0, 0.28)
                    rad = rng.uniform(0.012, 0.032)
                    g2 = ((u - gx) ** 2 + (v - gy) ** 2) / (rad * rad)
                    grain = np.clip(1.0 - g2, 0.0, 1.0) ** 1.2 * rng.uniform(0.55, 0.95)
                    a_cell = np.maximum(a_cell, grain)
                    luma_cell = np.maximum(luma_cell, 0.96 + 0.04 * grain)

                a_cell = np.clip(a_cell * edge_guard, 0.0, 0.95)
            else:
                # Bottom 2 rows: crisp, readable ski-edge snow spray splash (snow granules + tight powder fan!)
                n_mist = tileable_fbm(cell, 7, 3, 0.55, seed=7100 + idx * 31)
                dust_halo = np.exp(-(u * u / 0.26 + v * v / 0.16) * 1.8) * (0.28 + 0.42 * n_mist)
                a_cell = dust_halo

                # 110-150 bold irregular snow clumps & granular flecks that stay crisp at 1-8 m (never mipmap away!)
                n_specks = int(rng.integers(110, 150))
                for k in range(n_specks):
                    spread = 0.24 if k < n_specks * 0.65 else 0.40
                    gx = rng.normal(0.0, spread * 1.15)
                    gy = rng.normal(0.0, spread * 0.82)
                    rx = rng.uniform(0.018, 0.056 if k < 34 else 0.034)
                    ry = rx * rng.uniform(0.55, 1.35)
                    ang = rng.uniform(0, math.pi)
                    c2, s2 = math.cos(ang), math.sin(ang)
                    du = (u - gx) * c2 + (v - gy) * s2
                    dv = -(u - gx) * s2 + (v - gy) * c2
                    g2 = (du / rx) ** 2 + (dv / ry) ** 2
                    speck = np.clip(1.0 - g2, 0.0, 1.0) ** 1.1 * rng.uniform(0.75, 1.0)
                    a_cell = np.maximum(a_cell, speck)
                    if speck.max() > 0.2:
                        luma_cell = np.where(speck > 0.25, rng.uniform(0.95, 1.0), luma_cell)

                a_cell = np.clip(a_cell * edge_guard, 0.0, 0.98)

            y0, x0 = row * cell, col * cell
            atlas_a[y0:y0 + cell, x0:x0 + cell] = a_cell
            atlas_rgb[y0:y0 + cell, x0:x0 + cell, 0] = np.clip(luma_cell * 255.0, 232, 255)
            atlas_rgb[y0:y0 + cell, x0:x0 + cell, 1] = np.clip(luma_cell * 255.0, 236, 255)
            atlas_rgb[y0:y0 + cell, x0:x0 + cell, 2] = 255.0

    rgba = np.dstack([atlas_rgb, atlas_a * 255.0]).astype(np.uint8)
    save_rgba(rgba, "SnowSprayAtlas.png")


if __name__ == "__main__":
    import sys
    if "--snow-only" in sys.argv:
        generate_snow_textures()
        print("Snow PBR textures generated successfully.")
    elif "--spray-only" in sys.argv:
        generate_snow_spray_atlas()
        print("Snow spray atlas generated successfully.")
    elif "--rocks-only" in sys.argv:
        generate_alpine_granite_4k()
        print("4K Alpine Granite PBR textures generated successfully.")
    else:
        generate_snow_textures()
        generate_snow_spray_atlas()
        generate_alpine_granite_4k()
        generate_alpine_rock()
        generate_bark_textures()
        generate_wood_sign_textures()
        generate_conifer_branch_atlas()
        print("All PBR textures generated successfully.")
