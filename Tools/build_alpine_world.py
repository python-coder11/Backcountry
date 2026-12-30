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
    {"id": "glacier_horn", "name": "Glacier Horn", "role": "Alpine Peak", "x": -1550.0, "z": -920.0, "targetY": 555.0,
     "desc": "Highest exposed alpine summit with jagged granite arêtes, steep cirque headwalls, and sweeping glacial bowls."},
    {"id": "mount_juniper", "name": "Mount Juniper", "role": "Main Summit", "x": 0.0, "z": -760.0, "targetY": 485.0,
     "desc": "Central abandoned-resort summit commanding panoramic views and dramatic summit-to-valley descents."},
    {"id": "northwind_spire", "name": "Northwind Spire", "role": "Remote Backcountry Peak", "x": -2680.0, "z": 580.0, "targetY": 430.0,
     "desc": "Wild untouched western backcountry peak plunging into Ghost Basin and Pine Hollow."},
    {"id": "silverhorn_peak", "name": "Silverhorn Peak", "role": "Secondary Resort Peak", "x": 2450.0, "z": -280.0, "targetY": 385.0,
     "desc": "Eastern twin alpine peak across Timber Creek Gorge with steep bowls, granite ribs, and rolling ridge drops."},
    {"id": "cedar_crest", "name": "Cedar Crest", "role": "Forest Mountain", "x": 1480.0, "z": 1350.0, "targetY": -95.0,
     "desc": "Broad, steep-flanked forested mountain packed with reclaimed old-growth glades, gullies, and winding chutes."},
    {"id": "sunridge_spine", "name": "Sunridge Overlook", "role": "Scenic Ridge & Observatory Site", "x": -980.0, "z": 2150.0, "targetY": -190.0,
     "desc": "Commanding 3 km scenic ridgeline (future Observatory site) plunging into Juniper Valley and Sunridge Bowl."},
]

# Ten architecturally distinct glacial bowls across 4 geological archetypes:
#  - cirque_chute: steep concave headwall + asymmetric rock entry ribs + narrowed throat
#  - open_basin: sweeping high-alpine powder amphitheater with diagonal wind spines
#  - ribbed_freeride: granite buttresses splitting steep parallel fall-line chutes
#  - subalpine_cauldron: sheltered treeline powder pocket funneling into technical glades
BOWLS = [
    # (name, cx, cz, rx, rz, angle_deg, scoop_m, region_name, archetype)
    ("West Cirque Bowl",       -155.0,  405.0, 225.0, 345.0,  10.0, 34.0, "West Cirque",       "subalpine_cauldron"),
    ("Glacier Cirque Bowl",   -1420.0, -140.0, 500.0, 510.0, -14.0, 82.0, "Glacier Horn",      "cirque_chute"),
    ("Thunderhead Bowl",       -780.0, -240.0, 430.0, 450.0,  16.0, 64.0, "Skyline Ridge",     "open_basin"),
    ("Avalanche Basin",       -1960.0,  460.0, 470.0, 490.0, -24.0, 74.0, "Avalanche Basin",   "ribbed_freeride"),
    ("Sentinel North Bowl",     480.0, -260.0, 430.0, 450.0,  22.0, 64.0, "Mount Juniper",     "ribbed_freeride"),
    ("Silverhorn Main Bowl",   2380.0,  420.0, 500.0, 530.0,  -8.0, 68.0, "Silverhorn Peak",   "open_basin"),
    ("Sun Bowl",               3020.0, 1180.0, 480.0, 520.0,  18.0, 62.0, "Silverhorn East",   "subalpine_cauldron"),
    ("Timberline Amphitheater", 980.0,  680.0, 355.0, 395.0,  10.0, 48.0, "Timber Creek",      "subalpine_cauldron"),
    ("Ghost Basin",           -2860.0, 1380.0, 530.0, 570.0, -16.0, 84.0, "Ghost Basin",       "cirque_chute"),
    ("Sunridge Powder Bowl",  -1380.0, 2760.0, 440.0, 500.0, -20.0, 60.0, "Sunridge Backside", "subalpine_cauldron"),
]

# The two back valleys drop dramatically through glacial bench steps into deep U-shaped valleys:
# Upper Backside (20-30 deg) -> Mid Canyon (15-21 deg) -> Brisk Forest Return (10-15 deg, zero flats!).
WEST_FORK = [
    (-1520, -880, 550), (-1780, -1120, 442), (-2040, -1330, 336),
    (-2360, -1390, 228), (-2730, -1290, 114), (-3150, -1110, -12),
    (-3440, -805, -130), (-3540, -370, -256), (-3450, 70, -376),
    (-3540, 565, -498), (-3690, 1120, -616), (-3640, 1510, -688),
    (-3460, 1930, -752), (-3190, 2310, -864), (-3000, 2890, -1012),
    (-2790, 3440, -1142), (-2370, 3940, -1258), (-2140, 4540, -1368),
]
EAST_FORK = [
    (2450, -240, 395), (2540, -565, 298), (2680, -805, 206),
    (2950, -950, 110), (3270, -885, 2), (3540, -565, -116),
    (3640, -150, -234), (3530, 365, -356), (3630, 860, -472),
    (3760, 1260, -560), (3680, 1800, -650), (3460, 2190, -714),
    (3470, 2610, -818), (3320, 3090, -936), (3010, 3560, -1056),
    (2640, 3900, -1166), (2270, 4380, -1278),
]

