#!/usr/bin/env python3
"""Backcountry v0.7 — 8.2 km x 8.2 km Open-World Alpine Massif Generator.

Synthesizes the complete "Juniper–Cascade Alpine Range" (8,192 m x 8,192 m,
~2,050 m total relief, 6 interconnected summits/ridges, 3 front valleys,
2 back valleys, 10 sculpted alpine bowls, 60 named groomed trails,
12 backcountry regions, 2 freestyle terrain parks, 6 trail junctions and 8 lift corridors) using:
  1. Connected macro ridge-spine & dendritic valley-floor skeletal elevation model
  2. Real-world USGS 3DEP / Mapzen Terrarium Grand Teton 16-bit DEM micro-geology
  3. Asymmetric glacial cirque bowl sculpting
  4. Vectorized NumPy thermal talus & hydraulic flow-accumulation erosion
  5. Side-hill benched spline trail carving (60 named runs) with gradient validation
  6. Preserved v0.2–v0.6 Juniper Boulevard regression corridor parity (z = 0..1280)
  7. Open junctions, run-out meadows, and high-res cartographic & in-game topo maps.

Outputs (all under Assets/Backcountry/Art/Terrain/ & Documentation/):
  - WorldHeightmap.bytes     (2049x2049 uint16 little-endian, 4 m spacing)
  - WorldMaskmap.bytes       (1025x1025 RGBA8: R=groomed, G=forest, B=rock, A=zone and terrain shadow)
  - WorldTrailmap.bytes      (1025x1025 RGBA8: R=trailCross, G=trailAlong, B=trailId, A=regionId)
  - WorldMasterPlan.json     (Structured master plan: peaks, bowls, trails, parks, villages, lifts, spawns)
  - WorldTopoMap.png         (1024x1024 clean in-game interactive ski & topographic map)
  - Documentation/WorldMasterPlanMap.png (2048x2048 labeled cartographic development map)
"""
import json
import math
import time
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[1]
TERRAIN_DIR = ROOT / "Assets/Backcountry/Art/Terrain"
DOC_DIR = ROOT / "Documentation"
TERRAIN_DIR.mkdir(parents=True, exist_ok=True)
DOC_DIR.mkdir(parents=True, exist_ok=True)

# World geometry constants (exact power-of-two span for seamless quadtree LOD chunking!)
WORLD_MIN_X = -4096.0
WORLD_MAX_X = 4096.0
WORLD_MIN_Z = -1800.0
WORLD_MAX_Z = 6392.0
WORLD_SPAN = 8192.0
ELEV_DATUM = 3120.0  # Engine y=0 at Juniper Ridge (0, 0) = 3,120 m ASL

H_RES = 2049  # 4.0 m cell size
M_RES = 1025  # 8.0 m cell size


# ==============================================================================
#  MATH & VECTORIZED NOISE HELPERS
# ==============================================================================

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def smoothstep_scalar(e0, e1, x):
    t = max(0.0, min(1.0, (x - e0) / (e1 - e0)))
    return t * t * (3.0 - 2.0 * t)


def main_trail_x(z):
    """Preserved exact v0.2–v0.6 Juniper Boulevard centerline."""
    return 13.0 * np.sin(z * 0.011) + 5.0 * np.sin(z * 0.027)


def forest_trail_x(z):
    """Preserved exact v0.3–v0.6 Timberline Cut centerline."""
    t = np.clip((z - 210.0) / 890.0, 0.0, 1.0)
    arch = np.sin(t * math.pi)
    meander = 24.0 * np.sin(t * math.pi * 3.0 + 0.4) + 10.0 * np.sin(t * math.pi * 6.0)
    return main_trail_x(z) + arch * (84.0 + meander)


def value_noise_2d(x, z, seed=0):
    ix = np.floor(x).astype(np.int64)
    iz = np.floor(z).astype(np.int64)
    fx = x - ix
    fz = z - iz
    ux = fx * fx * (3.0 - 2.0 * fx)
    uz = fz * fz * (3.0 - 2.0 * fz)

    def h2(a, b):
        n = (a * 374761393 + b * 668265263 + seed * 1442695041) & 0xFFFFFFFF
        n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
        return ((n ^ (n >> 16)) & 0xFFFFFF) / float(0x1000000)

    a = h2(ix, iz)
    b = h2(ix + 1, iz)
    c = h2(ix, iz + 1)
    d = h2(ix + 1, iz + 1)
    return (a * (1.0 - ux) + b * ux) * (1.0 - uz) + (c * (1.0 - ux) + d * ux) * uz


def fbm_2d(x, z, octaves=4, seed=11):
    total = np.zeros_like(x, dtype=np.float32)
    amp = 0.5
    norm = 0.0
    freq = 1.0
    for o in range(octaves):
        # Rotated domain eliminates grid-aligned noise artifacts
        rx = x * freq * 0.8 - z * freq * 0.6 + o * 17.3
        rz = x * freq * 0.6 + z * freq * 0.8 + o * 31.7
        total += amp * value_noise_2d(rx, rz, seed + o * 97).astype(np.float32)
        norm += amp
        amp *= 0.5
        freq *= 2.03
    return total / norm


def ridged_fbm_2d(x, z, octaves=4, seed=43):
    total = np.zeros_like(x, dtype=np.float32)
    amp = 0.5
    norm = 0.0
    freq = 1.0
    weight = np.ones_like(x, dtype=np.float32)
    for o in range(octaves):
        rx = x * freq * 0.8 - z * freq * 0.6 + o * 23.1
        rz = x * freq * 0.6 + z * freq * 0.8 + o * 47.9
        n = value_noise_2d(rx, rz, seed + o * 131).astype(np.float32)
        r = 1.0 - np.abs(n * 2.0 - 1.0)
        r = r * r * weight
        weight = np.clip(r * 1.7, 0.0, 1.0)
        total += r * amp
        norm += amp
        amp *= 0.5
        freq *= 2.07
    return total / norm


def gaussian_blur_separable(arr, radius):
    if radius <= 0:
        return arr.copy()
    k = np.arange(-radius, radius + 1, dtype=np.float32)
    sigma = max(1.0, radius * 0.45)
    w = np.exp(-0.5 * (k / sigma) ** 2)
    w /= w.sum()
    tmp = np.apply_along_axis(lambda r: np.convolve(np.pad(r, radius, mode="edge"), w, mode="valid"), 1, arr)
    out = np.apply_along_axis(lambda c: np.convolve(np.pad(c, radius, mode="edge"), w, mode="valid"), 0, tmp)
    return out.astype(np.float32)


def sample_catmull_rom(pts, samples_per_seg=18):
    """Sample a 2D polyline (list of (x, z)) smoothly via Catmull-Rom spline."""
    pts = [np.array(p, dtype=np.float64) for p in pts]
    if len(pts) < 2:
        return np.array(pts)
    ext = [pts[0] * 2.0 - pts[1]] + pts + [pts[-1] * 2.0 - pts[-2]]
    out = []
    for i in range(len(pts) - 1):
        p0, p1, p2, p3 = ext[i], ext[i + 1], ext[i + 2], ext[i + 3]
        steps = samples_per_seg if i < len(pts) - 2 else samples_per_seg + 1
        for s in range(steps):
            t = s / float(samples_per_seg)
            t2 = t * t
            t3 = t2 * t
            pos = 0.5 * (
                (2.0 * p1)
                + (-p0 + p2) * t
                + (2.0 * p0 - 5.0 * p1 + 4.0 * p2 - p3) * t2
                + (-p0 + 3.0 * p1 - 3.0 * p2 + p3) * t3
            )
            out.append(pos)
    return np.array(out, dtype=np.float64)


def min_dist_to_polyline_3d(gx, gz, poly_xyz):
    """Vectorized closest distance & interpolated value along a 3D polyline (x, z, value)."""
    best_d2 = np.full(gx.shape, 1e18, dtype=np.float32)
    best_val = np.zeros(gx.shape, dtype=np.float32)
    for k in range(len(poly_xyz) - 1):
        ax, az, av = poly_xyz[k]
        bx, bz, bv = poly_xyz[k + 1]
        dx = bx - ax
        dz = bz - az
        l2 = dx * dx + dz * dz + 1e-6
        t = np.clip(((gx - ax) * dx + (gz - az) * dz) / l2, 0.0, 1.0)
        px = ax + dx * t
        pz = az + dz * t
        d2 = (gx - px) ** 2 + (gz - pz) ** 2
        mask = d2 < best_d2
        best_d2 = np.where(mask, d2, best_d2)
        best_val = np.where(mask, av + (bv - av) * t, best_val)
    return np.sqrt(best_d2), best_val


def load_teton_micro_geology(gx, gz):
    """Extract high-pass real USGS 3DEP Grand Teton alpine relief texture for authentic
    arêtes, couloirs, rock ribs, and glaciated micro-topography."""
    dem_path = TERRAIN_DIR / "GrandTetonDEM_512.bytes"
    if not dem_path.exists():
        return np.zeros_like(gx, dtype=np.float32)
    raw = np.frombuffer(dem_path.read_bytes(), dtype="<u2").reshape(512, 512).astype(np.float32) / 65535.0
    # High-pass isolate real Teton crags/ridges/gullies while removing macro tilt
    low = gaussian_blur_separable(raw, 26)
    detail = raw - low
    detail /= max(1e-4, float(np.std(detail)))
    detail = np.clip(detail, -1.8, 1.8)

    # Tile-free mirrored bilinear sample over the 8.2 km massif
    u = ((gx - WORLD_MIN_X) / WORLD_SPAN) * 0.92 + 0.04
    v = ((gz - WORLD_MIN_Z) / WORLD_SPAN) * 0.92 + 0.04
    fu = np.clip(u, 0.0, 0.9999) * 511.0
    fv = np.clip(v, 0.0, 0.9999) * 511.0
    i0 = fu.astype(np.int32)
    j0 = fv.astype(np.int32)
    tx = fu - i0
    ty = fv - j0
    s00 = detail[j0, i0]
    s10 = detail[j0, i0 + 1]
    s01 = detail[j0 + 1, i0]
    s11 = detail[j0 + 1, i0 + 1]
    return ((s00 * (1 - tx) + s10 * tx) * (1 - ty) + (s01 * (1 - tx) + s11 * tx) * ty).astype(np.float32)


# ==============================================================================
#  MASTER PLAN SPECIFICATION: PEAKS, BOWLS, TRAILS, PARKS, VILLAGES, LIFTS
# ==============================================================================

PEAKS = [
    {"id": "glacier_horn", "name": "Glacier Horn", "role": "Alpine Peak", "x": -1550.0, "z": -920.0, "targetY": 540.0,
     "desc": "Highest exposed alpine summit with jagged granite arêtes and sweeping glacial bowls."},
    {"id": "mount_juniper", "name": "Mount Juniper", "role": "Main Summit", "x": 0.0, "z": -760.0, "targetY": 420.0,
     "desc": "Central resort summit commanding 360° panoramas and flagship summit-to-base descents."},
    {"id": "northwind_spire", "name": "Northwind Spire", "role": "Remote Backcountry Peak", "x": -2680.0, "z": 580.0, "targetY": 350.0,
     "desc": "Wild undeveloped western backcountry peak dropping into Ghost Basin and Pine Hollow."},
    {"id": "silverhorn_peak", "name": "Silverhorn Peak", "role": "Secondary Resort Peak", "x": 2450.0, "z": -280.0, "targetY": 300.0,
     "desc": "Eastern twin resort summit across Timber Creek Gorge with Sun Bowl and wide cruisers."},
    {"id": "cedar_crest", "name": "Cedar Crest", "role": "Forest Mountain", "x": 1480.0, "z": 1350.0, "targetY": -145.0,
     "desc": "Broad, heavily forested mid-mountain hub famous for spaced old-growth glades and winding cuts."},
    {"id": "sunridge_spine", "name": "Sunridge Overlook", "role": "Scenic Ridge Region", "x": -980.0, "z": 2150.0, "targetY": -250.0,
     "desc": "Sweeping 3 km scenic ridgeline linking Juniper Valley with Sunridge Bowl and Hidden Pines."},
]

BOWLS = [
    # (name, cx, cz, rx, rz, angle_deg, scoop_m, region_name)
    ("West Cirque Bowl",       -155.0,  405.0, 220.0, 340.0,  10.0, 26.0, "West Cirque"),
    ("Glacier Cirque Bowl",   -1420.0, -140.0, 480.0, 490.0, -14.0, 62.0, "Glacier Horn"),
    ("Thunderhead Bowl",       -780.0, -240.0, 410.0, 430.0,  16.0, 52.0, "Skyline Ridge"),
    ("Avalanche Basin",       -1960.0,  460.0, 460.0, 480.0, -24.0, 58.0, "Avalanche Basin"),
    ("Sentinel North Bowl",     480.0, -260.0, 420.0, 440.0,  22.0, 48.0, "Mount Juniper"),
    ("Silverhorn Main Bowl",   2380.0,  420.0, 490.0, 520.0,  -8.0, 56.0, "Silverhorn Peak"),
    ("Sun Bowl",               3020.0, 1180.0, 470.0, 520.0,  18.0, 52.0, "Silverhorn East"),
    ("Timberline Amphitheater", 980.0,  680.0, 340.0, 380.0,  10.0, 36.0, "Timber Creek"),
    ("Ghost Basin",           -2860.0, 1380.0, 520.0, 560.0, -16.0, 64.0, "Ghost Basin"),
    ("Sunridge Powder Bowl",  -1380.0, 2760.0, 420.0, 490.0, -20.0, 46.0, "Sunridge Backside"),
]

# The two backsides turn away from the common south slope. These shared control
# points define both the glacial trough (x, z, elevation) and the home run.
WEST_FORK = [
    (-1520, -880, 607), (-1780, -1120, 485), (-2040, -1330, 388),
    (-2360, -1390, 309), (-2730, -1290, 213), (-3150, -1110, 108),
    (-3440, -805, 10), (-3540, -370, -94), (-3450, 70, -187),
    (-3540, 565, -301), (-3690, 1120, -421), (-3640, 1510, -499),
    (-3460, 1930, -562), (-3190, 2310, -665), (-3000, 2890, -787),
    (-2790, 3440, -899), (-2370, 3940, -997), (-2140, 4540, -1067),
]
EAST_FORK = [
    (2450, -240, 392), (2540, -565, 301), (2680, -805, 219),
    (2950, -950, 138), (3270, -885, 63), (3540, -565, -40),
    (3640, -150, -131), (3530, 365, -253), (3630, 860, -362),
    (3760, 1260, -441), (3680, 1800, -545), (3460, 2190, -629),
    (3470, 2610, -705), (3320, 3090, -778), (3010, 3560, -853),
    (2640, 3900, -936), (2270, 4380, -995),
]

# Named interconnected ski trails
# Format: (name, difficulty, width_m, region, control_points[(x, z)...])
# difficulty: 0=Green, 1=Blue, 2=Black, 3=DoubleBlack, 4=Park
def build_trail_definitions():
    # Exact classic Juniper Boulevard (z=0..1280) sampled densely so trail masks match v0.6 exactly!
    jb_pts = [(float(main_trail_x(z)), float(z)) for z in range(0, 1320, 120)]
    jb_pts.append((float(main_trail_x(1360)), 1360.0))

    # Exact classic Timberline Cut (z=210..1110)
    tc_pts = [(float(forest_trail_x(z)), float(z)) for z in range(210, 1120, 90)]

    west = [(x, z) for x, z, _ in WEST_FORK]
    east = [(x, z) for x, z, _ in EAST_FORK]
    return [
        # --- MOUNT JUNIPER CORE & FLAGSHIP CENTRAL SPINE (14 trails) ---
        ("Juniper Boulevard",      1, 20.0, "Mount Juniper",   jb_pts),
        ("Timberline Cut",         1, 13.0, "Mount Juniper",   tc_pts),
        ("Upper Juniper Express",  1, 24.0, "Mount Juniper",   [(0, -740), (54, -620), (158, -478), (136, -365), (32, -234), (-42, -108), (0, 20)]),
        ("Sentinel Face",          2, 22.0, "Mount Juniper",   [(54, -620), (255, -536), (378, -336), (535, -128), (493, 126), (350, 355), (310, 620), (185, 1080), (95, 1370)]),
        ("Sentinel Spire Line",    3, 15.0, "Mount Juniper",   [(-30, -750), (-250, -540), (-360, -220), (-280, 120), (-155, 420), (-220, 860), (-75, 1310)]),
        ("Mid-Mountain Bypass",    0, 28.0, "Juniper Valley",  [(95, 1385), (290, 1560), (410, 1860), (290, 2180), (140, 2500)]),
        ("Cascade Highway",        1, 28.0, "Juniper Valley",  [(15, 1350), (-85, 1700), (65, 2120), (180, 2560), (75, 3060), (210, 3580), (110, 4140), (165, 4660), (120, 5140)]),
        ("Juniper Parkway",        0, 34.0, "Juniper Valley",  [(110, 1395), (360, 1660), (620, 2080), (680, 2600), (590, 3180), (480, 3780), (330, 4380), (210, 4880), (125, 5140)]),
        ("Bumps Alley",            2, 22.0, "Mount Juniper",   [(-76, 730), (-82, 860), (-74, 990), (-58, 1140), (-18, 1340)]),
        ("Cascade Bumps",          2, 22.0, "Juniper Valley",  [(-85, 1700), (-100, 1820), (-96, 1985), (-127, 2220), (-225, 2440), (-165, 2880), (-95, 3340), (45, 3780)]),
        ("Easy Street",            0, 32.0, "Juniper Base",    [(110, 4140), (-160, 4360), (-290, 4660), (-120, 4960), (95, 5150)]),
        ("Meadow Green",          0, 36.0, "Juniper Base",    [(330, 4380), (460, 4660), (380, 4960), (165, 5150)]),
        ("Base Boulevard",         0, 36.0, "Juniper Base",    [(-95, 3340), (-310, 3700), (-440, 4160), (-370, 4640), (-135, 5010), (95, 5150)]),
        ("Lower River Run",        0, 32.0, "Lower Valley",    [(120, 5160), (40, 5420), (-240, 5620), (-640, 5740)]),

        # --- GLACIER HORN & HIGH-ALPINE SKYLINE (9 trails) ---
        ("Glacier Traverse",       1, 22.0, "Glacier Horn",    [(-1520, -880), (-1330, -752), (-1060, -665), (-835, -472), (-620, -440), (-485, -308), (-395, -85), (-410, 120)]),
        ("Glacier Horn Couloir",   3, 15.0, "Glacier Horn",    [(-1520, -880), (-1480, -740), (-1520, -555), (-1460, -395), (-1400, -220), (-1445, 60), (-1330, 310), (-1170, 630), (-1070, 1040), (-890, 1310), (-780, 1620)]),
        ("Headwall Chute",         3, 15.0, "Glacier Horn",    [(-1330, -752), (-1245, -515), (-1190, -240), (-1040, -20), (-1010, 305), (-828, 566), (-720, 880), (-540, 1160), (-70, 1320)]),
        ("Thunderhead Direct",     2, 24.0, "Skyline Ridge",   [(-835, -472), (-791, -260), (-713, -130), (-730, 82), (-576, 338), (-490, 520), (-290, 920), (-70, 1320)]),
        ("Glacier Drop",           2, 22.0, "Glacier Horn",    [(-1400, -220), (-1250, 35), (-1148, 310), (-985, 548), (-952, 895), (-820, 1220), (-780, 1620)]),
        ("West Shoulder",          1, 22.0, "West Cirque",     [(-340, -260), (-410, 120), (-340, 540), (-250, 960), (-105, 1345)]),
        ("Avalanche Chute",        3, 16.0, "Avalanche Basin", [(-1520, -880), (-1620, -580), (-1710, -333), (-1760, -110), (-1790, 95), (-1900, 275), (-1960, 640), (-1840, 1220), (-1660, 1820), (-1480, 2460)]),
        ("Devil's Notch",          3, 14.0, "Glacier Horn",    [(-1320, -800), (-1120, -460), (-940, -80), (-790, 340), (-610, 820), (-380, 1260)]),
        ("Alpine Promenade",       1, 24.0, "Skyline Ridge",   [(-780, 1620), (-520, 1740), (-228, 1820), (-96, 1985), (65, 2120)]),

        # --- SUNRIDGE SPINE & WEST-CENTRAL INTERCONNECTS (6 trails) ---
        ("Sunridge Traverse",      0, 24.0, "Sunridge Ridge",  [(-780, 1620), (-895, 1830), (-820, 2100), (-876, 2440), (-940, 2740), (-850, 3180), (-760, 3580)]),
        ("Eagle Ridge Run",        1, 24.0, "Sunridge Ridge",  [(-990, 2220), (-740, 2500), (-510, 2880), (-350, 3320), (-195, 3800), (45, 4240), (140, 4680)]),
        ("Sunridge Drop",          2, 22.0, "Sunridge Ridge",  [(-990, 2360), (-1240, 2680), (-1440, 3080), (-1580, 3540), (-1840, 3960), (-2110, 4250), (-2140, 4540)]),
        ("Eagle Plunge",           2, 18.0, "Sunridge Ridge",  [(-850, 3180), (-620, 3500), (-470, 3880), (-365, 4280), (-230, 4740), (-95, 5040)]),
        ("Meadow Loop",            0, 28.0, "Lower Valley",    [(-760, 3580), (-680, 4020), (-520, 4480), (-290, 4880), (-95, 5040)]),
        ("Hollow Creek Return",    0, 30.0, "Pine Hollow",     [(-2140, 4540), (-1720, 4780), (-1240, 4980), (-720, 5120), (-240, 5160), (95, 5150)]),

        # --- CEDAR CREST FOREST MOUNTAIN & TIMBER CREEK (8 trails) ---
        ("Timber Creek Trail",     1, 22.0, "Timber Creek",    [(255, -536), (490, -476), (580, -360), (620, -195), (735, -18), (875, 156), (1010, 660), (1020, 1180), (910, 1760), (810, 2420), (700, 3120), (560, 3840), (360, 4500), (195, 4960)]),
        ("Spruce Winding",         1, 18.0, "Cedar Crest",     [(1480, 1380), (1510, 1540), (1430, 1690), (1455, 1880), (1320, 2080), (1270, 2250), (1160, 2380), (1185, 2540), (1060, 2750), (1050, 2900), (860, 3460), (610, 4020), (360, 4500)]),
        ("Cedar Promenade",        1, 20.0, "Cedar Crest",     [(1490, 1420), (1650, 1820), (1560, 2300), (1390, 2820), (1210, 3380), (970, 3960), (690, 4480), (380, 4880), (185, 5140)]),
        ("Cedar Chutes",           2, 16.0, "Cedar Crest",     [(1480, 1380), (1330, 1740), (1120, 2140), (920, 2580), (740, 3080)]),
        ("Dark Timber Cut",        2, 15.0, "Cedar Crest",     [(1650, 1820), (1770, 2190), (1660, 2480), (1720, 2670), (1605, 2950), (1560, 3300), (1460, 3820), (1190, 4320)]),
        ("Ridgeway Traverse",      1, 22.0, "Timber Creek",    [(1480, 1380), (1585, 1540), (1795, 1670), (1950, 1780), (2135, 1940)]),
        ("Mid-Mountain Flyer",     1, 22.0, "Juniper Valley",  [(110, 1395), (460, 1800), (770, 2260), (860, 2800), (690, 3380), (440, 3980)]),
        ("Pine Meadow Cruise",     0, 28.0, "Lower Valley",    [(970, 3960), (1190, 4320), (1020, 4680), (620, 4950), (210, 5140)]),

        # --- SILVERHORN PEAK (SECONDARY RESORT MOUNTAIN) (9 trails) ---
        ("Silverline Express",     1, 26.0, "Silverhorn Peak", [(2450, -240), (2380, -65), (2300, 166), (2330, 330), (2480, 562), (2450, 810), (2290, 1040), (2240, 1280), (2140, 1930), (2210, 2580), (2290, 3260), (2340, 3880), (2260, 4380)]),
        ("Silverhorn Cornice",     3, 15.0, "Silverhorn Peak", [(2420, -260), (2120, 80), (1920, 520), (1850, 1020), (1920, 1520), (2125, 1935)]),
        ("Silverhorn Pitch",       2, 22.0, "Silverhorn Peak", [(2490, -230), (2680, 220), (2740, 740), (2570, 1300), (2350, 1780), (2160, 1940)]),
        ("Sun Bowl Cruiser",       1, 28.0, "Silverhorn East", [(2680, 220), (3020, 700), (3120, 1260), (2960, 1860), (2690, 2440), (2460, 3060), (2390, 3700), (2270, 4380)]),
        ("Gold Rush",              1, 26.0, "Silverhorn Peak", [(2150, 1945), (2510, 2280), (2740, 2780), (2760, 3360), (2580, 3940), (2280, 4390)]),
        ("Granite Wall",           2, 18.0, "Silverhorn East", [(3120, 1260), (3290, 1800), (3220, 2400), (3010, 3000), (2810, 3600), (2560, 4100), (2290, 4390)]),
        ("East Ridge Bumps",       2, 22.0, "Silverhorn Peak", [(2120, 1945), (1910, 2300), (1810, 2720), (1840, 3180), (1960, 3680), (2140, 4140), (2245, 4390)]),
        ("Silver Valley Way",      0, 30.0, "Silverhorn Base", [(2580, 3940), (2760, 4220), (2610, 4470), (2270, 4405)]),
        ("Creek Valley Connector", 0, 32.0, "Lower Valley",    [(2250, 4400), (1820, 4590), (1380, 4780), (920, 4950), (480, 5080), (165, 5150)]),

        # --- FREESTYLE TERRAIN PARK LINES & JUNCTION CONNECTORS (2 trails) ---
        ("Cascade Park Line",      4, 34.0, "Cascade Park",    [(420, 2440), (455, 2700), (440, 2980), (415, 3260), (350, 3680), (255, 4160)]),
        ("Spruce Run",              1, 24.0, "Silverhorn Park", [(2030, 2580), (2005, 2900), (2045, 3260), (2150, 3780), (2245, 4360)]),

        # West-facing chutes and sheltered return through the Northwind woods.
        ("Behind the Horn", 2, 22, "Hidden Fork", west[:6]),
        ("Lost Creek", 1, 23, "Hidden Fork", west[5:13]),
        ("Pine Hollow Way", 0, 27, "Pine Hollow", west[12:]),
        ("Ghost Trees", 2, 17, "Hidden Fork", [(-2660, 620), (-2890, 736), (-3070, 950), (-3300, 1130), (-3510, 1350), (-3640, 1510)]),
        ("Raven's Wing", 3, 14, "Hidden Fork", [(-2660, 620), (-2860, 660), (-3070, 480), (-3260, 320), (-3540, 565)]),
        ("Hollow Express", 1, 21, "Pine Hollow", [(-2660, 620), (-2550, 990), (-2620, 1400), (-2470, 1780), (-2430, 2270), (-2610, 2700), (-2590, 3210), (-2370, 3940)]),
        ("Lynx Traverse", 1, 19, "Pine Hollow", [(-1480, 2460), (-1690, 2740), (-1850, 3160), (-2130, 3600), (-2370, 3940)]),
        # A north-facing bowl below Silverhorn wraps east around the granite divide.
        ("North Star", 1, 25, "East Fork", east[:6]),
        ("Fox Run", 1, 20, "East Fork", east[5:12]),
        ("East Fork Return", 0, 28, "East Fork", east[11:]),
        ("Bluebird Chute", 3, 16, "East Fork", [(2970, 180), (3160, 311), (3330, 520), (3460, 650), (3630, 860)]),
        ("High Divide", 2, 18, "Silverhorn East", [(2970, 180), (3000, 450), (3020, 700)]),
    ]