# Named interconnected ski trails (60 runs — Jackson Hole / Revelstoke inspired distribution:
# ~10% gentle Green cruisers & run-outs, ~90% engaging Blue / Black / Double-Black / Park terrain!)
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
        # --- MOUNT JUNIPER GOLD-STANDARD CORRIDOR & CENTRAL MASSIF (14 trails) ---
        ("Juniper Boulevard",      1, 20.0, "Mount Juniper",   jb_pts),
        ("Timberline Cut",         1, 13.0, "Mount Juniper",   tc_pts),
        ("Upper Juniper Express",  1, 22.0, "Mount Juniper",   [(0, -740), (54, -620), (158, -478), (136, -365), (32, -234), (-42, -108), (0, 20)]),
        ("Sentinel Face",          2, 20.0, "Mount Juniper",   [(54, -620), (255, -536), (378, -336), (535, -128), (493, 126), (350, 355), (310, 620), (185, 1080), (95, 1370)]),
        ("Sentinel Spire Line",    3, 15.0, "Mount Juniper",   [(-30, -750), (-250, -540), (-360, -220), (-280, 120), (-155, 420), (-220, 860), (-75, 1310)]),
        ("Cascade Headwall",       1, 22.0, "Juniper Valley",  [(95, 1385), (275, 1570), (365, 1870), (265, 2190), (165, 2500)]),
        ("Cascade Highway",        1, 24.0, "Juniper Valley",  [(15, 1350), (-115, 1710), (75, 2130), (195, 2560), (65, 3060), (235, 3580), (125, 4140), (180, 4660), (120, 5140)]),
        ("Juniper Parkway",        0, 28.0, "Juniper Valley",  [(110, 1395), (390, 1690), (650, 2120), (710, 2640), (610, 3220), (470, 3820), (310, 4420), (200, 4880), (125, 5140)]),
        ("Bumps Alley",            2, 22.0, "Mount Juniper",   [(-76, 730), (-82, 860), (-74, 990), (-58, 1140), (-18, 1340)]),
        ("Cascade Bumps",          2, 19.0, "Juniper Valley",  [(-420, 2080), (-395, 2420), (-320, 2780), (-235, 3160), (-145, 3540), (40, 3920)]),
        ("Easy Street",            0, 26.0, "Juniper Base",    [(-520, 3920), (-410, 4280), (-260, 4620), (-95, 4940), (95, 5150)]),
        ("Cedar South Plunge",     1, 21.0, "Juniper Base",    [(920, 3580), (740, 3960), (540, 4340), (340, 4740), (165, 5150)]),
        ("Sunridge Gorge",         1, 22.0, "Juniper Valley",  [(-680, 2940), (-540, 3380), (-420, 3880), (-310, 4380), (-125, 4880), (95, 5150)]),
        ("Village Canyon Drop",    1, 20.0, "Juniper Base",    [(-620, 4120), (-430, 4460), (-220, 4780), (15, 5020), (120, 5160)]),

        # --- GLACIER HORN & HIGH-ALPINE SKYLINE (9 trails) ---
        ("Glacier Traverse",       1, 20.0, "Glacier Horn",    [(-1520, -880), (-1330, -752), (-1060, -665), (-835, -472), (-620, -440), (-485, -308), (-395, -85), (-410, 120)]),
        ("Glacier Horn Couloir",   3, 15.0, "Glacier Horn",    [(-1520, -880), (-1480, -740), (-1520, -555), (-1460, -395), (-1400, -220), (-1445, 60), (-1330, 310), (-1170, 630), (-1070, 1040), (-890, 1310), (-780, 1620)]),
        ("Headwall Chute",         3, 15.0, "Glacier Horn",    [(-1330, -752), (-1245, -515), (-1190, -240), (-1040, -20), (-1010, 305), (-828, 566), (-720, 880), (-540, 1160), (-70, 1320)]),
        ("Thunderhead Direct",     2, 22.0, "Skyline Ridge",   [(-835, -472), (-791, -260), (-713, -130), (-730, 82), (-576, 338), (-490, 520), (-290, 920), (-70, 1320)]),
        ("Glacier Drop",           2, 20.0, "Glacier Horn",    [(-1400, -220), (-1250, 35), (-1148, 310), (-985, 548), (-952, 895), (-820, 1220), (-780, 1620)]),
        ("West Shoulder",          1, 20.0, "West Cirque",     [(-340, -260), (-410, 120), (-340, 540), (-250, 960), (-105, 1345)]),
        ("Avalanche Chute",        3, 16.0, "Avalanche Basin", [(-1520, -880), (-1620, -580), (-1710, -333), (-1760, -110), (-1790, 95), (-1900, 275), (-1960, 640), (-1840, 1220), (-1660, 1820), (-1480, 2460)]),
        ("Devil's Notch",          3, 14.0, "Glacier Horn",    [(-1320, -800), (-1120, -460), (-940, -80), (-790, 340), (-610, 820), (-380, 1260)]),
        ("Alpine Promenade",       1, 22.0, "Skyline Ridge",   [(-780, 1620), (-520, 1740), (-228, 1820), (-96, 1985), (65, 2120)]),

        # --- SUNRIDGE SPINE & OBSERVATORY INTERCONNECTS (6 trails) ---
        ("Sunridge Ridge Line",    1, 22.0, "Sunridge Ridge",  [(-985, 2226), (-955, 2620), (-920, 3060), (-815, 3520), (-640, 4020), (-390, 4560)]),
        ("Eagle Ridge Run",        1, 22.0, "Sunridge Ridge",  [(-990, 2220), (-740, 2500), (-510, 2880), (-350, 3320), (-195, 3800), (45, 4240), (140, 4680)]),
        ("Sunridge Drop",          2, 20.0, "Sunridge Ridge",  [(-990, 2360), (-1240, 2680), (-1440, 3080), (-1580, 3540), (-1840, 3960), (-2110, 4250), (-2140, 4540)]),
        ("Eagle Plunge",           2, 18.0, "Sunridge Ridge",  [(-920, 3140), (-680, 3480), (-510, 3860), (-375, 4260), (-230, 4720), (-95, 5040)]),
        ("Meadow Loop",            0, 24.0, "Lower Valley",    [(-480, 3480), (-420, 3920), (-340, 4380), (-210, 4780), (-95, 5040)]),
        ("Pine Ridge Plunge",      2, 18.0, "Pine Hollow",     [(-1420, 3360), (-1620, 3700), (-1810, 4040), (-1980, 4340), (-2140, 4540)]),

        # --- CEDAR CREST FOREST MOUNTAIN & TIMBER CREEK (8 trails) ---
        ("Timber Creek Trail",     1, 20.0, "Timber Creek",    [(255, -536), (490, -476), (580, -360), (620, -195), (735, -18), (875, 156), (1010, 660), (1020, 1180), (910, 1760), (810, 2420), (700, 3120), (560, 3840), (360, 4500), (195, 4960)]),
        ("Spruce Winding",         1, 17.0, "Cedar Crest",     [(1480, 1380), (1510, 1540), (1430, 1690), (1455, 1880), (1320, 2080), (1270, 2250), (1160, 2380), (1185, 2540), (1060, 2750), (1050, 2900), (860, 3460), (610, 4020), (360, 4500)]),
        ("Cedar Promenade",        1, 19.0, "Cedar Crest",     [(1490, 1420), (1650, 1820), (1560, 2300), (1390, 2820), (1210, 3380), (970, 3960), (690, 4480), (380, 4880), (185, 5140)]),
        ("Cedar Chutes",           2, 16.0, "Cedar Crest",     [(1480, 1380), (1330, 1740), (1120, 2140), (920, 2580), (740, 3080)]),
        ("Dark Timber Cut",        2, 15.0, "Cedar Crest",     [(1520, 2480), (1620, 2780), (1560, 3140), (1460, 3540), (1310, 3960), (1080, 4380)]),
        ("Ridgeway Traverse",      1, 20.0, "Timber Creek",    [(1480, 1380), (1585, 1540), (1795, 1670), (1950, 1780), (2135, 1940)]),
        ("Mid-Mountain Flyer",     1, 20.0, "Juniper Valley",  [(110, 1395), (460, 1800), (770, 2260), (860, 2800), (690, 3380), (440, 3980)]),
        ("Cedar Lower Glades",     1, 21.0, "Cedar Crest",     [(1260, 3320), (1140, 3760), (960, 4220), (640, 4680), (210, 5140)]),

        # --- SILVERHORN PEAK (SECONDARY RESORT MOUNTAIN) (9 trails) ---
        ("Silverline Express",     1, 24.0, "Silverhorn Peak", [(2450, -240), (2380, -65), (2300, 166), (2330, 330), (2480, 562), (2450, 810), (2290, 1040), (2240, 1280), (2140, 1930), (2210, 2580), (2290, 3260), (2340, 3880), (2260, 4380)]),
        ("Silverhorn Cornice",     3, 15.0, "Silverhorn Peak", [(2420, -260), (2120, 80), (1920, 520), (1850, 1020), (1920, 1520), (2125, 1935)]),
        ("Silverhorn Pitch",       2, 20.0, "Silverhorn Peak", [(2490, -230), (2680, 220), (2740, 740), (2570, 1300), (2350, 1780), (2160, 1940)]),
        ("Sun Bowl Cruiser",       1, 24.0, "Silverhorn East", [(2680, 220), (3020, 700), (3120, 1260), (2960, 1860), (2690, 2440), (2460, 3060), (2390, 3700), (2270, 4380)]),
        ("Gold Rush",              1, 22.0, "Silverhorn Peak", [(2460, 1780), (2660, 2260), (2840, 2780), (2820, 3360), (2610, 3940), (2280, 4390)]),
        ("Granite Wall",           2, 18.0, "Silverhorn East", [(3120, 1260), (3320, 1800), (3280, 2420), (3120, 3020), (2910, 3600), (2620, 4100), (2290, 4390)]),
        ("East Ridge Bumps",       2, 20.0, "Silverhorn Peak", [(1960, 1980), (1760, 2360), (1680, 2780), (1740, 3220), (1910, 3700), (2110, 4140), (2245, 4390)]),
        ("Silver Valley Way",      0, 25.0, "Silverhorn Base", [(2720, 3620), (2680, 3960), (2510, 4260), (2270, 4405)]),
        ("Timber Gorge Drop",      1, 22.0, "Timber Creek",    [(1420, 3460), (1240, 3880), (1040, 4320), (740, 4740), (380, 5040), (165, 5150)]),

        # --- FREESTYLE TERRAIN PARK LINES & JUNCTION CONNECTORS (2 trails) ---
        ("Cascade Park Line",      4, 30.0, "Cascade Park",    [(420, 2440), (455, 2700), (440, 2980), (415, 3280)]),
        ("Spruce Run",             1, 22.0, "Silverhorn Park", [(2030, 2580), (2005, 2900), (2045, 3260), (2150, 3780), (2245, 4360)]),

        # --- WEST BACK VALLEY (HIDDEN FORK -> PINE HOLLOW) ---
        ("Behind the Horn",        2, 20.0, "Hidden Fork",     west[:6]),
        ("Lost Creek",             1, 21.0, "Hidden Fork",     west[5:13]),
        ("Pine Hollow Way",        0, 24.0, "Pine Hollow",     west[12:]),
        ("Ghost Trees",            2, 17.0, "Hidden Fork",     [(-2660, 620), (-2890, 736), (-3070, 950), (-3300, 1130), (-3510, 1350), (-3640, 1510)]),
        ("Raven's Wing",           3, 14.0, "Hidden Fork",     [(-2660, 620), (-2860, 660), (-3070, 480), (-3260, 320), (-3540, 565)]),
        ("Hollow Express",         1, 20.0, "Pine Hollow",     [(-2660, 620), (-2550, 990), (-2620, 1400), (-2470, 1780), (-2430, 2270), (-2610, 2700), (-2590, 3210), (-2370, 3940)]),
        ("Lynx Traverse",          1, 18.0, "Pine Hollow",     [(-1480, 2460), (-1690, 2740), (-1850, 3160), (-2130, 3600), (-2370, 3940)]),

        # --- EAST BACK VALLEY (NORTH STAR -> EAST FORK -> SILVERHORN BASE) ---
        ("North Star",             1, 22.0, "East Fork",       east[:6]),
        ("Fox Run",                1, 19.0, "East Fork",       east[5:12]),
        ("East Fork Return",       0, 24.0, "East Fork",       east[11:]),
        ("Bluebird Chute",         3, 16.0, "East Fork",       [(2970, 180), (3160, 311), (3330, 520), (3460, 650), (3630, 860)]),
        ("High Divide",            2, 18.0, "Silverhorn East", [(2970, 180), (3000, 450), (3020, 700)]),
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
    mountain ridges radiating into deep U-shaped stepped glacial valleys."""
    print("  [1/6] Building high-relief stepped glacial ridge-and-valley tectonic skeleton...")

    # --- A. Continuous Stepped Glacial Profile (Eliminates the flat 4 km lower apron!) ---
    # Classic Juniper Ridge (z=0..1280) stays locked at -0.37*z (0 -> -473 m, ~20.3 deg).
    # Below z=1280, drop 885 m steadily down to -1,358 m at z=5180 (~12.8 deg valley floor
    # with flanking walls rising 250-350 m above, ZERO flat lower apron & ZERO viaduct cuts!).
    z_norm = np.clip((gz - 1280.0) / 3900.0, 0.0, 1.0)
    lower_linear = -885.0 * (1.03 * z_norm - 0.03 * (z_norm ** 3.2))
    glacial_steps = (
        -16.0 * np.sin(z_norm * math.pi * 2.0) * (1.0 - smoothstep(0.84, 1.0, z_norm))
        + 12.0 * np.sin(z_norm * math.pi * 4.5 + 0.6) * (1.0 - smoothstep(0.82, 1.0, z_norm))
    )
    lower_drop = lower_linear + glacial_steps
    river_flat = np.where(gz > 5180.0, -0.025 * np.minimum(gz - 5180.0, 900.0), 0.0)
    upper_rise = np.where(gz < 0.0, 285.0 * np.tanh(-gz / 760.0), 0.0)
    mid_drop = np.where(gz >= 0.0, -0.37 * np.minimum(gz, 1280.0), 0.0)
    valley_base_y = upper_rise + mid_drop + lower_drop + river_flat

    # --- B. Deep U-Shaped Dendritic Glacial Drainage Valleys (Steady Grade to Base!) ---
    v_central = [
        (0.0, -760.0, 270.0), (0.0, 0.0, 0.0), (0.0, 1280.0, -472.0),
        (110.0, 2250.0, -708.0), (140.0, 3200.0, -935.0), (140.0, 4250.0, -1172.0),
        (120.0, 5180.0, -1358.0), (0.0, 6100.0, -1380.0)
    ]
    v_east = [
        (2450.0, -280.0, 225.0), (2260.0, 900.0, -330.0), (2140.0, 1940.0, -610.0),
        (2250.0, 3200.0, -935.0), (2260.0, 4400.0, -1210.0),
        (1400.0, 4880.0, -1300.0), (160.0, 5200.0, -1358.0)
    ]
    v_west = [
        (-1650.0, -120.0, 170.0), (-1980.0, 1100.0, -385.0), (-2120.0, 2400.0, -745.0),
        (-2200.0, 3600.0, -1065.0), (-2150.0, 4540.0, -1298.0),
        (-1150.0, 5040.0, -1342.0), (40.0, 5240.0, -1360.0)
    ]
    v_creek = [
        (680.0, -220.0, 135.0), (1020.0, 720.0, -370.0), (960.0, 1950.0, -680.0),
        (760.0, 3200.0, -968.0), (420.0, 4400.0, -1218.0), (140.0, 5180.0, -1358.0)
    ]

    d_vc, y_vc = min_dist_to_polyline_3d(gx, gz, v_central)
    d_ve, y_ve = min_dist_to_polyline_3d(gx, gz, v_east)
    d_vw, y_vw = min_dist_to_polyline_3d(gx, gz, v_west)
    d_vk, y_vk = min_dist_to_polyline_3d(gx, gz, v_creek)

    w_vc = 1.0 / (d_vc ** 2 + 160000.0)
    w_ve = 1.0 / (d_ve ** 2 + 200000.0)
    w_vw = 1.0 / (d_vw ** 2 + 200000.0)
    w_vk = 0.72 / (d_vk ** 2 + 145000.0)
    w_sum = w_vc + w_ve + w_vw + w_vk
    valley_floor = (y_vc * w_vc + y_ve * w_ve + y_vw * w_vw + y_vk * w_vk) / w_sum
    valley_floor = 0.62 * valley_floor + 0.38 * valley_base_y

    # --- C. Bold Interconnected Alpine Ridgelines & Steep Lower Valley Walls ---
    # Keep flanking ridges & shoulders HIGH all the way down to z ~ 3800-4300 so lower-mountain
    # trails plunge steeply off real alpine walls instead of crawling down a low flat cone!
    ridges = [
        # 1. Main High Alpine Crest (Glacier Horn -> Skyline -> Mount Juniper -> Silverhorn)
        ([(-3950, -1100, 310), (-2600, -1080, 355), (-1550, -920, 405), (-820, -820, 265),
          (0, -760, 335), (1050, -620, 240), (2450, -280, 325), (3650, -180, 340), (4100, -100, 370)], 680.0),
        # 2. Sunridge Spine (High dramatic dividing wall towering above Juniper Valley & Pine Hollow!)
        ([(-1550, -920, 385), (-1150, -260, 285), (-640, 320, 210), (-980, 1450, 275),
          (-1020, 2200, 325), (-920, 3100, 310), (-740, 3950, 245), (-480, 4620, 105), (-220, 5020, 10)], 440.0),
        # 3. Northwind Backcountry Massif
        ([(-1550, -920, 370), (-2180, -160, 275), (-2680, 580, 455), (-3180, 1480, 395),
          (-3450, 2650, 360), (-3520, 3900, 300), (-3350, 5200, 215)], 570.0),
        # 4. Cedar Crest Forested Massif (Tall steep-walled forested mountain reaching down to z=4300!)
        ([(0, -760, 240), (480, -120, 205), (880, 520, 185), (1480, 1350, 305),
          (1520, 2450, 295), (1380, 3450, 250), (1080, 4250, 155), (680, 4820, 24)], 455.0),
        # 5. Silverhorn Eastern Outer Rim (Steep eastern canyon wall framing Sun Bowl & Granite Wall)
        ([(2450, -280, 310), (3180, 360, 340), (3580, 1320, 365), (3540, 2560, 345),
          (3360, 3650, 285), (2980, 4580, 165)], 540.0),
        # 6. Northern Boundary Backdrop Ridge
        ([(-4096, -1720, 390), (-2200, -1680, 430), (0, -1650, 375), (2200, -1620, 360), (4096, -1580, 380)], 540.0),
    ]

    wx_warp = (fbm_2d(gx * 0.00065, gz * 0.00065, octaves=3, seed=7) - 0.5) * 95.0
    wz_warp = (fbm_2d(gx * 0.00065 + 19.4, gz * 0.00065 + 8.1, octaves=3, seed=19) - 0.5) * 95.0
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
        t = np.clip(d / width, 0.0, 3.5)
        profile = np.exp(-0.88 * (t ** 1.38))
        ridge_lift = np.maximum(ridge_lift, lift_val * profile)

    for pk in PEAKS:
        pd = np.sqrt((gx - pk["x"]) ** 2 + (gz - pk["z"]) ** 2)
        if pk["id"] == "mount_juniper":
            ridge_lift = np.maximum(ridge_lift, 165.0 * np.exp(-((pd / 380.0) ** 1.8)))
        elif pk["id"] == "cedar_crest":
            ridge_lift = np.maximum(ridge_lift, 290.0 * np.exp(-((pd / 460.0) ** 1.65)))

    # --- D. Real USGS Teton Geological Relief + Multi-Octave Alpine Spurs & Gullies ---
    teton_detail = load_teton_micro_geology(gx, gz)
    ridged_macro = ridged_fbm_2d(gx * 0.00105, gz * 0.00105, octaves=4, seed=57)
    ridged_med = ridged_fbm_2d(gx * 0.0030, gz * 0.0030, octaves=3, seed=103)
    rolling_mid = fbm_2d(gx * 0.0046, gz * 0.0046, octaves=4, seed=211) - 0.5
    # Distinct lower-mountain glacial hummocks & undulating terrain shoulders (breaks smooth cone!)
    lower_ribs = (ridged_fbm_2d(gx * 0.0022 + 5.1, gz * 0.0016 - 3.4, octaves=3, seed=317) - 0.44)

    alpine_factor = smoothstep(-920.0, 120.0, valley_floor + ridge_lift)
    valley_calm = 1.0 - smoothstep(4680.0, 5220.0, gz)
    summit_spine_calm = 1.0 - 0.62 * (1.0 - smoothstep(90.0, 260.0, np.abs(gx))) * smoothstep(-820.0, -700.0, gz) * (1.0 - smoothstep(-60.0, 60.0, gz))

    geo_detail = (
        teton_detail * (20.0 + 26.0 * alpine_factor) * valley_calm * summit_spine_calm
        + (ridged_macro - 0.42) * (34.0 + 44.0 * alpine_factor) * valley_calm * summit_spine_calm
        + (ridged_med - 0.40) * (18.0 + 26.0 * alpine_factor) * valley_calm
        + lower_ribs * (26.0 * smoothstep(1300.0, 2200.0, gz) * valley_calm)
        + rolling_mid * (22.0 * valley_calm + 6.0)
    )

    h = valley_floor + ridge_lift + geo_detail

    # --- E. Broad Sinuous Southern Glacial River Valley (z > 4900) ---
    river_curve_z = 5420.0 + 210.0 * np.sin(gx * 0.00072 + 0.45) - 165.0 * np.cos(gx * 0.00042)
    dist_river = np.abs(gz - river_curve_z) + 0.12 * np.maximum(0.0, np.abs(gx - 150.0) - 2100.0)
    valley_open = np.exp(-((dist_river / 560.0) ** 2.3)) * smoothstep(4820.0, 5220.0, gz)
    target_floor = -1358.0 - 0.020 * (gz - 5180.0) + rolling_mid * 16.0 + (fbm_2d(gx * 0.0014, gz * 0.0014, 3, 307) - 0.5) * 22.0
    h = h * (1.0 - valley_open * 0.78) + target_floor * (valley_open * 0.78)

    far_east_wall = smoothstep(3450.0, 4096.0, gx) * (170.0 + 180.0 * ridged_macro)
    far_west_wall = smoothstep(-3450.0, -4096.0, gx) * (180.0 + 195.0 * ridged_macro)
    south_rim = smoothstep(5960.0, 6392.0, gz) * (75.0 + 105.0 * ridged_macro)
    h += far_east_wall + far_west_wall + south_rim

    # --- F. Sculpt 10 Architecturally Distinct Glacial Cirque Bowls (4 Archetypes!) ---
    print("  [2/6] Sculpting 10 distinct glacial bowls across 4 geological archetypes...")
    bowl_mask_all = np.zeros_like(gx, dtype=np.float32)
    for b_idx, (name, cx, cz, rx, rz, ang_deg, scoop, _, archetype) in enumerate(BOWLS):
        rad = math.radians(ang_deg)
        ca, sa = math.cos(rad), math.sin(rad)
        dx = gx - cx
        dz = gz - cz
        lx = (dx * ca + dz * sa) / rx
        lz = (-dx * sa + dz * ca) / rz
        lx += 0.16 * np.sin(3.4 * lz + b_idx * 1.7) + 0.28 * (ridged_med - 0.5)
        r = np.sqrt(lx * lx + lz * lz)
        in_bowl = 1.0 - smoothstep(0.28, 1.05, r)

        if archetype == "cirque_chute":
            # Deep dramatic glacial headwall + narrowed rocky throat + 3 asymmetric entry couloirs!
            throat_x = lx * (1.0 + 0.68 * smoothstep(0.05, 0.92, lz))
            r_c = np.sqrt(throat_x * throat_x + lz * lz)
            bowl_c = 1.0 - smoothstep(0.25, 1.04, r_c)
            headwall = smoothstep(0.45, -0.82, lz)
            rim = np.exp(-((r_c - 0.90) / 0.18) ** 2) * headwall * (0.65 + 1.15 * ridged_med)
            chute_fins = np.maximum(0.0, 1.0 - np.abs(np.sin((throat_x * 2.4 + lz * 0.55) * math.pi)) / 0.34)
            apron_upper = smoothstep(-1.12, -0.68, lz) * smoothstep(0.22, -0.45, lz)
            outflow = 1.0 - 0.52 * smoothstep(0.22, 0.95, lz)
            h += scoop * (rim * 1.15 + chute_fins * apron_upper * (0.58 + ridged_med) - bowl_c * outflow * 0.85)
            bowl_mask_all = np.maximum(bowl_mask_all, bowl_c)
        elif archetype == "open_basin":
            # Sweeping vast powder amphitheater with diagonal wind-drifted snow spines & convex drop-in!
            outflow = 1.0 - 0.38 * smoothstep(0.30, 0.95, lz)
            headwall = smoothstep(0.60, -0.78, lz)
            rim = np.exp(-((r - 0.94) / 0.22) ** 2) * headwall * (0.45 + 0.70 * ridged_med)
            spines = 0.22 * np.sin((lx * 2.2 - lz * 1.3) * math.pi) * in_bowl * smoothstep(-0.8, 0.4, lz)
            h += scoop * (rim * 0.82 + spines - in_bowl * outflow * 0.70)
            bowl_mask_all = np.maximum(bowl_mask_all, in_bowl)
        elif archetype == "ribbed_freeride":
            # Steep diagonal granite buttresses dividing parallel freeride chutes + snow pillow benches!
            outflow = 1.0 - 0.46 * smoothstep(0.25, 0.95, lz)
            headwall = smoothstep(0.50, -0.76, lz)
            rim = np.exp(-((r - 0.92) / 0.17) ** 2) * headwall * (0.55 + ridged_med)
            diag_ribs = np.maximum(0.0, 1.0 - np.abs(np.abs(lx + 0.24 * lz) - 0.42) / 0.19)
            center_fin = np.maximum(0.0, 1.0 - np.abs(lx - 0.14 * lz) / 0.16) * 0.85
            apron = smoothstep(-1.14, -0.65, lz) * smoothstep(0.45, -0.32, lz)
            h += scoop * (rim + (diag_ribs + center_fin) * apron * (0.52 + 0.9 * ridged_med) - in_bowl * outflow * 0.78)
            bowl_mask_all = np.maximum(bowl_mask_all, in_bowl)
        else:
            # Sheltered subalpine powder cauldron with natural rolling lip funneling into glade gullies!
            lx_s = lx * (1.0 + 0.42 * smoothstep(0.15, 0.95, lz))
            r_s = np.sqrt(lx_s * lx_s + lz * lz)
            bowl_s = 1.0 - smoothstep(0.32, 1.05, r_s)
            outflow = 1.0 - 0.48 * smoothstep(0.24, 0.95, lz)
            rim = np.exp(-((r_s - 0.92) / 0.21) ** 2) * smoothstep(0.55, -0.70, lz) * (0.38 + 0.65 * ridged_med)
            rolls = 0.16 * np.sin(lz * 5.2 + b_idx) * bowl_s
            h += scoop * (rim * 0.78 + rolls - bowl_s * outflow * 0.72)
            bowl_mask_all = np.maximum(bowl_mask_all, bowl_s)

    # High wooded divides keep the three front valleys separate with dramatic valley walls below treeline.
    for crest, width in [
        ([(-1120, 440, 0), (-1070, 990, 130), (-820, 1620, 28), (-1010, 2240, 145),
          (-1030, 2820, 198), (-1010, 3450, 185), (-820, 4150, 115), (-580, 4680, 0)], 385),
        ([(1640, 260, 0), (1510, 920, 152), (1480, 1380, 95), (1620, 1780, 40),
          (1540, 2540, 178), (1420, 3150, 168), (1240, 3850, 118), (940, 4520, 0)], 325),
        # Asymmetric Cascade Gorge shoulder framing Cascade Headwall & Bumps below Juniper Junction!
        ([(-390, 1650, 0), (-440, 2150, 92), (-420, 2750, 108), (-360, 3400, 82), (-280, 4050, 0)], 240),
    ]:
        d, rise = min_dist_to_polyline_3d(g_wx, g_wz, crest)
        h += rise * np.exp(-(d / width) ** 1.65)

    # Deep dramatic back-valley glacial troughs (Hidden Fork & East Fork) with steep buttressed walls!
    for path, width in [(WEST_FORK, 540), (EAST_FORK, 460)]:
        side = slice(0, 850) if path is WEST_FORK else slice(1450, None)
        area = np.s_[:, side]
        d, floor = min_dist_to_polyline_3d(gx[area], gz[area], path)
        dist = d / width
        wall = (dist ** 1.50) * width * 0.74
        rib = ridged_med[area] - 0.45
        target = floor + wall + (rib * 105 + rolling_mid[area] * 42) * smoothstep(0.05, 0.75, dist)
        top = np.hypot(gx[area] - path[0][0], gz[area] - path[0][1])
        end = np.hypot(gx[area] - path[-1][0], gz[area] - path[-1][1])
        back = smoothstep(path[0][1] + 25, path[0][1] - 160, gz[area])
        aspect = np.maximum(back, smoothstep(270, 800, np.abs(gx[area] - path[0][0])))
        mix = aspect * smoothstep(25, 165, top) * smoothstep(60, 525, end) * smoothstep(1.18, 0.48, dist)
        h[area] += mix * (target - h[area])

    # --- G. Classic Juniper Corridor Regression Blend (z = 0..1280, |x| < 180) ---
    classic_h = evaluate_classic_juniper_corridor(gx, gz)
    mx = 1.0 - smoothstep(130.0, 280.0, np.abs(gx - main_trail_x(gz)))
    mz = smoothstep(-420.0, -15.0, gz) * (1.0 - smoothstep(1275.0, 1440.0, gz))
    m_classic = mx * mz
    h = h * (1.0 - m_classic) + classic_h * m_classic

    # Sculpt Mount Juniper's summit shoulder smoothly down into Juniper Ridge with readable rollovers!
    t = np.clip(-gz / 760, 0, 1)
    spine = 121 * np.sin(t * math.pi) ** 2 - 92 * np.sin(2 * math.pi * t) * (1 - t)
    cross = gx - spine
    profile = 492 * (t + 0.46 * t * (1 - t) * (2 * t - 1)) + 9.5 * np.sin(t * math.pi * 4.0) * smoothstep(0.08, 0.25, t) * smoothstep(0.95, 0.78, t)
    shoulder = (1 - smoothstep(55, 230, np.abs(cross))) * smoothstep(0, 0.14, t) * smoothstep(1, 0.86, t)
    h += shoulder * (profile + 0.00062 * cross ** 2 - h)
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

    # Fractures vary along the ridge. Keep fluting off the Juniper summit apron,
    # then run 3 gentle talus-relaxation passes so high crests read as grand glaciated faces without spiky teeth.
    dz, dx = np.gradient(out, cell)
    cliff = smoothstep(0.54, 1.08, np.hypot(dx, dz)) * smoothstep(220, 400, np.abs(gx))
    warp = 80 * (fbm_2d(gx / 175, gz / 210, 3, 311) - 0.5)
    ribs = ridged_fbm_2d((gx - 0.31 * gz + warp) / 95, (gz + 0.31 * gx) / 230, 3, 507)
    talus = fbm_2d((gx + warp) / 48, gz / 40, 3, 651)
    out += cliff * (17 * (ribs - 0.4) + 7 * (talus - 0.5))
    for _ in range(3):
        c = out[1:-1, 1:-1]
        n = out[:-2, 1:-1]; s = out[2:, 1:-1]; w = out[1:-1, :-2]; e = out[1:-1, 2:]
        avg = (n + s + w + e) * 0.25
        max_d = np.maximum.reduce([np.abs(c - n), np.abs(c - s), np.abs(c - w), np.abs(c - e)])
        out[1:-1, 1:-1] = c + (avg - c) * np.where(max_d > talus_diff * 0.95, 0.30, 0.0)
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
    trail_shoulder = np.zeros_like(h, dtype=np.float32)
    trail_cross = np.zeros_like(h, dtype=np.float32)
    trail_along = np.zeros_like(h, dtype=np.float32)
    trail_id_map = np.zeros(h.shape, dtype=np.uint8)
    best_trail_w = np.zeros_like(h, dtype=np.float32)

    cell = WORLD_SPAN / (H_RES - 1)
    trail_stats = []

    # First grade junctions & gentle run-out terraces AND organic Terrain Parks BEFORE carving trails
    # so intersecting runs connect seamlessly into parks & hubs with zero uphill exit cliffs!
    village_mask = np.zeros_like(h, dtype=np.float32)
    for v in VILLAGES:
        vx, vz, fr, br = v["x"], v["z"], v["flatR"], v["blendR"]
        dist = np.sqrt((gx - vx) ** 2 + (gz - vz) ** 2)
        m = 1.0 - smoothstep(fr, br, dist)
        center_h = float(sample_height_grid(h, np.array([vx]), np.array([vz]))[0])
        target_y = center_h - (gz - vz) * 0.024
        h = h * (1.0 - m * 0.90) + target_y * (m * 0.90)
        v["elevationY"] = round(center_h, 2)
        v["elevationASL"] = round(ELEV_DATUM + center_h, 1)
        if v["kind"] in ("MainBase", "SecondaryBase", "Junction"):
            village_mask = np.maximum(village_mask, 1.0 - smoothstep(fr * 0.78, fr * 1.15, dist))

    park_mask = np.zeros_like(h, dtype=np.float32)
    park_edge_noise = (fbm_2d(gx * 0.0085, gz * 0.0085, octaves=3, seed=419) - 0.5) * 26.0
    for pk in TERRAIN_PARKS:
        cx, zs, ze, hw = pk["x"], pk["zStart"], pk["zEnd"], pk["halfWidth"]
        t_z = np.clip((gz - (zs - 60.0)) / max(1.0, (ze + 60.0) - (zs - 60.0)), 0.0, 1.0)
        curve_x = cx + 22.0 * np.sin(np.clip((gz - zs) / max(1.0, ze - zs), 0.0, 1.0) * math.pi * 1.5)
        eff_hw = (hw * 0.76) * (0.76 + 0.24 * np.sin(t_z * math.pi)) + park_edge_noise
        in_z = smoothstep(zs - 110.0, zs - 20.0, gz) * (1.0 - smoothstep(ze + 20.0, ze + 110.0, gz))
        in_x = 1.0 - smoothstep(np.maximum(24.0, eff_hw * 0.75), np.maximum(48.0, eff_hw + 38.0), np.abs(gx - curve_x))
        pm = in_z * in_x
        y0 = float(sample_height_grid(h, np.array([cx]), np.array([zs - 60.0]))[0])
        y1_nat = float(sample_height_grid(h, np.array([cx]), np.array([ze + 60.0]))[0])
        # Match natural top & exit seamlessly at ~15 deg natural freestyle speed pitch (zero exit lip!)
        span_z = (ze + 60.0) - (zs - 60.0)
        y1 = min(y1_nat, y0 - span_z * 0.255)
        ideal_y = y0 + (y1 - y0) * t_z
        h = h * (1.0 - pm * 0.88) + ideal_y * (pm * 0.88)
        groomed_w = np.maximum(groomed_w, pm * 0.90)
        park_mask = np.maximum(park_mask, pm)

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
        # Two-sided slope-clamped longitudinal profile solver with pure final constraint projection:
        #   - Guarantees ZERO uphill traps & ZERO unskiable >45 deg cliffs across ALL 60 runs!
        #   - Eliminates boring <10 deg flat shelves inside Blue/Black/Double-Black runs!
        avg_g = max(0.06, (raw_y[0] - raw_y[-1]) / max(1.0, total_len))
        if diff == 0:
            s_min, s_max = min(0.165, avg_g * 0.88), max(0.320, avg_g * 1.28)
        elif diff == 1:
            s_min, s_max = min(0.220, avg_g * 0.90), max(0.560, avg_g * 1.44)
        elif diff == 2:
            s_min, s_max = min(0.305, avg_g * 0.90), max(0.765, avg_g * 1.48)
        elif diff == 3:
            s_min, s_max = min(0.385, avg_g * 0.88), max(0.960, avg_g * 1.52)
        else:
            s_min, s_max = min(0.240, avg_g * 0.90), max(0.350, avg_g * 1.22)

        y_start, y_end = float(raw_y[0]), float(raw_y[-1])
        y_end = min(y_end, y_start - total_len * 0.06)
        max_cut = 54.0 if tid in (49, 50, 51, 56, 57, 58) else 24.0
        y_sol = raw_y.copy()
        for it in range(26):
            # Pull gently toward real mountain contours in early iterations; pure constraint projection after!
            if it < 14:
                y_sol[1:-1] = y_sol[1:-1] * 0.80 + raw_y[1:-1] * 0.20
            if it < 20:
                y_sol[1:-1] = np.clip(y_sol[1:-1], raw_y[1:-1] - max_cut, raw_y[1:-1] + max_cut)
            # Forward projection: enforce [s_min, s_max] downhill drop
            y_sol[0] = y_start
            for k in range(len(y_sol) - 1):
                ds = seg_len[k]
                y_sol[k + 1] = min(y_sol[k] - s_min * ds, max(y_sol[k] - s_max * ds, y_sol[k + 1]))
            # Backward projection: tie seamlessly back to natural destination y_end
            y_sol[-1] = y_end
            for k in range(len(y_sol) - 2, -1, -1):
                ds = seg_len[k]
                y_sol[k] = min(y_sol[k + 1] + s_max * ds, max(y_sol[k + 1] + s_min * ds, y_sol[k]))

        # Layer lively organic non-periodic rollers on long runs while preserving exact [s_min*0.92, s_max] bounds!
        if total_len > 900.0 and name not in ("Juniper Boulevard", "Timberline Cut", "Bumps Alley"):
            roll_env = smoothstep(140.0, 320.0, arclen) * smoothstep(total_len - 120.0, total_len - 320.0, arclen)
            roll_amp = 1.4 if diff == 0 else (2.4 if diff == 1 else 3.0)
            rolls = roll_env * roll_amp * (0.65 * np.sin(arclen * 0.022 + tid * 1.3) + 0.35 * np.cos(arclen * 0.041 + tid * 2.1))
            y_sol = y_sol + rolls
            for _ in range(4):
                y_sol[0] = y_start
                for k in range(len(y_sol) - 1):
                    ds = seg_len[k]
                    y_sol[k + 1] = min(y_sol[k] - s_min * 0.92 * ds, max(y_sol[k] - s_max * 1.04 * ds, y_sol[k + 1]))
                y_sol[-1] = y_end
                for k in range(len(y_sol) - 2, -1, -1):
                    ds = seg_len[k]
                    y_sol[k] = min(y_sol[k + 1] + s_max * 1.04 * ds, max(y_sol[k + 1] + s_min * 0.92 * ds, y_sol[k]))

        smooth_y = y_sol

        # Compute signed spline curvature along the run to bank turns naturally upward on the outside!
        tang_x = np.gradient(px)
        tang_z = np.gradient(pz)
        t_len = np.hypot(tang_x, tang_z) + 1e-6
        tx_u = tang_x / t_len
        tz_u = tang_z / t_len
        dtx = np.gradient(tx_u) / (np.gradient(arclen) + 1e-4)
        dtz = np.gradient(tz_u) / (np.gradient(arclen) + 1e-4)
        curv_signed = np.clip(tx_u * dtz - tz_u * dtx, -0.008, 0.008)

        # Bounding box in grid indices for ultra-fast localized rasterization!
        half_w = width * 0.5
        pad = half_w + 96.0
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
        best_raw_y = np.zeros(sub_x.shape, dtype=np.float32)
        best_curv = np.zeros(sub_x.shape, dtype=np.float32)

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
                nx_r = dz * inv_l
                nz_r = -dx * inv_l
                signed = rx * nx_r + rz * nz_r
                best_d2 = np.where(mask, d2, best_d2)
                best_signed = np.where(mask, signed, best_signed)
                best_arc = np.where(mask, arclen[k] + (arclen[k + 1] - arclen[k]) * t, best_arc)
                best_y = np.where(mask, smooth_y[k] + (smooth_y[k + 1] - smooth_y[k]) * t, best_y)
                best_raw_y = np.where(mask, raw_y[k] + (raw_y[k + 1] - raw_y[k]) * t, best_raw_y)
                best_curv = np.where(mask, curv_signed[k] + (curv_signed[k + 1] - curv_signed[k]) * t, best_curv)

        dist = np.sqrt(best_d2)
        edge = half_w * (1.0 + 0.16 * np.sin(best_arc * 0.024 + tid * 1.1) + 0.11 * np.cos(best_arc * 0.053 - tid))
        w_groom = 1.0 - smoothstep(edge - 2.5, edge + 4.5, dist)

        # Crossfall-Preserving Longitudinal Lock:
        #   1. Locks centerline longitudinally to monotonic slope-clamped best_y (ZERO uphill walls!).
        #   2. Preserves real natural hillside cross-slope (cur_h - best_raw_y, clamped to safe skiable camber)
        #      PLUS superelevated banked turns & subtle concave gully cradle (ZERO dead 0.1-deg flat slabs!).
        if name not in ("Juniper Boulevard", "Timberline Cut", "Bumps Alley"):
            cur_h = h[iz0:iz1 + 1, ix0:ix1 + 1]
            # Extract natural transverse cross-slope from the real mountain hillside, bounded cleanly!
            max_cross_slope = 0.045 if diff == 0 else (0.088 if diff == 1 else (0.135 if diff == 2 else 0.175))
            keep_cross = 0.25 if diff == 0 else (0.38 if diff == 1 else (0.50 if diff == 2 else 0.62))
            nat_cross = np.clip((cur_h - best_raw_y) * keep_cross, -max_cross_slope * dist, max_cross_slope * dist)
            # Banked outer turns (+2..5 deg on sweeping curves) + subtle concave gully cradle
            bank_slope = np.clip(best_curv * 26.0, -0.085, 0.085)
            bank_lift = best_signed * bank_slope
            gully_cradle = (0.016 if diff in (1, 2) else 0.007) * (np.minimum(dist, edge) ** 2) / np.maximum(6.0, edge)
            nat_tilt = (0.026 if diff == 0 else (0.042 if diff == 1 else 0.058)) * np.sin(best_arc * 0.011 + tid * 0.9) * best_signed
            shaped_y = best_y + nat_cross + bank_lift + gully_cradle + nat_tilt

            cut = np.abs(shaped_y - cur_h)
            # Wide natural side-hill snowbanks so carved edges feather cleanly (<26 deg) into forest snow!
            bench_w = 1.0 - smoothstep(edge * 0.78, edge + np.minimum(92.0, 32.0 + cut * 2.85), dist)
            not_classic = ~((np.abs(sub_x - main_trail_x(sub_z)) < 26.0) & (sub_z > -40.0) & (sub_z < 1300.0))
            bench_strength = 0.97 if diff <= 1 else (0.95 if diff == 2 else 0.92)
            bw = bench_w * bench_strength * not_classic
            h[iz0:iz1 + 1, ix0:ix1 + 1] = cur_h * (1.0 - bw) + shaped_y * bw

        # Record snowy forested shoulder apron across full cut-bank blend zone so diagonal
        # subalpine trails never paint bare grey rock scar ribbons along wooded hillsides!
        w_sh = 1.0 - smoothstep(edge + 8.0, edge + 64.0, dist)
        trail_shoulder[iz0:iz1 + 1, ix0:ix1 + 1] = np.maximum(trail_shoulder[iz0:iz1 + 1, ix0:ix1 + 1], w_sh)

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

    return h.astype(np.float32), groomed_w, trail_shoulder, trail_cross, trail_along, trail_id_map, village_mask, park_mask, trail_stats


# ==============================================================================
#  STEP 4: COMPUTE BIOME, FOREST, ROCK & REGION MASKS
# ==============================================================================

def erode_cut_banks(h, gx, gz, shoulder, village, park):
    """Cut down narrow remnants between trail benches before deriving the surface masks."""
    cell = WORLD_SPAN / (H_RES - 1)
    # Propagate the lowest adjoining slope envelope over 160 m. A variable grade
    # keeps hard ribs between gullies without allowing isolated vertical towers.
    warp = 46 * (fbm_2d(gx / 123, gz / 164, 3, 381) - .5)
    strike = gx - .38 * gz + warp
    ribs = ridged_fbm_2d(strike / 62, (gz + .38 * gx) / 137, 3, 398)
    rise = cell * (.71 + .58 * ribs)
    free = 1 - np.maximum.reduce([shoulder, village, park])
    free *= smoothstep(185, 265, np.maximum(np.abs(gx), np.maximum(120 - gz, gz - 1185)))

    def envelope(surface, step):
        for _ in range(40):
            edge = np.pad(surface, 1, mode="edge")
            sides = np.minimum(np.minimum(edge[2:, 1:-1], edge[:-2, 1:-1]),
                               np.minimum(edge[1:-1, 2:], edge[1:-1, :-2]))
            corners = np.minimum(np.minimum(edge[2:, 2:], edge[:-2, :-2]),
                                 np.minimum(edge[2:, :-2], edge[:-2, 2:]))
            surface = np.minimum(surface, np.minimum(sides + step, corners + step * 1.4142))
        return surface

    # Protect high trail benches from undercutting with a second, inverted envelope.
    cap = envelope(h, rise)
    floor = -envelope(-h + 320 * free, 1.32 * rise)
    cap = np.minimum(h, np.maximum(cap, floor))

    # Recut beds across steep faces, feathering to zero on runs and plazas.
    dz, dx = np.gradient(gaussian_blur_separable(cap, 4), cell)
    steep = smoothstep(.45, .97, np.hypot(dx, dz))
    joints = ridged_fbm_2d((gz + .23 * gx + warp) / 24, gx / 54, 2, 407)
    relief = (ribs - .5) * 19 + (joints - .5) * 6
    result = h + free * (cap - h + steep * relief)
    assert np.isfinite(result).all()
    for edge in (result, result.T):
        assert np.max(np.abs(edge[[0, -1]] - edge[[1, -2]])) < 10 * cell
    protected = (shoulder == 1) | (village == 1) | (park == 1)
    assert np.array_equal(result[protected], h[protected])
    # Glacier Traverse used to leave a 190 m tower between two ski runs.
    z = int((-620 - WORLD_MIN_Z) / cell)
    x = int((-1400 - WORLD_MIN_X) / cell)
    assert result[z, x] - result[z, x - int(120 / cell)] < 110
    return result


def compute_world_masks(h, gx, gz, groomed_w, trail_shoulder, bowl_mask, village_mask, park_mask):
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
    # Suppress artificial bare rock ribbons on carved subalpine trail banks (<3120 m);
    # true natural granite cliffs & high-alpine headwalls still expose cleanly!
    joints = fbm_2d(gx * 0.026, gz * 0.019, octaves=3, seed=71)
    rock_w = smoothstep(0.765, 0.585, normal_y + (joints - 0.5) * 0.24)
    subalpine_bank = trail_shoulder * (1.0 - smoothstep(2960.0, 3200.0, elev_asl))
    rock_w *= (1 - groomed_w) * (1 - village_mask) * (1 - park_mask) * (1 - subalpine_bank * 0.96)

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
    trail_clear = 1.0 - smoothstep(0.08, 0.38, groomed_w)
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
    for idx, (_, cx, cz, rx, rz, ang, _, _, _) in enumerate(BOWLS, start=7):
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
    for name, cx, cz, rx, rz, ang, _, _, _ in BOWLS:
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
    glacier_asl = max(pk["elevationASL"] for pk in PEAKS)
    base_asl = min(v["elevationASL"] for v in VILLAGES)
    relief_m = glacier_asl - base_asl
    draw.text((48, 1980), f"Vertical Relief: {relief_m:,.0f} m (Glacier Horn {glacier_asl:,.0f} m down to Juniper Base {base_asl:,.0f} m)", font=font_sm, fill=(255, 205, 130, 255))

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
    h, groomed_w, trail_shoulder, trail_cross, trail_along, trail_id_map, village_mask, park_mask, trail_stats = \
        carve_trails_and_villages(h, gx, gz, trail_defs)

    h = erode_cut_banks(h, gx, gz, trail_shoulder, village_mask, park_mask)

    # Record actual generated elevations for peaks, bowls & spawns!
    for pk in PEAKS:
        py = float(sample_height_grid(h, np.array([pk["x"]]), np.array([pk["z"]]))[0])
        pk["elevationY"] = round(py, 2)
        pk["elevationASL"] = round(ELEV_DATUM + py, 1)
    for sp in SPAWNS:
        sy = float(sample_height_grid(h, np.array([sp["x"]]), np.array([sp["z"]]))[0])
        sp["elevationY"] = round(sy, 2)
        sp["elevationASL"] = round(ELEV_DATUM + sy, 1)

    forest_w, rock_w, flags, region_id = compute_world_masks(h, gx, gz, groomed_w, trail_shoulder, bowl_mask, village_mask, park_mask)

    for lift in LIFT_CORRIDORS:
        x0, z0 = lift["start"]
        vx, vz = np.subtract(lift["end"], lift["start"])
        t = np.clip(((gx - x0) * vx + (gz - z0) * vz) / (vx * vx + vz * vz), 0, 1)
        forest_w *= smoothstep(11, 15, np.hypot(gx - x0 - t * vx, gz - z0 - t * vz))
    # Clear trail centerlines cleanly (w_groom > 0.32) while allowing subtle reclaimed sapling edges!
    forest_w[(trail_id_map != 0) & (groomed_w > 0.32)] = 0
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