# Village & Mountain Hub locations: (id, name, cx, cz, flat_radius, blend_radius, kind)
VILLAGES = [
    {"id": "juniper_base",     "name": "Juniper Base",       "x": 120.0,   "z": 5180.0, "flatR": 72.0, "blendR": 175.0, "kind": "MainBase"},
    {"id": "silverhorn_base",  "name": "Silverhorn Base",    "x": 2260.0,  "z": 4400.0, "flatR": 62.0, "blendR": 150.0, "kind": "SecondaryBase"},
    {"id": "juniper_mid",      "name": "Juniper Junction", "x": 110.0,   "z": 1390.0, "flatR": 55.0,  "blendR": 125.0, "kind": "Junction"},
    {"id": "silverhorn_mid",   "name": "Silverhorn Junction",       "x": 2140.0,  "z": 1940.0, "flatR": 55.0,  "blendR": 120.0, "kind": "Junction"},
    {"id": "hidden_fork", "name": "Hidden Fork", "x": -3460, "z": 1930, "flatR": 48, "blendR": 108, "kind": "Junction"},
    {"id": "east_fork", "name": "East Fork", "x": 3460, "z": 2190, "flatR": 46, "blendR": 105, "kind": "Junction"},
]

# 8 Scenic Chairlift Corridors (moving chairs and aligned towers)
LIFT_CORRIDORS = [
    {"name": "Juniper Base Gondola",    "start": [165.0, 5110.0],  "end": [154.0, 1412.0],  "towers": 18},
    {"name": "Juniper Summit Express",  "start": [96.0, 1362.0],   "end": [35.0, -730.0],   "towers": 12},
    {"name": "Glacier Peak Tram",       "start": [56.0, 1352.0],   "end": [-1490.0, -880.0],"towers": 14},
    {"name": "Silverhorn Base Express", "start": [2220.0, 4340.0], "end": [2130.0, 1982.0], "towers": 12},
    {"name": "Silverhorn Summit Quad",  "start": [2152.0, 1906.0], "end": [2430.0, -250.0], "towers": 11},
    {"name": "Peak-to-Peak Connector",  "start": [164.0, 1378.0],  "end": [2092.0, 1935.0], "towers": 9},
    {"name": "Northwind Quad", "start": [-3490, 1935], "end": [-2690, 605], "towers": 12},
    {"name": "Divide Express", "start": [3490, 2195], "end": [2992, 160], "towers": 14},
]

# 2 Playable Freestyle Terrain Parks (2 m precision sculpted in C# Snowfield + graded apron here!)
TERRAIN_PARKS = [
    {"id": "cascade_park", "name": "Cascade Terrain Park", "x": 440.0, "zStart": 2480.0, "zEnd": 3240.0, "halfWidth": 82.0},
    {"id": "silverhorn_park", "name": "Silverhorn Progression Park", "x": 2020.0, "zStart": 2620.0, "zEnd": 3180.0, "halfWidth": 62.0},
]

# 12 Backcountry Exploration Regions (for HUD region telemetry & master map)
BACKCOUNTRY_REGIONS = [
    {"id": 1,  "name": "Northwind Backcountry", "x": -2750.0, "z": 580.0,  "r": 780.0},
    {"id": 2,  "name": "Ghost Basin",           "x": -2860.0, "z": 1380.0, "r": 720.0},
    {"id": 3,  "name": "Hidden Tarns Valley",   "x": -2480.0, "z": 2480.0, "r": 760.0},
    {"id": 4,  "name": "Avalanche Basin",       "x": -1960.0, "z": 460.0,  "r": 620.0},
    {"id": 5,  "name": "Glacier West Flank",    "x": -2280.0, "z": -560.0, "r": 740.0},
    {"id": 6,  "name": "Skyline Arête",         "x": -820.0,  "z": -780.0, "r": 620.0},
    {"id": 7,  "name": "Timber Creek Gorge",    "x": 1060.0,  "z": 1820.0, "r": 640.0},
    {"id": 8,  "name": "Old-Growth Cedar Glades","x": 1520.0, "z": 1360.0, "r": 680.0},
    {"id": 9,  "name": "Far East Backcountry",  "x": 3380.0,  "z": 1720.0, "r": 780.0},
    {"id": 10, "name": "Sunridge Backside",     "x": -1420.0, "z": 2920.0, "r": 680.0},
    {"id": 11, "name": "Pine Hollow",           "x": -2180.0, "z": 4420.0, "r": 840.0},
    {"id": 12, "name": "Lower River Flats",     "x": 180.0,   "z": 5650.0, "r": 1200.0},
]

# 21 Player Drop Points (Indices 0..5 match existing v0.6 spawns for 100% test/bench parity!)
SPAWNS = [
    {"name": "Juniper Ridge",       "x": 0.0,     "z": 0.0,     "heading": 0.0,   "tag": "GROOMED  •  CENTRAL SPINE",       "desc": "Classic upper Juniper Boulevard drop-in continuing 5+ km through Juniper Junction to the valley floor."},
    {"name": "West Cirque Bowl",    "x": -118.0,  "z": 185.0,   "heading": 16.0,  "tag": "DEEP POWDER  •  CIRQUE BOWL",     "desc": "Open glacial cirque filled with wind-drifted powder snow beside Juniper Boulevard."},
    {"name": "Timberline Cut",      "x": float(forest_trail_x(355.0)), "z": 355.0, "heading": 12.0, "tag": "NARROW TRAIL  •  FORESTED", "desc": "Winding blue trail carved through dense snow-draped old-growth spruce."},
    {"name": "Spruce Glades",       "x": 118.0,   "z": 255.0,   "heading": -6.0,  "tag": "TREE SKIING  •  OFF-PISTE",       "desc": "Naturally spaced evergreen glades for agile off-piste tree turns."},
    {"name": "Bumps Alley",         "x": -74.0,   "z": 835.0,   "heading": 6.0,   "tag": "MOGULS  •  TECHNICAL",            "desc": "Rhythmic steep mogul face testing knee absorption and quick edge changes."},
    {"name": "Juniper Junction",  "x": 0.0,     "z": 1245.0,  "heading": 180.0, "tag": "CROSSROADS  •  TOURING & HUB",    "desc": "Juniper Mid-Mountain junction facing uphill — tour up or drop 4 km to Juniper Base."},
    {"name": "Mount Juniper Summit","x": 0.0,     "z": -740.0,  "heading": 20.0,   "tag": "MAIN SUMMIT  •  6.2 KM DESCENT",  "desc": "Follow Upper Juniper Express into Juniper Boulevard, or bear east for Sentinel Face."},
    {"name": "Glacier Horn Summit", "x": -1520.0, "z": -880.0,  "heading": 18.0,  "tag": "ALPINE PEAK  •  7.1 KM DESCENT",  "desc": "Highest exposed horn overlooking Glacier Cirque, Thunderhead Bowl & the Grand Cascade."},
    {"name": "Silverhorn Peak",     "x": 2450.0,  "z": -240.0,  "heading": -6.0,  "tag": "EAST RESORT  •  5.9 KM DESCENT",  "desc": "Twin resort peak across Timber Creek Gorge with Silverhorn Bowl, Sun Bowl & fast cruisers."},
    {"name": "Cedar Crest Glades",  "x": 1480.0,  "z": 1380.0,  "heading": -10.0, "tag": "FOREST MOUNTAIN  •  GLADES",      "desc": "Heavily forested mountain flank packed with long technical tree lines and winding trails."},
    {"name": "Northwind Spire",     "x": -2660.0, "z": 620.0,   "heading": 14.0,  "tag": "BACKCOUNTRY PEAK  •  6.7 KM",     "desc": "Wild remote peak above Ghost Basin, untouched couloirs, tree chutes & Pine Hollow Valley."},
    {"name": "Sunridge Overlook",   "x": -985.0,  "z": 2226.0,  "heading": 42.0,  "tag": "SCENIC RIDGE  •  PANORAMA",       "desc": "Follow Eagle Ridge across the steep east face toward Juniper Base."},
    {"name": "Cascade Terrain Park","x": 440.0,   "z": 2460.0,  "heading": 0.0,   "tag": "FREESTYLE  •  JUMPS & ROLLERS",   "desc": "Dedicated snow park with sculpted progression kickers, banked rollers & quarterpipe walls."},
    {"name": "Juniper Base","x": 120.0,   "z": 5060.0,  "heading": 180.0, "tag": "BASE AREA  •  1,975 M VALLEY", "desc": "Look uphill from the open runout where the main valley trails meet."},
    {"name": "Glacier Backside", "x": -1650, "z": -995, "heading": -133, "tag": "BLACK  •  BEHIND THE HORN", "desc": "Drop northwest into Hidden Fork and follow Lost Creek into the woods."},
    {"name": "Lost Creek", "x": -3150, "z": -1110, "heading": -44, "tag": "BLUE  •  HIDDEN FORK", "desc": "Bank around the west wall into a sheltered forest valley."},
    {"name": "Ghost Trees", "x": -2750, "z": 661, "heading": -57, "tag": "BLACK  •  NORTHWIND", "desc": "Turn west down the wooded face toward Hidden Fork."},
    {"name": "Pine Hollow Way", "x": -3460, "z": 1930, "heading": 36, "tag": "GREEN  •  WEST VALLEY", "desc": "Follow the creek out of Hidden Fork to Pine Hollow."},
    {"name": "North Star", "x": 2484, "z": -391, "heading": 163, "tag": "BLUE  •  SILVERHORN BACKSIDE", "desc": "Ski north into the hanging valley, then swing east toward Fox Run."},
    {"name": "High Divide", "x": 2970, "z": 180, "heading": 6, "tag": "RIDGE  •  TWO VALLEYS", "desc": "Choose Sun Bowl to the west or Bluebird Chute to the east."},
    {"name": "East Fork Return", "x": 3460, "z": 2190, "heading": 0, "tag": "GREEN  •  EAST VALLEY", "desc": "Cruise through the outer woods and return to Silverhorn Base."},
]


# ==============================================================================
#  STEP 1: CONTINUOUS MACRO ALPINE GEOGRAPHY (RIDGES + 3 DENDRITIC VALLEYS)
# ==============================================================================

def generate_macro_heightfield(gx, gz):
    """Build one geographically coherent 8.2 km x 8.2 km alpine massif from interconnected
    mountain ridges radiating into three continuous downhill glacial drainage valleys."""
    print("  [1/6] Building macro ridge-and-valley tectonic skeleton...")

    # --- A. Continuous North-to-South Valley Floor Datum ---
    # Ensures every valley drains monotonically downhill from north alpine crest (~+300..+540 m)
    # to the broad southern river valley (~-1,160 m at z >= 5200 m).
    # Keep z=0..1280 slope matching classic Juniper Ridge (-0.37 * z -> 0 to -473 m),
    # then glide smoothly from -473 m (z=1280) down to -1140 m (z=5150), flattening into valley floor!
    z_norm = np.clip((gz - 1280.0) / 3870.0, 0.0, 1.0)
    # Smooth convex-to-concave alpine profile: steeper mid-mountain (-0.23), gentle valley apron (-0.08)
    lower_drop = -667.0 * (1.28 * z_norm - 0.28 * (z_norm ** 2.3))
    # Valley floor gently levels out past z=5150 (organic river valley gradient, zero cliff edge!)
    river_flat = np.where(gz > 5150.0, -0.025 * np.minimum(gz - 5150.0, 900.0), 0.0)
    # North of z=0, rise smoothly at a natural skiable alpine slope (~22 deg avg -> +315 m at z=-760)
    upper_rise = np.where(gz < 0.0, 290.0 * np.tanh(-gz / 760.0), 0.0)
    mid_drop = np.where(gz >= 0.0, -0.37 * np.minimum(gz, 1280.0), 0.0)
    valley_base_y = upper_rise + mid_drop + lower_drop + river_flat

    # --- B. Three Dendritic Glacial Drainage Valleys (carved below ridges) ---
    # 1. Central Juniper Valley
    v_central = [
        (0.0, -760.0, 260.0), (0.0, 0.0, 0.0), (0.0, 1280.0, -472.0),
        (120.0, 2600.0, -765.0), (140.0, 3900.0, -995.0),
        (120.0, 5150.0, -1140.0), (0.0, 6100.0, -1165.0)
    ]
    # 2. Eastern Silverhorn Valley (curving smoothly into Central Valley floor at z=5150)
    v_east = [
        (2450.0, -280.0, 210.0), (2260.0, 900.0, -320.0), (2140.0, 1940.0, -565.0),
        (2250.0, 3200.0, -845.0), (2260.0, 4400.0, -1042.0),
        (1400.0, 4880.0, -1115.0), (160.0, 5200.0, -1142.0)
    ]
    # 3. Western Pine Hollow Backcountry Valley (curving into main river valley at z=5250)
    v_west = [
        (-1650.0, -120.0, 160.0), (-1980.0, 1100.0, -310.0), (-2120.0, 2400.0, -640.0),
        (-2200.0, 3600.0, -920.0), (-2150.0, 4520.0, -1152.0),
        (-1150.0, 5040.0, -1158.0), (40.0, 5240.0, -1145.0)
    ]
    # 4. Timber Creek Gorge (sub-valley separating Mount Juniper/Cedar Crest from Silverhorn)
    v_creek = [
        (680.0, -220.0, 120.0), (1020.0, 720.0, -340.0), (960.0, 1950.0, -640.0),
        (760.0, 3200.0, -900.0), (420.0, 4400.0, -1075.0), (140.0, 5150.0, -1140.0)
    ]

    d_vc, y_vc = min_dist_to_polyline_3d(gx, gz, v_central)
    d_ve, y_ve = min_dist_to_polyline_3d(gx, gz, v_east)
    d_vw, y_vw = min_dist_to_polyline_3d(gx, gz, v_west)
    d_vk, y_vk = min_dist_to_polyline_3d(gx, gz, v_creek)

    # Smooth inverse-distance blend of valley floor elevations (zero creases!)
    w_vc = 1.0 / (d_vc ** 2 + 180000.0)
    w_ve = 1.0 / (d_ve ** 2 + 220000.0)
    w_vw = 1.0 / (d_vw ** 2 + 220000.0)
    w_vk = 0.65 / (d_vk ** 2 + 160000.0)
    w_sum = w_vc + w_ve + w_vw + w_vk
    valley_floor = (y_vc * w_vc + y_ve * w_ve + y_vw * w_vw + y_vk * w_vk) / w_sum
    # Anchor valley floor cleanly near the smooth base gradient
    valley_floor = 0.55 * valley_floor + 0.45 * valley_base_y

    # --- C. Interconnected Alpine Ridgelines & Mountain Spines ---
    # Each ridge polyline adds realistic structural alpine height above the valley floor!
    ridges = [
        # 1. Main High Alpine Crest (Far West -> Glacier Horn -> Skyline Ridge -> Mount Juniper -> East Pass -> Silverhorn -> Far East)
        ([(-3950, -1100, 290), (-2600, -1080, 340), (-1550, -920, 395), (-820, -820, 235),
          (0, -760, 310), (1050, -620, 210), (2450, -280, 275), (3650, -180, 310), (4100, -100, 345)], 700.0),
        # 2. Sunridge Spine (Glacier Horn -> West Cirque Rim -> Sunridge Overlook -> Eagle Point -> dies cleanly at valley!)
        ([(-1550, -920, 370), (-1150, -260, 260), (-640, 320, 175), (-980, 1450, 215),
          (-1020, 2200, 235), (-860, 3100, 180), (-620, 3950, 92), (-320, 4680, 12)], 440.0),
        # 3. Northwind Backcountry Massif (Glacier Horn -> West Pass -> Northwind Spire -> Far West Rim)
        ([(-1550, -920, 355), (-2180, -160, 250), (-2680, 580, 415), (-3180, 1480, 345),
          (-3450, 2650, 295), (-3520, 3900, 240), (-3350, 5200, 180)], 590.0),
        # 4. Cedar Crest Forested Shoulder (Mount Juniper East -> Spruce Saddle -> Cedar Crest -> Mid-Lower Forest Spur)
        ([(0, -760, 225), (480, -120, 180), (880, 520, 145), (1480, 1350, 220),
          (1460, 2450, 155), (1240, 3520, 92), (820, 4360, 24)], 470.0),
        # 5. Silverhorn Eastern Outer Rim (Silverhorn Peak -> Sun Bowl Rim -> Far East Backcountry Wall)
        ([(2450, -280, 270), (3180, 360, 295), (3580, 1320, 310), (3540, 2560, 275),
          (3420, 3780, 225), (3180, 4950, 165)], 560.0),
        # 6. Northern Boundary Backdrop Ridge (natural steep alpine boundary wall north of summits)
        ([(-4096, -1720, 380), (-2200, -1680, 420), (0, -1650, 360), (2200, -1620, 340), (4096, -1580, 360)], 540.0),
    ]

    # Warp coordinates gently with macro noise so ridges meander organically while staying locked to every planned peak!
    wx_warp = (fbm_2d(gx * 0.00065, gz * 0.00065, octaves=3, seed=7) - 0.5) * 95.0
    wz_warp = (fbm_2d(gx * 0.00065 + 19.4, gz * 0.00065 + 8.1, octaves=3, seed=19) - 0.5) * 95.0
    # Damp warp near classic corridor AND near all 6 planned peak crests so every summit spawn sits cleanly on its peak!
    classic_box = (1.0 - smoothstep(140.0, 320.0, np.abs(gx))) * smoothstep(-160.0, -20.0, gz) * (1.0 - smoothstep(1260.0, 1460.0, gz))
    peak_lock = np.zeros_like(gx, dtype=np.float32)
    for pk in PEAKS:
        pd = np.sqrt((gx - pk["x"]) ** 2 + (gz - pk["z"]) ** 2)
        peak_lock = np.maximum(peak_lock, 1.0 - smoothstep(180.0, 460.0, pd))
    warp_damp = 1.0 - np.maximum(classic_box, peak_lock)
    g_wx = gx + wx_warp * warp_damp
    g_wz = gz + wz_warp * warp_damp

    ridge_lift = np.zeros_like(gx, dtype=np.float32)
    for poly, width in ridges:
        d, lift_val = min_dist_to_polyline_3d(g_wx, g_wz, poly)
        # Sharp alpine arête falloff with broad skiable mountain shoulders
        t = np.clip(d / width, 0.0, 3.5)
        profile = np.exp(-0.85 * (t ** 1.35))
        ridge_lift = np.maximum(ridge_lift, lift_val * profile)

    # Sculpt smooth summit caps right under each planned Peak so drops radiate downhill in every direction (zero backside bumps!)
    for pk in PEAKS:
        pd = np.sqrt((gx - pk["x"]) ** 2 + (gz - pk["z"]) ** 2)
        if pk["id"] == "mount_juniper":
            # Smooth natural summit dome peaking at (0, -760) (~+340 m / 3,460 m ASL), sloping steadily south toward (0, 0)!
            ridge_lift = np.maximum(ridge_lift, 140.0 * np.exp(-((pd / 380.0) ** 1.8)))
        elif pk["id"] == "cedar_crest":
            ridge_lift = np.maximum(ridge_lift, 245.0 * np.exp(-((pd / 460.0) ** 1.7)))

    # --- D. Real USGS Teton Geological Relief + Multi-Octave Alpine Crags ---
    teton_detail = load_teton_micro_geology(gx, gz)
    ridged_macro = ridged_fbm_2d(gx * 0.00095, gz * 0.00095, octaves=4, seed=57)
    ridged_med = ridged_fbm_2d(gx * 0.0028, gz * 0.0028, octaves=3, seed=103)
    rolling_mid = fbm_2d(gx * 0.0045, gz * 0.0045, octaves=4, seed=211) - 0.5

    # High-elevation peaks & ridges get crisp rocky relief while the macro ridge-and-valley skeleton
    # stays strictly in charge of drainage & peak elevations (preventing stray uphill walls!).
    alpine_factor = smoothstep(-780.0, 80.0, valley_floor + ridge_lift)
    valley_calm = 1.0 - smoothstep(4350.0, 5200.0, gz)
    # Keep Mount Juniper's direct south summit spine smoothly skiable into Juniper Ridge
    summit_spine_calm = 1.0 - 0.65 * (1.0 - smoothstep(90.0, 260.0, np.abs(gx))) * smoothstep(-820.0, -700.0, gz) * (1.0 - smoothstep(-60.0, 60.0, gz))

    geo_detail = (
        teton_detail * (16.0 + 22.0 * alpine_factor) * valley_calm * summit_spine_calm
        + (ridged_macro - 0.42) * (28.0 + 38.0 * alpine_factor) * valley_calm * summit_spine_calm
        + (ridged_med - 0.40) * (14.0 + 22.0 * alpine_factor) * valley_calm
        + rolling_mid * (16.0 * valley_calm + 5.0)
    )

    h = valley_floor + ridge_lift + geo_detail

    # --- E. Broad Sinuous Southern Glacial River Valley (z > 4800) ---
    # Organic meandering river corridor (ZERO rectangular edges!) where all 3 valleys converge cleanly!
    river_curve_z = 5360.0 + 230.0 * np.sin(gx * 0.00072 + 0.45) - 180.0 * np.cos(gx * 0.00042)
    dist_river = np.abs(gz - river_curve_z) + 0.12 * np.maximum(0.0, np.abs(gx - 150.0) - 2100.0)
    valley_open = np.exp(-((dist_river / 620.0) ** 2.2)) * smoothstep(4550.0, 5050.0, gz)
    target_floor = -1140.0 - 0.018 * (gz - 5150.0) + rolling_mid * 18.0 + (fbm_2d(gx * 0.0014, gz * 0.0014, 3, 307) - 0.5) * 26.0
    h = h * (1.0 - valley_open * 0.72) + target_floor * (valley_open * 0.72)

    # Gentle outer natural mountain boundary slopes near +/-3850 so world feels enclosed by natural ridges
    far_east_wall = smoothstep(3450.0, 4096.0, gx) * (150.0 + 160.0 * ridged_macro)
    far_west_wall = smoothstep(-3450.0, -4096.0, gx) * (160.0 + 180.0 * ridged_macro)
    south_rim = smoothstep(5960.0, 6392.0, gz) * (65.0 + 95.0 * ridged_macro)
    h += far_east_wall + far_west_wall + south_rim

    # --- F. Sculpt 10 Asymmetric Glacial Cirque Bowls ---
    print("  [2/6] Sculpting 10 glacial cirque bowls...")
    bowl_mask_all = np.zeros_like(gx, dtype=np.float32)
    for name, cx, cz, rx, rz, ang_deg, scoop, _ in BOWLS:
        rad = math.radians(ang_deg)
        ca, sa = math.cos(rad), math.sin(rad)
        dx = gx - cx
        dz = gz - cz
        lx = (dx * ca + dz * sa) / rx
        lz = (-dx * sa + dz * ca) / rz
        # Offset the drainage axis and narrow the throat below the snow apron.
        lx += 0.14 * np.sin(3.6 * lz + ca * 4.0) + 0.26 * (ridged_med - 0.5)
        lx *= 1.0 + 0.48 * smoothstep(0.1, 0.95, lz)
        r = np.sqrt(lx * lx + lz * lz)
        in_bowl = 1.0 - smoothstep(0.32, 1.05, r)
        # Keep the downhill outflow throat open (lz > 0.35 tapers smoothly into valley)
        outflow = 1.0 - 0.45 * smoothstep(0.25, 0.95, lz)
        # Staggered rock fins split the entry into chutes, with an open runout beneath.
        headwall = smoothstep(0.54, -0.75, lz)
        rim = np.exp(-((r - 0.92) / 0.19) ** 2) * headwall * (0.4 + ridged_med)
        ribs = np.maximum(0, 1 - np.abs(np.abs(lx + 0.09 * lz) - 0.46) / 0.21)
        apron = smoothstep(-1.16, -0.72, lz) * smoothstep(0.24, -0.42, lz)
        h += scoop * (rim + ribs * apron * (0.46 + ridged_med) - in_bowl * outflow * 0.72)
        bowl_mask_all = np.maximum(bowl_mask_all, in_bowl)

    # High wooded divides keep the three front valleys separate below treeline.
    # Leave low passes at the mid-stations and taper the spurs into the valley floor.
    for crest, width in [
        ([(-1120, 440, 0), (-1070, 990, 106), (-820, 1620, 0), (-1010, 2240, 96),
          (-1030, 2820, 146), (-1050, 3400, 120), (-870, 4220, 0)], 380),
        ([(1640, 260, 0), (1510, 920, 130), (1480, 1380, 68), (1620, 1780, 10),
          (1540, 2540, 133), (1420, 3050, 116), (1280, 3870, 65), (1000, 4550, 0)], 315),
    ]:
        d, rise = min_dist_to_polyline_3d(g_wx, g_wz, crest)
        h += rise * np.exp(-(d / width) ** 1.7)

    # A bench at the bottom, steep buttresses above, then a broken enclosing rim.
    for path, width in [(WEST_FORK, 540), (EAST_FORK, 460)]:
        side = slice(0, 850) if path is WEST_FORK else slice(1450, None)
        area = np.s_[:, side]
        d, floor = min_dist_to_polyline_3d(gx[area], gz[area], path)
        dist = d / width
        wall = (dist ** 1.55) * width * 0.66
        rib = ridged_med[area] - 0.45
        target = floor + wall + (rib * 92 + rolling_mid[area] * 38) * smoothstep(0.05, 0.75, dist)
        top = np.hypot(gx[area] - path[0][0], gz[area] - path[0][1])
        end = np.hypot(gx[area] - path[-1][0], gz[area] - path[-1][1])
        # Only cut the backside above the initial pass, retaining the front pistes.
        back = smoothstep(path[0][1] + 25, path[0][1] - 160, gz[area])
        aspect = np.maximum(back, smoothstep(270, 800, np.abs(gx[area] - path[0][0])))
        mix = aspect * smoothstep(25, 165, top) * smoothstep(60, 525, end) * smoothstep(1.18, 0.48, dist)
        h[area] += mix * (target - h[area])

    # --- G. Classic Juniper Corridor Regression Blend (z = 0..1280, |x| < 220) ---
    # Preserves 100% deterministic v0.2–v0.6 regression parity along Juniper Boulevard while
    # transitioning smoothly across a wide 420 m apron up to Mount Juniper Summit (0, -760)!
    classic_h = evaluate_classic_juniper_corridor(gx, gz)
    mx = 1.0 - smoothstep(130.0, 290.0, np.abs(gx - main_trail_x(gz)))
    mz = smoothstep(-420.0, -15.0, gz) * (1.0 - smoothstep(1275.0, 1460.0, gz))
    m_classic = mx * mz
    h = h * (1.0 - m_classic) + classic_h * m_classic

    # Spread the summit drop over the whole shoulder instead of a 50-degree
    # pitch break where the upper mountain meets the original ski course.
    t = np.clip(-gz / 760, 0, 1)
    spine = 121 * np.sin(t * math.pi) ** 2 - 92 * np.sin(2 * math.pi * t) * (1 - t)
    cross = gx - spine
    profile = 486 * (t + 0.44 * t * (1 - t) * (2 * t - 1))
    shoulder = (1 - smoothstep(55, 230, np.abs(cross))) * smoothstep(0, 0.14, t) * smoothstep(1, 0.86, t)
    h += shoulder * (profile + 0.00058 * cross ** 2 - h)
    return h.astype(np.float32), bowl_mask_all


def evaluate_classic_juniper_corridor(gx, gz):
    """Exact NumPy equivalent of v0.6 TerrainBlueprint.EvaluateBaseHeight inside the core
    corridor so SkiTests.MountainSupportsFullRunAndReset & RunCapture stay 100% locked."""
    base_drop = -0.37 * gz
    pitch_waves = 4.2 * np.sin(gz * 0.0095) - 5.2 * np.sin(gz * 0.014) + 2.3 * np.sin(gz * 0.044)
    # Keep z=1250..1360 gently continuing instead of kicking uphill, while preserving z<=1280 exact!
    valley_t = np.clip(gz - 1250.0, 0.0, 90.0)
    valley_floor = np.where(gz > 1250.0, 0.20 * valley_t, 0.0)

    trail_dist = np.abs(gx - main_trail_x(gz))
    main_w = 1.0 - smoothstep(14.0, 27.5, trail_dist)
    corridor_mask = smoothstep(14.0, 38.0, trail_dist)

    f_dist = np.abs(gx - forest_trail_x(gz))
    f_env = smoothstep(200.0, 245.0, gz) * smoothstep(1110.0, 1055.0, gz)
    forest_w = f_env * (1.0 - smoothstep(5.2, 10.5, f_dist))

    bx = (gx + 132.0) / 108.0
    bz = (gz - 405.0) / 315.0
    bowl_w = 1.0 - smoothstep(0.55, 1.12, np.sqrt(bx * bx + bz * bz))

    med = fbm_2d(gx * 0.0095 + 17.0, gz * 0.0085 + 9.0, octaves=3, seed=41)
    west_wall = np.where(gx < -15.0, (np.maximum(0.0, -gx - 18.0) * (0.048 + 0.12 * med) - 14.0 * bowl_w) * corridor_mask, 0.0)
    east_flank = np.where(gx > 15.0, (np.maximum(0.0, gx - 18.0) * (0.048 + 0.12 * med)) * corridor_mask, 0.0)
    trail_carve = -forest_w * 2.4
    subtle_wave = 0.34 * np.sin(gx * 0.13 + gz * 0.059)
    off_piste = (1.0 - np.maximum(main_w, forest_w)) * (med * 3.4)

    return (base_drop + pitch_waves + valley_floor + west_wall + east_flank + trail_carve + subtle_wave + off_piste).astype(np.float32)


# ==============================================================================
#  STEP 2: VECTORIZED THERMAL TALUS + HYDRAULIC GULLY EROSION
# ==============================================================================

def apply_alpine_erosion(h, gx, gz, iterations=20):
    """Fast vectorized thermal talus weathering + slope-driven hydraulic smoothing."""
    print(f"  [3/6] Simulating {iterations} passes of thermal talus & hydraulic erosion...")
    cell = WORLD_SPAN / (H_RES - 1)  # 4.0 m
    talus_diff = cell * 0.92  # ~42.5 deg rocky scree angle of repose

    # Protect exact classic Juniper Boulevard centerline from erosion drift
    protect = (np.abs(gx - main_trail_x(gz)) < 22.0) & (gz > -60.0) & (gz < 1310.0)
    orig_center = h[protect].copy()

    out = h.copy()
    for it in range(iterations):
        c = out[1:-1, 1:-1]
        n = out[:-2, 1:-1]
        s = out[2:, 1:-1]
        w = out[1:-1, :-2]
        e = out[1:-1, 2:]
        nw = out[:-2, :-2]
        ne = out[:-2, 2:]
        sw = out[2:, :-2]
        se = out[2:, 2:]

        avg = (n + s + w + e) * 0.15 + (nw + ne + sw + se) * 0.10
        max_d = np.maximum.reduce([np.abs(c - n), np.abs(c - s), np.abs(c - w), np.abs(c - e)])

        # Thermal relaxation on over-steep cliffs + mild concave fluvial incision in gullies
        lap = avg - c
        thermal = np.where(max_d > talus_diff, 0.34, 0.08)
        # Hydraulic gully accentuation on mid-steep drainage concavities (lap > 0 means concave gully!)
        gully_incise = np.where((lap > 0.12) & (max_d > 0.45) & (max_d < talus_diff * 1.1), -0.055 * np.minimum(lap, 2.5), 0.0)
        out[1:-1, 1:-1] = c + lap * thermal + gully_incise

    # Fractures vary along the ridge. Keep fluting off the Juniper summit apron.
    dz, dx = np.gradient(out, cell)
    cliff = smoothstep(0.52, 1.06, np.hypot(dx, dz)) * smoothstep(220, 400, np.abs(gx))
    warp = 80 * (fbm_2d(gx / 175, gz / 210, 3, 311) - 0.5)
    ribs = ridged_fbm_2d((gx - 0.31 * gz + warp) / 95, (gz + 0.31 * gx) / 230, 3, 507)
    talus = fbm_2d((gx + warp) / 48, gz / 40, 3, 651)
    out += cliff * (28 * (ribs - 0.4) + 9 * (talus - 0.5))
    out[protect] = orig_center
    return out


# ==============================================================================
#  STEP 3: CARVE 60 BENCHED GROOMED TRAILS + JUNCTION TERRACES + TERRAIN PARKS
# ==============================================================================

def sample_height_grid(h, x, z):
    u = np.clip((x - WORLD_MIN_X) / WORLD_SPAN, 0.0, 0.99999) * (H_RES - 1)
    v = np.clip((z - WORLD_MIN_Z) / WORLD_SPAN, 0.0, 0.99999) * (H_RES - 1)
    i0 = u.astype(np.int32)
    j0 = v.astype(np.int32)
    tx = u - i0
    ty = v - j0
    return (
        h[j0, i0] * (1 - tx) * (1 - ty)
        + h[j0, i0 + 1] * tx * (1 - ty)
        + h[j0 + 1, i0] * (1 - tx) * ty
        + h[j0 + 1, i0 + 1] * tx * ty
    )


def carve_trails_and_villages(h, gx, gz, trail_defs):
    """Side-hill bench all 60 groomed trails with smooth monotonic elevation profiles,
    grade open junctions/run-outs & terrain park aprons, and record exact trail masks + UVs."""
    print(f"  [4/6] Carving {len(trail_defs)} named groomed trails, junctions & terrain parks...")

    # Allocate high-res trail masks at H_RES, then downsample cleanly to M_RES for runtime!
    groomed_w = np.zeros_like(h, dtype=np.float32)
    trail_cross = np.zeros_like(h, dtype=np.float32)
    trail_along = np.zeros_like(h, dtype=np.float32)
    trail_id_map = np.zeros(h.shape, dtype=np.uint8)
    best_trail_w = np.zeros_like(h, dtype=np.float32)

    cell = WORLD_SPAN / (H_RES - 1)
    trail_stats = []

    # First grade junctions & gentle run-out terraces so trails connect directly onto flat ground!
    village_mask = np.zeros_like(h, dtype=np.float32)
    for v in VILLAGES:
        vx, vz, fr, br = v["x"], v["z"], v["flatR"], v["blendR"]
        dist = np.sqrt((gx - vx) ** 2 + (gz - vz) ** 2)
        m = 1.0 - smoothstep(fr, br, dist)
        center_h = float(sample_height_grid(h, np.array([vx]), np.array([vz]))[0])
        # Subtle 1.5 deg natural downhill drainage across junctions (never a harsh artificial pancake)
        target_y = center_h - (gz - vz) * 0.022
        h = h * (1.0 - m * 0.90) + target_y * (m * 0.90)
        v["elevationY"] = round(center_h, 2)
        v["elevationASL"] = round(ELEV_DATUM + center_h, 1)
        if v["kind"] in ("MainBase", "SecondaryBase", "Junction"):
            village_mask = np.maximum(village_mask, 1.0 - smoothstep(fr * 0.78, fr * 1.15, dist))

    # Carve each of the 60 named ski trails cleanly into the mountain!
    for tid, (name, diff, width, region, ctrl_pts) in enumerate(trail_defs, start=1):
        if tid > 2 and diff < 3:
            width = round(width * (0.83, 0.77, 0.75)[diff], 1)
        poly = sample_catmull_rom(ctrl_pts, samples_per_seg=14)
        px = poly[:, 0]
        pz = poly[:, 1]
        seg_dx = np.diff(px)
        seg_dz = np.diff(pz)
        seg_len = np.sqrt(seg_dx ** 2 + seg_dz ** 2)
        arclen = np.concatenate([[0.0], np.cumsum(seg_len)])
        total_len = float(arclen[-1])

        raw_y = sample_height_grid(h, px, pz)
        # Split each uphill obstruction between cutting the crest and filling the hollow.
        # Preserve the approach elevations at junctions and limit earthwork on traverses.
        grade = min(0.075, max(0, (raw_y[0] - raw_y[-1]) / total_len * 0.55))
        profile = raw_y + grade * arclen
        lo = np.minimum.accumulate(profile)
        hi = np.maximum.accumulate(profile[::-1])[::-1]
        target = np.clip((lo + hi) / 2, profile[-1], profile[0]) - grade * arclen
        smooth_y = np.convolve(np.pad(target, 3, mode="reflect", reflect_type="odd"), np.ones(7) / 7, mode="valid")
        smooth_y = np.clip(smooth_y, raw_y - 36, raw_y + 36)

        # Bounding box in grid indices for ultra-fast localized rasterization!
        half_w = width * 0.5
        pad = half_w + 62.0
        ix0 = max(0, int((px.min() - pad - WORLD_MIN_X) / cell))
        ix1 = min(H_RES - 1, int((px.max() + pad - WORLD_MIN_X) / cell) + 1)
        iz0 = max(0, int((pz.min() - pad - WORLD_MIN_Z) / cell))
        iz1 = min(H_RES - 1, int((pz.max() + pad - WORLD_MIN_Z) / cell) + 1)

        sub_x = gx[iz0:iz1 + 1, ix0:ix1 + 1]
        sub_z = gz[iz0:iz1 + 1, ix0:ix1 + 1]

        best_d2 = np.full(sub_x.shape, 1e18, dtype=np.float32)
        best_signed = np.zeros(sub_x.shape, dtype=np.float32)
        best_arc = np.zeros(sub_x.shape, dtype=np.float32)
        best_y = np.zeros(sub_x.shape, dtype=np.float32)

        for k in range(len(px) - 1):
            ax, az = px[k], pz[k]
            bx, bz = px[k + 1], pz[k + 1]
            dx, dz = bx - ax, bz - az
            l2 = dx * dx + dz * dz + 1e-6
            inv_l = 1.0 / math.sqrt(l2)
            t = np.clip(((sub_x - ax) * dx + (sub_z - az) * dz) / l2, 0.0, 1.0)
            cx = ax + dx * t
            cz = az + dz * t
            rx = sub_x - cx
            rz = sub_z - cz
            d2 = rx * rx + rz * rz
            mask = d2 < best_d2
            if np.any(mask):
                # Signed cross-trail offset (right = +)
                nx_r = dz * inv_l
                nz_r = -dx * inv_l
                signed = rx * nx_r + rz * nz_r
                best_d2 = np.where(mask, d2, best_d2)
                best_signed = np.where(mask, signed, best_signed)
                best_arc = np.where(mask, arclen[k] + (arclen[k + 1] - arclen[k]) * t, best_arc)
                best_y = np.where(mask, smooth_y[k] + (smooth_y[k + 1] - smooth_y[k]) * t, best_y)

        dist = np.sqrt(best_d2)
        # Groomed corduroy surface mask
        edge = half_w * (1 + 0.12 * np.sin(best_arc * 0.026 + tid) + 0.09 * np.cos(best_arc * 0.057))
        w_groom = 1.0 - smoothstep(edge - 2.0, edge + 4.0, dist)
        # Side-hill benching mask (feathered gently out past trail edge so snow cuts feel organic!)
        # Preserve classic Juniper Boulevard & Timberline Cut untouched (already exact!)
        if name not in ("Juniper Boulevard", "Timberline Cut", "Bumps Alley"):
            cut = np.abs(best_y - h[iz0:iz1 + 1, ix0:ix1 + 1])
            bench_w = 1.0 - smoothstep(edge * 0.84, edge + np.minimum(60, 21 + cut * 1.65), dist)
            # Don't disturb classic Juniper corridor regression centerline
            not_classic = ~((np.abs(sub_x - main_trail_x(sub_z)) < 26.0) & (sub_z > -40.0) & (sub_z < 1300.0))
            bench_strength = 0.98 if diff <= 1 else (0.96 if diff == 2 else 0.92)
            bw = bench_w * bench_strength * not_classic
            h[iz0:iz1 + 1, ix0:ix1 + 1] = h[iz0:iz1 + 1, ix0:ix1 + 1] * (1.0 - bw) + best_y * bw

        # Update global trail masks & nearest-trail corduroy UVs
        sub_gm = groomed_w[iz0:iz1 + 1, ix0:ix1 + 1]
        if diff < 3:  # Double-black couloirs remain rugged natural snow rather than machine-corduroy!
            groomed_w[iz0:iz1 + 1, ix0:ix1 + 1] = np.maximum(sub_gm, w_groom)
        sub_best = best_trail_w[iz0:iz1 + 1, ix0:ix1 + 1]
        take = w_groom > sub_best
        best_trail_w[iz0:iz1 + 1, ix0:ix1 + 1] = np.where(take, w_groom, sub_best)
        trail_cross[iz0:iz1 + 1, ix0:ix1 + 1] = np.where(take, best_signed, trail_cross[iz0:iz1 + 1, ix0:ix1 + 1])
        trail_along[iz0:iz1 + 1, ix0:ix1 + 1] = np.where(take, best_arc, trail_along[iz0:iz1 + 1, ix0:ix1 + 1])
        trail_id_map[iz0:iz1 + 1, ix0:ix1 + 1] = np.where(take & (w_groom > 0.25), tid, trail_id_map[iz0:iz1 + 1, ix0:ix1 + 1])

        # Compute actual post-carve vertical drop & gradient stats
        final_y = sample_height_grid(h, px, pz)
        vert_drop = float(final_y[0] - final_y[-1])
        seg_slopes = np.degrees(np.arctan2(np.maximum(0.0, -np.diff(final_y)), np.maximum(1.0, seg_len)))
        poles = []
        if tid > 2 and diff != 4:
            for d in np.arange(38, total_len - 24, 54 if diff < 3 else 88):
                x, z = np.interp(d, arclen, px), np.interp(d, arclen, pz)
                k = np.searchsorted(arclen, d) - 1
                yaw = math.degrees(math.atan2(seg_dx[k], seg_dz[k]))
                poles.extend(round(float(v), 1) for v in (x, z, yaw))
        trail_stats.append({
            "poles": poles,
            "id": tid,
            "name": name,
            "difficulty": diff,
            "width": width,
            "region": region,
            "lengthM": round(total_len, 1),
            "verticalDropM": round(vert_drop, 1),
            "avgSlopeDeg": round(float(np.mean(seg_slopes)), 1),
            "maxSlopeDeg": round(float(np.percentile(seg_slopes, 95)), 1),
            "start": [round(float(px[0]), 1), round(float(pz[0]), 1)],
            "end": [round(float(px[-1]), 1), round(float(pz[-1]), 1)],
            "points": [[round(float(x), 1), round(float(z), 1)] for x, z in ctrl_pts],
        })

    # Grade organic, gently curved freestyle Terrain Park corridors with seamless downhill 12-14 deg pitch!
    park_mask = np.zeros_like(h, dtype=np.float32)
    for pk in TERRAIN_PARKS:
        cx, zs, ze, hw = pk["x"], pk["zStart"], pk["zEnd"], pk["halfWidth"]
        t_z = np.clip((gz - (zs - 60.0)) / max(1.0, (ze + 60.0) - (zs - 60.0)), 0.0, 1.0)
        # Organic curved centerline & natural rounded snow clearing silhouette
        curve_x = cx + 22.0 * np.sin(np.clip((gz - zs) / max(1.0, ze - zs), 0.0, 1.0) * math.pi * 1.5)
        eff_hw = hw * (0.76 + 0.24 * np.sin(t_z * math.pi))
        in_z = smoothstep(zs - 110.0, zs - 20.0, gz) * (1.0 - smoothstep(ze + 20.0, ze + 110.0, gz))
        in_x = 1.0 - smoothstep(eff_hw * 0.78, eff_hw + 44.0, np.abs(gx - curve_x))
        pm = in_z * in_x
        # Anchor top smoothly to natural entry elevation (NEVER kick uphill!) and grade strictly downhill!
        y0 = float(sample_height_grid(h, np.array([cx]), np.array([zs - 60.0]))[0])
        y1_nat = float(sample_height_grid(h, np.array([cx]), np.array([ze + 60.0]))[0])
        min_drop = ((ze + 60.0) - (zs - 60.0)) * 0.17
        y1 = min(y1_nat, y0 - min_drop)
        ideal_y = y0 + (y1 - y0) * t_z
        h = h * (1.0 - pm * 0.96) + ideal_y * (pm * 0.96)
        groomed_w = np.maximum(groomed_w, pm * 0.95)
        park_mask = np.maximum(park_mask, pm)

    return h.astype(np.float32), groomed_w, trail_cross, trail_along, trail_id_map, village_mask, park_mask, trail_stats


# ==============================================================================
#  STEP 4: COMPUTE BIOME, FOREST, ROCK & REGION MASKS
# ==============================================================================

def compute_world_masks(h, gx, gz, groomed_w, bowl_mask, village_mask, park_mask):
    """Build elevation-dependent forest ecosystems, exposed granite cliffs, glade spacing,
    treeline transitions, and region ID lookup."""
    print("  [5/6] Computing elevation-dependent forests, cliffs, glades & regions...")
    cell = WORLD_SPAN / (H_RES - 1)
    dy_dx = np.gradient(h, cell, axis=1)
    dy_dz = np.gradient(h, cell, axis=0)
    normal_y = 1.0 / np.sqrt(dy_dx ** 2 + 1.0 + dy_dz ** 2)

    elev_asl = ELEV_DATUM + h

    # A snow-bearing incline stays snow at any elevation. Joints break up the
    # threshold on steep facets, with an uninterrupted snow lane through chutes.
    joints = fbm_2d(gx * 0.026, gz * 0.019, octaves=3, seed=71)
    rock_w = smoothstep(0.765, 0.585, normal_y + (joints - 0.5) * 0.24)
    rock_w *= (1 - groomed_w) * (1 - village_mask) * (1 - park_mask)

    # 2. Natural Elevation-Dependent Forest Ecosystems
    # Treeline: dense forests below 2,950 m, tapering organically across 3,050..3,270 m with noise!
    treeline_var = (fbm_2d(gx * 0.0018, gz * 0.0018, octaves=3, seed=89) - 0.5) * 180.0
    treeline = 1.0 - smoothstep(3050.0 + treeline_var, 3270.0 + treeline_var, elev_asl)
    # Irregular natural groves, glades & meadow clearings (NEVER uniform grids!)
    grove_macro = fbm_2d(gx * 0.0028, gz * 0.0028, octaves=4, seed=137)
    grove_med = fbm_2d(gx * 0.0095, gz * 0.0095, octaves=3, seed=179)
    natural_clumps = smoothstep(0.14, 0.56, grove_macro * 0.52 + grove_med * 0.48)

    # Extra lush forests across Cedar Crest & Lower Mountain; spaced skiable glades in glade zones!
    cedar_boost = 1.0 + 0.35 * (1.0 - smoothstep(450.0, 1150.0, np.sqrt((gx - 1480.0) ** 2 + (gz - 1650.0) ** 2)))
    lower_forest = smoothstep(1100.0, 2600.0, gz) * 0.25
    # Open bowls, steep granite, groomed runs, terrain parks & junctions stay tree-free!
    slope_ok = smoothstep(0.68, 0.84, normal_y)
    bowl_clear = 1.0 - smoothstep(0.32, 0.82, bowl_mask)
    trail_clear = 1.0 - smoothstep(0.12, 0.56, groomed_w)
    village_clear = 1.0 - smoothstep(0.08, 0.40, village_mask)
    park_clear = 1.0 - smoothstep(0.05, 0.30, park_mask)
    # Keep classic Bumps Alley clear of trees too
    bumps_r = np.sqrt(((gx + 76.0) / 56.0) ** 2 + ((gz - 920.0) / 185.0) ** 2)
    bumps_clear = smoothstep(0.55, 1.05, bumps_r)
    # Keep EnvTestArea meadow around (0, 1315..1355) clear
    env_r = np.sqrt(((gx) / 55.0) ** 2 + ((gz - 1330.0) / 55.0) ** 2)
    env_clear = smoothstep(0.65, 1.15, env_r)

    forest_w = np.clip(
        (natural_clumps + lower_forest) * cedar_boost * treeline * slope_ok
        * bowl_clear * trail_clear * village_clear * park_clear * bumps_clear * env_clear
        * (1.0 - smoothstep(0.30, 0.60, rock_w)),
        0.0, 1.0
    )

    # 3. Surface / Special Flags Byte (A channel of WorldMaskmap):
    # Bits / values: 0..63 = normal powder/snow, 64..127 = wind-scoured ice/hardpack,
    #                128..191 = alpine bowl powder, 192..223 = terrain park, 224..255 = junction / runout
    wind_noise = fbm_2d(gx * 0.012, gz * 0.012, octaves=3, seed=233)
    ice_w = (1.0 - groomed_w) * smoothstep(0.68, 0.86, wind_noise) * smoothstep(2850.0, 3280.0, elev_asl) * (1.0 - bowl_mask * 0.85)
    flags = np.zeros(h.shape, dtype=np.uint8)
    flags = np.where(ice_w > 0.35, 96, flags)
    flags = np.where(bowl_mask > 0.35, 160, flags)
    flags = np.where(park_mask > 0.35, 208, flags)
    flags = np.where(village_mask > 0.35, 240, flags)

    # 4. Region ID map (for HUD location names anywhere across the 64 km^2 world!)
    # Region IDs:
    #   0 = Juniper Valley, 1..6 = 6 Peaks, 7..16 = 10 Bowls, 17..28 = 12 Backcountry Regions,
    #   29 = Cascade Terrain Park, 30 = Silverhorn Park, 31 = Juniper Base,
    #   32 = Silverhorn Base, 33 = Juniper Junction, 34 = Silverhorn Junction
    region_id = np.zeros(h.shape, dtype=np.uint8)
    # Assign broad backcountry regions first
    for bc in BACKCOUNTRY_REGIONS:
        d = np.sqrt((gx - bc["x"]) ** 2 + (gz - bc["z"]) ** 2)
        region_id = np.where(d < bc["r"], 16 + bc["id"], region_id)
    # Peaks
    for idx, pk in enumerate(PEAKS, start=1):
        d = np.sqrt((gx - pk["x"]) ** 2 + (gz - pk["z"]) ** 2)
        region_id = np.where(d < 440.0, idx, region_id)
    # Bowls
    for idx, (_, cx, cz, rx, rz, ang, _, _) in enumerate(BOWLS, start=7):
        rad = math.radians(ang)
        dx, dz = gx - cx, gz - cz
        lx = (dx * math.cos(rad) + dz * math.sin(rad)) / rx
        lz = (-dx * math.sin(rad) + dz * math.cos(rad)) / rz
        region_id = np.where((lx * lx + lz * lz) < 0.82, idx, region_id)
    # Only the even rows and columns are exported to the 8 m mask.
    for idx, path in enumerate((WEST_FORK, EAST_FORK), start=35):
        d, _ = min_dist_to_polyline_3d(gx[::2, ::2], gz[::2, ::2], path)
        region_id[::2, ::2][d < 305] = idx
    # Parks & Villages take highest priority
    region_id = np.where(park_mask > 0.35, np.where(gx < 1200.0, 29, 30), region_id)
    for idx, v in enumerate(VILLAGES[:4], start=31):
        d = np.sqrt((gx - v["x"]) ** 2 + (gz - v["z"]) ** 2)
        region_id = np.where(d < v["blendR"] * 0.92, idx, region_id)

    return forest_w.astype(np.float32), rock_w.astype(np.float32), flags, region_id


# ==============================================================================
#  STEP 5: RENDER MASTER DEVELOPMENT MAP & IN-GAME TOPOGRAPHIC TRAIL MAP
# ==============================================================================

def render_maps(h, gx, gz, groomed_w, forest_w, rock_w, village_mask, park_mask, trail_stats):
    print("  [6/6] Rendering 2K Master Plan Map & 1K In-Game Topographic Ski Map...")
    cell = WORLD_SPAN / (H_RES - 1)
    # Downsample to 1024x1024 for crisp cartographic hillshading
    step = 2
    hs = h[::step, ::step][:1024, :1024]
    gm = groomed_w[::step, ::step][:1024, :1024]
    fm = forest_w[::step, ::step][:1024, :1024]
    rm = rock_w[::step, ::step][:1024, :1024]
    vm = village_mask[::step, ::step][:1024, :1024]
    pm = park_mask[::step, ::step][:1024, :1024]

    dy_dx = np.gradient(hs, cell * step, axis=1)
    dy_dz = np.gradient(hs, cell * step, axis=0)
    inv_n = 1.0 / np.sqrt(dy_dx ** 2 + 1.0 + dy_dz ** 2)
    nx, ny, nz = -dy_dx * inv_n, inv_n, -dy_dz * inv_n

    # Crisp morning alpine hillshade (sun from southeast/south-southeast)
    lx, ly, lz = 0.42, 0.72, 0.55
    l_len = math.sqrt(lx * lx + ly * ly + lz * lz)
    shade = np.clip((nx * lx + ny * ly + nz * lz) / l_len * 0.65 + 0.35, 0.10, 1.0)

    # Rich dark alpine slate-blue topographic palette matching Backcountry UI!
    r = 0.14 + 0.42 * shade
    g = 0.21 + 0.46 * shade
    b = 0.30 + 0.48 * shade

    # Forest green-pine tint
    f_tint = np.clip(fm * 0.75, 0.0, 0.72)
    r = r * (1 - f_tint) + (0.09 + 0.14 * shade) * f_tint
    g = g * (1 - f_tint) + (0.24 + 0.24 * shade) * f_tint
    b = b * (1 - f_tint) + (0.21 + 0.20 * shade) * f_tint

    # Exposed alpine granite charcoal-slate
    r_tint = np.clip(rm * 0.78, 0.0, 0.78)
    r = r * (1 - r_tint) + (0.20 + 0.18 * shade) * r_tint
    g = g * (1 - r_tint) + (0.22 + 0.19 * shade) * r_tint
    b = b * (1 - r_tint) + (0.27 + 0.21 * shade) * r_tint

    # Bright snow groomed trail ribbons
    g_tint = np.clip(gm * 0.62, 0.0, 0.62)
    r = r * (1 - g_tint) + 0.78 * g_tint
    g = g * (1 - g_tint) + 0.90 * g_tint
    b = b * (1 - g_tint) + 0.96 * g_tint

    # Subtle Terrain Parks & Village highlights on topographic map
    p_tint = np.clip(pm * 0.34, 0.0, 0.34)
    r = r * (1 - p_tint) + 0.96 * p_tint
    g = g * (1 - p_tint) + 0.68 * p_tint
    b = b * (1 - p_tint) + 0.28 * p_tint

    v_tint = np.clip(vm * 0.12, 0.0, 0.12)
    r = r * (1 - v_tint) + 0.96 * v_tint
    g = g * (1 - v_tint) + 0.78 * v_tint
    b = b * (1 - v_tint) + 0.44 * v_tint

    # Topographic contour lines: crisp 50 m minor & 200 m major contours!
    elev_asl = ELEV_DATUM + hs
    c50 = np.abs(((elev_asl / 50.0) + 0.5) % 1.0 - 0.5) < 0.032
    c200 = np.abs(((elev_asl / 200.0) + 0.5) % 1.0 - 0.5) < 0.020
    r = np.where(c50, r * 0.80 + 0.14, r)
    g = np.where(c50, g * 0.82 + 0.18, g)
    b = np.where(c50, b * 0.84 + 0.22, b)
    r = np.where(c200, r * 0.62 + 0.34, r)
    g = np.where(c200, g * 0.64 + 0.38, g)
    b = np.where(c200, b * 0.68 + 0.42, b)

    # Note: image row 0 = north (WORLD_MIN_Z = -1800, summits at top!), row 1023 = south (valleys at bottom!)
    rgb = np.stack([np.clip(r * 255, 0, 255), np.clip(g * 255, 0, 255), np.clip(b * 255, 0, 255)], axis=-1).astype(np.uint8)
    base_img = Image.fromarray(rgb, mode="RGB")

    def world_to_px(x, z, size):
        u = (x - WORLD_MIN_X) / WORLD_SPAN
        v = (z - WORLD_MIN_Z) / WORLD_SPAN
        return (u * (size - 1), v * (size - 1))

    # --- 1. Clean 1024x1024 In-Game Interactive Topographic Ski Trail Map ---
    ingame = base_img.copy()
    draw_ig = ImageDraw.Draw(ingame, "RGBA")
    diff_colors = {
        0: (72, 214, 128, 220),   # Green
        1: (76, 178, 255, 225),   # Blue
        2: (36, 44, 58, 235),     # Black
        3: (18, 22, 32, 245),     # Double Black
        4: (255, 152, 46, 235),   # Terrain Park
    }
    for tr in trail_stats:
        poly = sample_catmull_rom(tr["points"], samples_per_seg=8)
        coords = [world_to_px(p[0], p[1], 1024) for p in poly]
        col = diff_colors[tr["difficulty"]]
        casing = (230, 243, 255, 205) if tr["difficulty"] >= 2 else (10, 30, 36, 190)
        draw_ig.line(coords, fill=casing, width=5)
        draw_ig.line(coords, fill=col, width=3)

    # Lift corridors
    for lift in LIFT_CORRIDORS:
        p0 = world_to_px(lift["start"][0], lift["start"][1], 1024)
        p1 = world_to_px(lift["end"][0], lift["end"][1], 1024)
        draw_ig.line([p0, p1], fill=(246, 178, 72, 185), width=2)

    # Summit icons
    for pk in PEAKS:
        px, py = world_to_px(pk["x"], pk["z"], 1024)
        draw_ig.polygon([(px, py - 7), (px - 6, py + 5), (px + 6, py + 5)], fill=(255, 255, 255, 240), outline=(22, 38, 56, 255))

    # Name basins in open map space. Drop pins and the current position are live overlays.
    try:
        label_font = ImageFont.truetype("/System/Library/Fonts/Helvetica.ttc", 22)
    except OSError:
        label_font = ImageFont.load_default()
    for name, x, z in [
        ("HIDDEN FORK", -3110, -390), ("PINE HOLLOW", -2260, 3610),
        ("GLACIER", -1220, 355), ("JUNIPER", -210, 2990),
        ("CEDAR CREST", 1280, 2160), ("SILVERHORN", 2490, 1510),
        ("EAST FORK", 3400, 16),
    ]:
        draw_ig.text(world_to_px(x, z, 1024), name, anchor="mm", font=label_font,
                     fill="white", stroke_width=3, stroke_fill=(9, 28, 43, 218))
    ingame.save(TERRAIN_DIR / "WorldTopoMap.png")

    # --- 2. High-Resolution 2048x2048 Labeled Development Master Plan Map ---
    master = base_img.resize((2048, 2048), Image.Resampling.BICUBIC)
    draw = ImageDraw.Draw(master, "RGBA")

    # Draw subtle 1 km coordinate grid
    for km_x in range(-4000, 4001, 1000):
        x0, _ = world_to_px(km_x, WORLD_MIN_Z, 2048)
        draw.line([(x0, 0), (x0, 2047)], fill=(180, 220, 245, 42), width=1)
    for km_z in range(-1000, 6001, 1000):
        _, y0 = world_to_px(WORLD_MIN_X, km_z, 2048)
        draw.line([(0, y0), (2047, y0)], fill=(180, 220, 245, 42), width=1)

    # Trails
    for tr in trail_stats:
        poly = sample_catmull_rom(tr["points"], samples_per_seg=10)
        coords = [world_to_px(p[0], p[1], 2048) for p in poly]
        col = diff_colors[tr["difficulty"]]
        if tr["difficulty"] >= 2:
            draw.line(coords, fill=(235, 244, 252, 180), width=6)
        draw.line(coords, fill=col, width=3)

    # Lift corridors
    for lift in LIFT_CORRIDORS:
        p0 = world_to_px(lift["start"][0], lift["start"][1], 2048)
        p1 = world_to_px(lift["end"][0], lift["end"][1], 2048)
        draw.line([p0, p1], fill=(255, 194, 74, 220), width=4)
        for p in (p0, p1):
            draw.rectangle([p[0] - 6, p[1] - 6, p[0] + 6, p[1] + 6], fill=(255, 194, 74, 255), outline=(20, 28, 40, 255), width=2)

    try:
        font_lg = ImageFont.truetype("/System/Library/Fonts/Helvetica.ttc", 26)
        font_md = ImageFont.truetype("/System/Library/Fonts/Helvetica.ttc", 20)
        font_sm = ImageFont.truetype("/System/Library/Fonts/Helvetica.ttc", 16)
    except Exception:
        font_lg = font_md = font_sm = ImageFont.load_default()

    def label_box(x, y, text, font, fg=(255, 255, 255, 255), bg=(14, 24, 38, 195)):
        bbox = draw.textbbox((x, y), text, font=font)
        pad = 5
        draw.rectangle([bbox[0] - pad, bbox[1] - pad, bbox[2] + pad, bbox[3] + pad], fill=bg)
        draw.text((x, y), text, font=font, fill=fg)

    # Bowls
    for name, cx, cz, rx, rz, ang, _, _ in BOWLS:
        bx, by = world_to_px(cx, cz, 2048)
        label_box(bx - 55, by - 10, name.upper(), font_sm, fg=(164, 232, 255, 245), bg=(16, 36, 56, 170))

    # Backcountry regions
    for bc in BACKCOUNTRY_REGIONS:
        bx, by = world_to_px(bc["x"], bc["z"], 2048)
        label_box(bx - 60, by + 16, f"[BC] {bc['name']}", font_sm, fg=(214, 232, 185, 235), bg=(22, 34, 28, 165))

    for name, x, z in [("HIDDEN FORK", -3000, -780), ("EAST FORK", 3160, -560)]:
        draw.text(world_to_px(x, z, 2048), name, anchor="mm", font=font_md,
                  fill="white", stroke_width=3, stroke_fill=(9, 28, 43, 218))

    # Peaks
    for pk in PEAKS:
        px, py = world_to_px(pk["x"], pk["z"], 2048)
        draw.polygon([(px, py - 14), (px - 12, py + 10), (px + 12, py + 10)], fill=(255, 255, 255, 255), outline=(15, 25, 40, 255))
        label_box(px + 14, py - 16, f"{pk['name']} ({pk['elevationASL']:.0f} m)", font_md, fg=(255, 255, 255, 255), bg=(14, 24, 42, 225))

    # Junctions
    for v in VILLAGES:
        vx, vy = world_to_px(v["x"], v["z"], 2048)
        draw.ellipse([vx - 11, vy - 11, vx + 11, vy + 11], fill=(250, 165, 50, 255), outline=(255, 255, 255, 255), width=3)
        title = f"{v['name']} ({v['elevationASL']:.0f} m)"
        width = draw.textlength(title, font=font_md)
        x = vx + 14 if vx + width < 2024 else vx - 14 - width
        label_box(x, vy - 12, title, font_md, fg=(255, 220, 150, 255), bg=(32, 22, 12, 220))

    # Keep the northwest drainage visible above the legend.
    draw.rectangle([28, 1868, 890, 2018], fill=(12, 22, 36, 225), outline=(150, 225, 245, 200), width=2)
    draw.text((48, 1882), "BACKCOUNTRY - JUNIPER-CASCADE ALPINE RANGE (8.2 x 8.2 KM)", font=font_lg, fill=(255, 255, 255, 255))
    draw.text((48, 1920), "6 Peaks  |  10 Alpine Bowls  |  60 Named Ski Runs  |  12 Backcountry Zones  |  2 Parks  |  6 Hubs", font=font_sm, fill=(164, 232, 250, 255))
    draw.text((48, 1950), "GREEN: Easy Cruiser   BLUE: Intermediate   BLACK: Advanced/Expert   ORANGE: Parks/Lifts   1 km Grid", font=font_sm, fill=(220, 232, 242, 255))
    draw.text((48, 1980), "Vertical Relief: ~1,750 m (Glacier Horn 3,720 m down to Pine Hollow & Juniper Base 1,980 m)", font=font_sm, fill=(255, 205, 130, 255))

    master.save(DOC_DIR / "WorldMasterPlanMap.png")
    print(f"  Saved {TERRAIN_DIR / 'WorldTopoMap.png'} and {DOC_DIR / 'WorldMasterPlanMap.png'}")


# ==============================================================================
#  MAIN PIPELINE
# ==============================================================================

def main():
    t0 = time.time()
    print("=== Backcountry v0.7 Alpine World Builder (8,192 m x 8,192 m) ===")

    xs = np.linspace(WORLD_MIN_X, WORLD_MAX_X, H_RES, dtype=np.float32)
    zs = np.linspace(WORLD_MIN_Z, WORLD_MAX_Z, H_RES, dtype=np.float32)
    gx, gz = np.meshgrid(xs, zs)

    h, bowl_mask = generate_macro_heightfield(gx, gz)
    h = apply_alpine_erosion(h, gx, gz, iterations=20)

    trail_defs = build_trail_definitions()
    h, groomed_w, trail_cross, trail_along, trail_id_map, village_mask, park_mask, trail_stats = \
        carve_trails_and_villages(h, gx, gz, trail_defs)

    # Record actual generated elevations for peaks, bowls & spawns!
    for pk in PEAKS:
        py = float(sample_height_grid(h, np.array([pk["x"]]), np.array([pk["z"]]))[0])
        pk["elevationY"] = round(py, 2)
        pk["elevationASL"] = round(ELEV_DATUM + py, 1)
    for sp in SPAWNS:
        sy = float(sample_height_grid(h, np.array([sp["x"]]), np.array([sp["z"]]))[0])
        sp["elevationY"] = round(sy, 2)
        sp["elevationASL"] = round(ELEV_DATUM + sy, 1)

    forest_w, rock_w, flags, region_id = compute_world_masks(h, gx, gz, groomed_w, bowl_mask, village_mask, park_mask)

    for lift in LIFT_CORRIDORS:
        x0, z0 = lift["start"]
        vx, vz = np.subtract(lift["end"], lift["start"])
        t = np.clip(((gx - x0) * vx + (gz - z0) * vz) / (vx * vx + vz * vz), 0, 1)
        forest_w *= smoothstep(11, 15, np.hypot(gx - x0 - t * vx, gz - z0 - t * vz))
    forest_w[trail_id_map != 0] = 0
    rock_w[trail_id_map != 0] = 0
    render_maps(h, gx, gz, groomed_w, forest_w, rock_w, village_mask, park_mask, trail_stats)

    # Check the finished terrain after crossing trails and park grading.
    for name, _, _, _, points in trail_defs:
        route = sample_catmull_rom(points, 60)
        y = sample_height_grid(h, *route.T)
        climb = float(np.max(y - np.minimum.accumulate(y)))
        if climb > 3:
            print(f"  Uphill section on {name}: {climb:.1f} m")

    # --- Export compact Unity binary assets ---
    min_y = float(h.min())
    max_y = float(h.max())
    span_y = max(1.0, max_y - min_y)
    h_u16 = np.round(np.clip((h - min_y) / span_y, 0.0, 1.0) * 65535.0).astype("<u2")
    (TERRAIN_DIR / "WorldHeightmap.bytes").write_bytes(h_u16.tobytes())

    # Downsample masks cleanly from 2049 -> 1025 (step 2)
    gm_m = np.round(np.clip(groomed_w[::2, ::2], 0.0, 1.0) * 255.0).astype(np.uint8)
    fm_m = np.round(np.clip(forest_w[::2, ::2], 0.0, 1.0) * 255.0).astype(np.uint8)
    rm_m = np.round(np.clip(rock_w[::2, ::2], 0.0, 1.0) * 255.0).astype(np.uint8)
    fl_m = flags[::2, ::2].astype(np.uint8)
    # Low five flag bits carry mountain shadow beyond the real-time cascades.
    # Ray toward the scene sun (elevation 27°, bearing 56°).
    terrain = h[::2, ::2]
    horizon = np.zeros_like(terrain)
    for distance in np.geomspace(24, 3200, 80):
        dx = round(distance * math.sin(math.radians(56)) / 8)
        dz = round(distance * math.cos(math.radians(56)) / 8)
        rise = terrain[dz:, dx:] - terrain[:-dz, :-dx]
        np.maximum(horizon[:-dz, :-dx], rise / (8 * math.hypot(dx, dz)), out=horizon[:-dz, :-dx])
    fl_m = (fl_m & 224) | np.round(31 * smoothstep(0.47, 0.57, horizon)).astype(np.uint8)
    mask_rgba = np.stack([gm_m, fm_m, rm_m, fl_m], axis=-1)
    (TERRAIN_DIR / "WorldMaskmap.bytes").write_bytes(mask_rgba.tobytes())

    # Trailmap (1025x1025 RGBA8):
    #   R = trailCross normalized [-40..+40 m] -> [0..255]
    #   G = trailAlong modulo 256 m -> [0..255]
    #   B = trailId (0=off-piste, 1..60=named trail)
    #   A = regionId (0..34)
    tc_u8 = np.round(np.clip((trail_cross[::2, ::2] + 40.0) / 80.0, 0.0, 1.0) * 255.0).astype(np.uint8)
    ta_u8 = np.round(np.mod(trail_along[::2, ::2], 256.0)).astype(np.uint8)
    ti_u8 = trail_id_map[::2, ::2].astype(np.uint8)
    rg_u8 = region_id[::2, ::2].astype(np.uint8)
    trail_rgba = np.stack([tc_u8, ta_u8, ti_u8, rg_u8], axis=-1)
    (TERRAIN_DIR / "WorldTrailmap.bytes").write_bytes(trail_rgba.tobytes())

    # Save structured WorldMasterPlan.json
    master_json = {
        "worldName": "Juniper-Cascade Alpine Range",
        "minX": WORLD_MIN_X,
        "maxX": WORLD_MAX_X,
        "minZ": WORLD_MIN_Z,
        "maxZ": WORLD_MAX_Z,
        "spanMeters": WORLD_SPAN,
        "heightRes": H_RES,
        "maskRes": M_RES,
        "elevDatumASL": ELEV_DATUM,
        "minY": round(min_y, 3),
        "maxY": round(max_y, 3),
        "verticalReliefMeters": round(max_y - min_y, 1),
        "peaks": PEAKS,
        "bowls": [
            {"name": b[0], "x": b[1], "z": b[2], "rx": b[3], "rz": b[4], "angle": b[5], "region": b[7]}
            for b in BOWLS
        ],
        "villages": VILLAGES,
        "lifts": LIFT_CORRIDORS,
        "terrainParks": TERRAIN_PARKS,
        "backcountryRegions": BACKCOUNTRY_REGIONS,
        "spawns": SPAWNS,
        "trails": trail_stats,
    }
    (TERRAIN_DIR / "WorldMasterPlan.json").write_text(json.dumps(master_json, indent=2))

    # --- Verification Summary ---
    print(f"\n=== WORLD GENERATION COMPLETE in {time.time() - t0:.1f}s ===")
    print(f"World footprint : {WORLD_SPAN:.0f} m x {WORLD_SPAN:.0f} m ({(WORLD_SPAN/1000)**2:.1f} km^2)")
    print(f"Elevation range : {ELEV_DATUM + min_y:.1f} m .. {ELEV_DATUM + max_y:.1f} m ASL (Relief: {max_y - min_y:.1f} m)")
    print(f"Classic (0, 0)  : y = {float(sample_height_grid(h, np.array([0.0]), np.array([0.0]))[0]):.2f} m -> (0, 1280) y = {float(sample_height_grid(h, np.array([main_trail_x(1280.0)]), np.array([1280.0]))[0]):.2f} m")
    print("\nPeaks:")
    for pk in PEAKS:
        print(f"  - {pk['name']:20s} ({pk['role']:23s}): {pk['elevationASL']:6.1f} m ASL  at ({pk['x']:7.0f}, {pk['z']:7.0f})")
    print("\nVillages & Hubs:")
    for v in VILLAGES:
        print(f"  - {v['name']:28s} ({v['kind']:16s}): {v['elevationASL']:6.1f} m ASL  at ({v['x']:7.0f}, {v['z']:7.0f})")
    diff_counts = {d: sum(1 for t in trail_stats if t["difficulty"] == d) for d in range(5)}
    total_trail_km = sum(t["lengthM"] for t in trail_stats) / 1000.0
    print(f"\nTrails: {len(trail_stats)} named runs ({total_trail_km:.1f} km total groomed network)")
    print(f"  Green={diff_counts[0]}, Blue={diff_counts[1]}, Black={diff_counts[2]}, DoubleBlack={diff_counts[3]}, Park={diff_counts[4]}")
    steepest = sorted(trail_stats, key=lambda t: t["maxSlopeDeg"], reverse=True)[:5]
    print("  Top 5 steepest runs:", [(t["name"], f"{t['avgSlopeDeg']}° avg / {t['maxSlopeDeg']}° p95") for t in steepest])
    longest = sorted(trail_stats, key=lambda t: t["lengthM"], reverse=True)[:5]
    print("  Top 5 longest individual runs:", [(t["name"], f"{t['lengthM']/1000:.2f} km, {t['verticalDropM']:.0f} m vert") for t in longest])


if __name__ == "__main__":
    main()
