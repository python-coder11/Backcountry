#!/usr/bin/env python3
"""Blender 5.3 headless realistic alpine skier & modular equipment builder.

Creates anatomically proportioned, articulated winter alpine skier parts plus
detailed modular ski equipment (parabolic rockered skis, touring/alpine bindings,
4-buckle ski boots, carbon poles with powder baskets) with clean joint pivots
for Unity 2-bone analytical IK & procedural skiing animation.

Exports FBX meshes to Assets/Backcountry/Art/Models/Skier/ and renders a multi-angle
visual QA showcase to Captures/blender_skier_preview.png.
"""
import math
from pathlib import Path

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

ROOT = Path(__file__).resolve().parents[1]
OUT_DIR = ROOT / "Assets/Backcountry/Art/Models/Skier"
PREVIEW_PATH = ROOT / "Captures/blender_skier_preview.png"
OUT_DIR.mkdir(parents=True, exist_ok=True)
PREVIEW_PATH.parent.mkdir(parents=True, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mat(name: str, color: tuple, roughness: float = 0.65, metallic: float = 0.0):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    return mat


def add_loft(bm, sections, mat_index=0, color=(0.5, 0.5, 0.5, 1.0),
             col_layer=None, uv_layer=None, cap_start=True, cap_end=True, segments=16,
             ring_colors=None):
    """Create a smooth organic lofted shell from cross-section specs:
    each section is (center_vec3, rx, ry, tilt_x_rad, flatness_front_back).
    """
    rings = []
    for r_idx, sec in enumerate(sections):
        center, rx, ry = sec[0], sec[1], sec[2]
        tilt_x = sec[3] if len(sec) > 3 else 0.0
        pinch = sec[4] if len(sec) > 4 else 0.0
        rot = Matrix.Rotation(tilt_x, 3, "X")
        ring = []
        v_coord = r_idx / max(1, len(sections) - 1)
        for s in range(segments):
            ang = s * 2.0 * math.pi / segments
            ca, sa = math.cos(ang), math.sin(ang)
            px = ca * rx * (1.0 - pinch * sa * sa)
            py = sa * ry
            p = Vector(center) + rot @ Vector((px, py, 0.0))
            ring.append((bm.verts.new(p), s / segments, v_coord))
        rings.append(ring)

    for r in range(len(rings) - 1):
        rc = ring_colors[r] if ring_colors is not None and r < len(ring_colors) else color
        for s in range(segments):
            ns = (s + 1) % segments
            v00, u00, w00 = rings[r][s]
            v01, u01, w01 = rings[r][ns]
            v11, u11, w11 = rings[r + 1][ns]
            v10, u10, w10 = rings[r + 1][s]
            f = bm.faces.new((v00, v01, v11, v10))
            f.material_index = mat_index
            for lp, uv in zip(f.loops, [(u00, w00), (1.0 if ns == 0 else u01, w01),
                                        (1.0 if ns == 0 else u11, w11), (u10, w10)]):
                if uv_layer is not None:
                    lp[uv_layer].uv = uv
                if col_layer is not None:
                    lp[col_layer] = rc

    if cap_start:
        rc0 = ring_colors[0] if ring_colors is not None else color
        c0 = bm.verts.new(sections[0][0])
        for s in range(segments):
            ns = (s + 1) % segments
            f = bm.faces.new((c0, rings[0][ns][0], rings[0][s][0]))
            f.material_index = mat_index
            for lp in f.loops:
                if col_layer is not None:
                    lp[col_layer] = rc0
    if cap_end:
        rc1 = ring_colors[-1] if ring_colors is not None else color
        c1 = bm.verts.new(sections[-1][0])
        for s in range(segments):
            ns = (s + 1) % segments
            f = bm.faces.new((c1, rings[-1][s][0], rings[-1][ns][0]))
            f.material_index = mat_index
            for lp in f.loops:
                if col_layer is not None:
                    lp[col_layer] = rc1


def add_beveled_box(bm, center, size, rot_euler=(0, 0, 0), bevel_amt=0.012,
                    mat_index=0, color=(0.5, 0.5, 0.5, 1.0), col_layer=None, uv_layer=None):
    existing = set(bm.faces)
    m = (Matrix.Translation(center)
         @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
         @ Matrix.Diagonal((size[0], size[1], size[2], 1.0)))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    verts = res["verts"]
    edges = list({e for v in verts for e in v.link_edges})
    if bevel_amt > 0:
        bmesh.ops.bevel(bm, geom=edges, offset=bevel_amt, segments=2, affect="EDGES", clamp_overlap=True)
    for f in set(bm.faces) - existing:
        f.material_index = mat_index
        for lp in f.loops:
            if col_layer is not None:
                lp[col_layer] = color
            if uv_layer is not None:
                p = lp.vert.co
                lp[uv_layer].uv = (p.x * 2.0, p.z * 2.0)


def finish_mesh(name: str, bm: bmesh.types.BMesh, mats: list, subdiv=0):
    bm.normal_update()
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    for poly in mesh.polygons:
        poly.use_smooth = True
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    if subdiv > 0:
        mod = obj.modifiers.new("Subsurf", "SUBSURF")
        mod.levels = subdiv
        mod.render_levels = subdiv
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=mod.name)
    return obj


# Palette (linear-friendly realistic alpine technical gear — matte Gore-Tex, slate, titanium)
# Vertex color stores: RGB = base albedo tint, A = smoothness/glossiness hint for EquipmentPBR.shader!
C_SHELL_RUST  = (0.64, 0.19, 0.06, 0.28)   # Matte alpine terracotta/rust Gore-Tex jacket
C_SHELL_DARK  = (0.09, 0.12, 0.16, 0.25)   # Charcoal technical reinforced shoulder/hood/pants
C_PANTS_SLATE = (0.11, 0.14, 0.18, 0.26)   # Insulated alpine charcoal-slate pants
C_PACK_TEAL   = (0.09, 0.24, 0.28, 0.34)   # Technical alpine backcountry pack
C_PACK_STRAP  = (0.06, 0.07, 0.09, 0.22)   # Black nylon webbing/zippers
C_ACCENT_GOLD = (0.82, 0.52, 0.10, 0.42)   # Subtle brass/ochre technical zipper/buckle accent
C_HELMET      = (0.10, 0.12, 0.15, 0.48)   # Matte-satin charcoal alpine helmet
C_GOGGLE_LENS = (0.85, 0.46, 0.14, 0.94)   # Reflective amber/gold iridium goggle lens
C_GAITER      = (0.07, 0.08, 0.10, 0.18)   # Dark merino neck gaiter
C_BOOT_SHELL  = (0.14, 0.18, 0.23, 0.56)   # Molded Pebax touring boot shell
C_BOOT_CUFF   = (0.68, 0.24, 0.08, 0.52)   # High-vis alpine cuff accent
C_GLOVE       = (0.12, 0.11, 0.10, 0.36)   # Leather-reinforced ski glove
C_SKI_TOP     = (0.12, 0.22, 0.28, 0.72)   # Satin deep alpine slate-teal topsheet
C_SKI_TIP     = (0.76, 0.30, 0.08, 0.68)   # Freeride nose accent graphic
C_SKI_BASE    = (0.04, 0.04, 0.05, 0.60)   # Sintered black P-Tex base
C_SKI_EDGE    = (0.76, 0.80, 0.84, 0.88)   # Brushed steel edge / binding metal
C_SKIN_PLUSH  = (0.68, 0.52, 0.16, 0.12)   # Mohair climbing skin plush (under ski)
C_POLE_SHAFT  = (0.15, 0.17, 0.20, 0.65)   # Carbon ski pole shaft


def build_pelvis(mats):
    """Pivot at hip center (0, 0, 0). Blender +Y is forward, +Z is up."""
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")
    sections = [
        ((0, 0.00, -0.15), 0.158, 0.106, 0.0, 0.12),
        ((0, 0.005, -0.06), 0.172, 0.116, 0.0, 0.14),
        ((0, 0.005,  0.03), 0.168, 0.114, 0.0, 0.14),
        ((0, 0.00,  0.10), 0.156, 0.106, 0.0, 0.10),
    ]
    add_loft(bm, sections, 0, C_PANTS_SLATE, col, uv, segments=18)
    return finish_mesh("Skier_Pelvis", bm, mats, subdiv=1)


def build_torso(mats):
    """Pivot at lower spine / waist (0, 0, 0). Seamless Gore-Tex freeride jacket + touring pack."""
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")

    # Single seamless alpine hardshell freeride jacket extending down over hips to storm collar
    jacket = [
        ((0, -0.01, -0.17), 0.212, 0.146, 0.0, 0.12),  # Storm skirt hem over upper hips
        ((0,  0.00, -0.08), 0.204, 0.140, 0.0, 0.12),
        ((0,  0.008, 0.03), 0.190, 0.132, 0.0, 0.14),  # Athletic waist taper
        ((0,  0.014, 0.16), 0.200, 0.142, 0.0, 0.15),
        ((0,  0.018, 0.30), 0.222, 0.148, 0.0, 0.16),  # Broad athletic chest
        ((0,  0.012, 0.41), 0.238, 0.138, 0.0, 0.17),  # Shoulder yoke transition
        ((0,  0.006, 0.48), 0.184, 0.116, 0.0, 0.14),
        ((0,  0.002, 0.53), 0.104, 0.100, 0.0, 0.06),  # High storm collar base
        ((0,  0.005, 0.59), 0.096, 0.096, 0.0, 0.04),  # Storm collar rim
    ]
    jacket_colors = [
        C_SHELL_DARK,   # Reinforced dark powder-skirt hem trim
        C_SHELL_RUST,
        C_SHELL_RUST,
        C_SHELL_RUST,
        C_SHELL_RUST,
        C_SHELL_DARK,   # Reinforced dark charcoal shoulder yoke (zero z-fighting!)
        C_SHELL_DARK,
        C_SHELL_DARK,
    ]
    add_loft(bm, jacket, 0, C_SHELL_RUST, col, uv, segments=22, ring_colors=jacket_colors)

    # Folded storm hood tucked naturally behind collar (-Y is back!)
    hood = [
        ((0, -0.105, 0.44), 0.118, 0.044, 0.2, 0.0),
        ((0, -0.125, 0.50), 0.134, 0.052, 0.1, 0.0),
        ((0, -0.098, 0.55), 0.108, 0.044, -0.1, 0.0),
    ]
    add_loft(bm, hood, 0, C_SHELL_DARK, col, uv, segments=14)

    # Technical backcountry 24L touring backpack (-Y back of torso)
    pack_main = [
        ((0, -0.162, 0.05), 0.124, 0.052, 0.0, 0.15),
        ((0, -0.182, 0.16), 0.144, 0.068, 0.0, 0.18),
        ((0, -0.186, 0.30), 0.142, 0.072, 0.0, 0.18),
        ((0, -0.174, 0.40), 0.126, 0.060, 0.0, 0.15),
        ((0, -0.148, 0.45), 0.096, 0.040, 0.0, 0.10),
    ]
    add_loft(bm, pack_main, 0, C_PACK_TEAL, col, uv, segments=16)

    # Outer avalanche-gear pocket shell on back of pack
    pocket = [
        ((0, -0.222, 0.13), 0.102, 0.030, 0.0, 0.12),
        ((0, -0.236, 0.25), 0.108, 0.034, 0.0, 0.12),
        ((0, -0.220, 0.36), 0.094, 0.026, 0.0, 0.10),
    ]
    add_loft(bm, pocket, 0, C_SHELL_DARK, col, uv, segments=14)

    # Subtle vertical ochre avalanche-access zip accent
    add_beveled_box(bm, (0.0, -0.262, 0.25), (0.016, 0.014, 0.18), bevel_amt=0.004,
                    mat_index=0, color=C_ACCENT_GOLD, col_layer=col, uv_layer=uv)
    # Shoulder straps wrapping smoothly over front shoulders
    for side in (-1, 1):
        strap = [
            ((side * 0.125, -0.13, 0.42), 0.026, 0.014, 0.0, 0.0),
            ((side * 0.132,  0.02, 0.46), 0.026, 0.014, 0.0, 0.0),
            ((side * 0.132,  0.14, 0.36), 0.026, 0.013, 0.0, 0.0),
            ((side * 0.125,  0.14, 0.14), 0.022, 0.013, 0.0, 0.0),
        ]
        add_loft(bm, strap, 0, C_PACK_STRAP, col, uv, segments=8)

    return finish_mesh("Skier_Torso", bm, mats, subdiv=1)


def build_head(mats):
    """Pivot at neck joint (0, 0, 0). Helmet + reflective goggles + neck gaiter."""
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")

    # Dark merino gaiter / lower face
    gaiter = [
        ((0, 0.00, -0.02), 0.072, 0.074, 0.0, 0.0),
        ((0, 0.005, 0.04), 0.076, 0.082, 0.0, 0.0),
        ((0, 0.012, 0.11), 0.082, 0.094, 0.0, 0.0),
        ((0, 0.008, 0.16), 0.086, 0.098, 0.0, 0.0),
    ]
    add_loft(bm, gaiter, 0, C_GAITER, col, uv, segments=16)

    # Sculpted matte alpine ski helmet dome (sits cleanly above goggles & over ears)
    helmet = [
        ((0, -0.018, 0.08), 0.096, 0.106, -0.10, 0.04),
        ((0, -0.010, 0.14), 0.112, 0.122, -0.05, 0.05),
        ((0,  0.000, 0.21), 0.114, 0.126,  0.00, 0.05),
        ((0, -0.004, 0.26), 0.096, 0.108,  0.00, 0.04),
        ((0, -0.008, 0.295), 0.054, 0.062, 0.00, 0.02),
    ]
    add_loft(bm, helmet, 0, C_HELMET, col, uv, segments=20)

    # Goggle elastic strap around helmet
    strap = [
        ((0, -0.006, 0.150), 0.117, 0.127, 0.0, 0.04),
        ((0, -0.006, 0.188), 0.117, 0.127, 0.0, 0.04),
    ]
    add_loft(bm, strap, 0, C_PACK_TEAL, col, uv, cap_start=False, cap_end=False, segments=20)

    # Curved panoramic iridium ski goggles on front (+Y)
    goggle_frame = [
        ((0, 0.095, 0.130), 0.086, 0.026, 0.0, 0.10),
        ((0, 0.104, 0.165), 0.092, 0.030, 0.0, 0.12),
        ((0, 0.096, 0.198), 0.084, 0.024, 0.0, 0.10),
    ]
    add_loft(bm, goggle_frame, 0, C_PACK_STRAP, col, uv, segments=16)

    lens = [
        ((0, 0.114, 0.138), 0.078, 0.018, 0.0, 0.08),
        ((0, 0.122, 0.165), 0.084, 0.022, 0.0, 0.10),
        ((0, 0.115, 0.192), 0.076, 0.017, 0.0, 0.08),
    ]
    add_loft(bm, lens, 0, C_GOGGLE_LENS, col, uv, segments=16)

    return finish_mesh("Skier_Head", bm, mats, subdiv=1)


def build_limb(name: str, length: float, r_top: float, r_mid: float, r_bot: float,
               color_main, color_cuff, mats, cuff_frac=0.18):
    """Build an articulated limb extending from pivot (0,0,0) DOWN along -Z to (0,0,-length),
    with rounded spherical joint caps at both ends so IK bending never pinches or exposes gaps.
    """
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")
    sections = [
        ((0, 0,  r_top * 0.72),          r_top * 0.42, r_top * 0.42, 0.0, 0.0),
        ((0, 0,  r_top * 0.35),          r_top * 0.86, r_top * 0.86, 0.0, 0.0),
        ((0, 0, -length * 0.06),         r_top,        r_top * 1.02, 0.0, 0.0),
        ((0, 0, -length * 0.45),         r_mid,        r_mid * 1.03, 0.0, 0.0),
        ((0, 0, -length * (1.0 - cuff_frac)), r_bot * 1.04, r_bot * 1.05, 0.0, 0.0),
        ((0, 0, -length),                r_bot,        r_bot,        0.0, 0.0),
        ((0, 0, -length - r_bot * 0.45), r_bot * 0.55, r_bot * 0.55, 0.0, 0.0),
    ]
    ring_cols = [color_main, color_main, color_main, color_main,
                 color_cuff if color_cuff is not None else color_main,
                 color_cuff if color_cuff is not None else color_main]
    add_loft(bm, sections, 0, color_main, col, uv, segments=14, ring_colors=ring_cols)
    return finish_mesh(name, bm, mats, subdiv=1)


def build_glove(mats):
    """Pivot at wrist (0,0,0), extends along -Z to grip pole."""
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")
    sections = [
        ((0, 0,  0.02), 0.056, 0.052, 0.0, 0.0),
        ((0, 0, -0.04), 0.050, 0.046, 0.0, 0.0),
        ((0, 0.008, -0.10), 0.048, 0.056, 0.0, 0.1),
        ((0, 0.005, -0.14), 0.038, 0.042, 0.0, 0.1),
    ]
    add_loft(bm, sections, 0, C_GLOVE, col, uv, segments=12)
    return finish_mesh("Skier_Glove", bm, mats, subdiv=1)


def build_ski_boot(mats):
    """Pivot at sole/binding interface (0,0,0), extends UP along +Z and forward along +Y."""
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")

    # Lower molded shell (toe to heel)
    add_beveled_box(bm, (0.0, 0.045, 0.052), (0.106, 0.310, 0.098), bevel_amt=0.022,
                    mat_index=0, color=C_BOOT_SHELL, col_layer=col, uv_layer=uv)
    # Vibram lugged touring sole welt
    add_beveled_box(bm, (0.0, 0.045, 0.012), (0.112, 0.324, 0.026), bevel_amt=0.006,
                    mat_index=0, color=C_PACK_STRAP, col_layer=col, uv_layer=uv)
    # Forward-angled articulated touring cuff (+12 deg lean forward toward +Y)
    cuff = [
        ((0, -0.02, 0.08), 0.058, 0.068, 0.0, 0.0),
        ((0,  0.00, 0.19), 0.062, 0.072, 0.0, 0.0),
        ((0,  0.03, 0.30), 0.066, 0.074, 0.0, 0.0),
    ]
    add_loft(bm, cuff, 0, C_BOOT_SHELL, col, uv, segments=14)
    # High-vis upper power strap & cuff spoiler
    strap = [
        ((0, 0.022, 0.255), 0.069, 0.078, 0.0, 0.0),
        ((0, 0.030, 0.295), 0.070, 0.079, 0.0, 0.0),
    ]
    add_loft(bm, strap, 0, C_BOOT_CUFF, col, uv, segments=14)
    # 3 metallic micro-buckles on front/outer shell
    for bz, by in ((0.085, 0.12), (0.155, 0.055), (0.225, 0.068)):
        add_beveled_box(bm, (0.0, by, bz), (0.098, 0.026, 0.018), bevel_amt=0.004,
                        mat_index=0, color=C_SKI_EDGE, col_layer=col, uv_layer=uv)
    return finish_mesh("Skier_Boot", bm, mats, subdiv=0)


def build_alpine_ski(mats):
    """Realistic 1.82m freeride/all-mountain ski with parabolic sidecut, tip/tail rocker,
    beveled sidewalls, steel edges, and integrated hybrid touring binding.
    Pivot at binding boot-center (0, 0, 0). Forward is +Y, up is +Z.
    """
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")

    # Longitudinal stations from tail (-0.84m) to tip (+0.98m)
    stations = [
        # (y, half_width, thickness, camber_rocker_z, tip_tint_blend)
        (-0.84, 0.018, 0.005, 0.048, 0.8),
        (-0.80, 0.048, 0.007, 0.024, 0.5),
        (-0.72, 0.058, 0.009, 0.006, 0.0),
        (-0.52, 0.055, 0.012, 0.001, 0.0),
        (-0.25, 0.049, 0.015, 0.003, 0.0),
        ( 0.00, 0.048, 0.017, 0.005, 0.0),  # 96mm waist underfoot
        ( 0.28, 0.051, 0.014, 0.003, 0.0),
        ( 0.58, 0.059, 0.011, 0.002, 0.0),
        ( 0.76, 0.064, 0.009, 0.016, 0.4),  # 128mm shovel start of rocker
        ( 0.88, 0.058, 0.007, 0.052, 1.0),
        ( 0.95, 0.036, 0.006, 0.098, 1.0),
        ( 0.99, 0.012, 0.005, 0.132, 1.0),  # Rockered freeride shovel tip!
    ]

    # Cross-section per station: 6-point beveled alpine ski profile (base L/R, sidewall L/R, top bevel L/R)
    rings = []
    for idx, (y, hw, th, rz, tip_b) in enumerate(stations):
        pts = [
            (-hw,        y, rz),                 # 0 base left edge
            ( hw,        y, rz),                 # 1 base right edge
            ( hw * 0.97, y, rz + th * 0.45),     # 2 right sidewall
            ( hw * 0.84, y, rz + th),            # 3 top right
            (-hw * 0.84, y, rz + th),            # 4 top left
            (-hw * 0.97, y, rz + th * 0.45),     # 5 left sidewall
        ]
        rings.append(([bm.verts.new(p) for p in pts], idx / (len(stations) - 1), tip_b))

    def lerp_col(a, b, t):
        return tuple(a[i] * (1.0 - t) + b[i] * t for i in range(4))

    for i in range(len(rings) - 1):
        r0, v0, tb0 = rings[i]
        r1, v1, tb1 = rings[i + 1]
        tb = 0.5 * (tb0 + tb1)
        top_c = lerp_col(C_SKI_TOP, C_SKI_TIP, tb)
        # Subtle racing stripe graphics mid-ski
        if 0.35 < v0 < 0.65:
            top_c = lerp_col(top_c, C_SHELL_DARK, 0.35)
        for s in range(6):
            ns = (s + 1) % 6
            f = bm.faces.new((r0[s], r0[ns], r1[ns], r1[s]))
            f.material_index = 0
            c = C_SKI_BASE if s == 0 else (C_SKI_EDGE if s in (1, 5) else (C_ACCENT_GOLD if s in (2, 4) else top_c))
            for lp in f.loops:
                lp[col] = c
                lp[uv].uv = (s / 6.0, v0)

    # Cap tail & tip cleanly
    for r_verts, rev in ((rings[0][0], True), (rings[-1][0], False)):
        f = bm.faces.new(tuple(reversed(r_verts)) if rev else tuple(r_verts))
        f.material_index = 0
        for lp in f.loops:
            lp[col] = C_SKI_TIP if not rev else C_SKI_TOP

    # Detailed Alpine/Touring Binding assembly mounted at y ∈ [-0.22, +0.24]
    # Binding base rail plate
    add_beveled_box(bm, (0.0, 0.02, 0.022), (0.068, 0.42, 0.012), bevel_amt=0.003,
                    mat_index=0, color=C_PACK_STRAP, col_layer=col, uv_layer=uv)
    # Toe piece with metallic wings
    add_beveled_box(bm, (0.0, 0.195, 0.042), (0.078, 0.088, 0.036), bevel_amt=0.008,
                    mat_index=0, color=C_BOOT_SHELL, col_layer=col, uv_layer=uv)
    add_beveled_box(bm, (0.0, 0.185, 0.045), (0.092, 0.042, 0.018), bevel_amt=0.004,
                    mat_index=0, color=C_SKI_EDGE, col_layer=col, uv_layer=uv)
    # Heel tower & climbing riser accent
    add_beveled_box(bm, (0.0, -0.155, 0.056), (0.072, 0.112, 0.062), bevel_amt=0.010,
                    mat_index=0, color=C_PACK_STRAP, col_layer=col, uv_layer=uv)
    add_beveled_box(bm, (0.0, -0.175, 0.082), (0.058, 0.052, 0.020), bevel_amt=0.004,
                    mat_index=0, color=C_BOOT_CUFF, col_layer=col, uv_layer=uv)

    return finish_mesh("Ski_AllMountain", bm, mats, subdiv=0)


def build_ski_pole(mats):
    """1.22m carbon alpine pole with ergonomic grip, strap loop, powder basket & tip.
    Pivot at grip center (0, 0, 0), shaft extends DOWN along -Z to -1.12m.
    """
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")

    # Ergonomic molded rubber grip (+0.07 to -0.09)
    grip = [
        ((0, 0,  0.075), 0.020, 0.022, 0.0, 0.0),
        ((0, 0,  0.055), 0.018, 0.020, 0.0, 0.0),
        ((0, 0, -0.075), 0.015, 0.017, 0.0, 0.0),
        ((0, 0, -0.095), 0.019, 0.021, 0.0, 0.0),
    ]
    add_loft(bm, grip, 0, C_PACK_STRAP, col, uv, segments=10)

    # Tapered carbon shaft
    shaft = [
        ((0, 0, -0.09), 0.009, 0.009, 0.0, 0.0),
        ((0, 0, -0.60), 0.008, 0.008, 0.0, 0.0),
        ((0, 0, -1.08), 0.006, 0.006, 0.0, 0.0),
        ((0, 0, -1.14), 0.003, 0.003, 0.0, 0.0),
    ]
    add_loft(bm, shaft, 0, C_POLE_SHAFT, col, uv, segments=8)

    # Subtle accent stripe near upper shaft
    stripe = [
        ((0, 0, -0.18), 0.0096, 0.0096, 0.0, 0.0),
        ((0, 0, -0.28), 0.0094, 0.0094, 0.0, 0.0),
    ]
    add_loft(bm, stripe, 0, C_ACCENT_GOLD, col, uv, cap_start=False, cap_end=False, segments=8)

    # Wide circular powder basket at -1.03m
    basket = [
        ((0, 0, -1.015), 0.012, 0.012, 0.0, 0.0),
        ((0, 0, -1.028), 0.048, 0.048, 0.0, 0.0),
        ((0, 0, -1.038), 0.048, 0.048, 0.0, 0.0),
        ((0, 0, -1.045), 0.010, 0.010, 0.0, 0.0),
    ]
    add_loft(bm, basket, 0, C_PACK_STRAP, col, uv, segments=14)

    return finish_mesh("Pole_Alpine", bm, mats, subdiv=0)


def export_fbx(obj, path: Path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    # Blender parts are built with +Y forward, +Z up.
    # Exporting axis_forward="Z", axis_up="Y" maps Blender +Y -> Unity +Z (true forward!) and +Z -> Unity +Y (up!).
    bpy.ops.export_scene.fbx(
        filepath=str(path),
        use_selection=True,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="Z",
        axis_up="Y",
        bake_space_transform=True,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        use_custom_props=False,
        path_mode="AUTO",
        embed_textures=False,
    )
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    print(f"Exported {path.name}: {len(obj.data.vertices)} verts, {tris} tris")


def make_vcol_preview_mat():
    """Render vertex-color RGB + smoothness(A) accurately in Blender preview."""
    mat = bpy.data.materials.new("EquipmentPreview")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    vcol = nt.nodes.new("ShaderNodeVertexColor")
    vcol.layer_name = "Color"
    inv = nt.nodes.new("ShaderNodeMath")
    inv.operation = "SUBTRACT"
    inv.inputs[0].default_value = 1.0
    nt.links.new(vcol.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(vcol.outputs["Alpha"], inv.inputs[1])
    nt.links.new(inv.outputs["Value"], bsdf.inputs["Roughness"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def assemble_pose_instance(parts, offset_x: float, yaw_deg: float, athletic_stance=True):
    """Duplicate and assemble skier parts in an athletic skiing stance for visual QA."""
    root = bpy.data.objects.new(f"Pose_{offset_x}", None)
    root.location = (offset_x, 0.0, 0.0)
    root.rotation_euler = Euler((0, 0, math.radians(yaw_deg)), "XYZ")
    bpy.context.collection.objects.link(root)

    def place(key, loc, rot_deg=(0, 0, 0), parent=root):
        dup = parts[key].copy()
        dup.data = parts[key].data
        dup.hide_render = False
        dup.hide_viewport = False
        dup.location = loc
        dup.rotation_euler = Euler([math.radians(a) for a in rot_deg], "XYZ")
        dup.parent = parent
        bpy.context.collection.objects.link(dup)
        return dup

    # Skis + boots on ground
    for s in (-1, 1):
        place("ski", (s * 0.16, 0.0, 0.0))
        place("boot", (s * 0.16, 0.0, 0.025))
    # Athletic flexed knees & hips (clean alignment with boot cuff)
    pelvis = place("pelvis", (0, -0.08, 0.84), (10, 0, 0))
    for s in (-1, 1):
        thigh = place("thigh", (s * 0.14, 0.0, -0.04), (34, 0, 0), pelvis)
        place("shin", (0, 0.0, -0.42), (-52, 0, 0), thigh)
    torso = place("torso", (0, 0.0, 0.10), (16, 0, 0), pelvis)
    place("head", (0, 0.01, 0.54), (-14, 0, 0), torso)
    for s in (-1, 1):
        ua = place("upper_arm", (s * 0.195, 0.01, 0.40), (34, s * 14, 0), torso)
        fa = place("forearm", (0, 0.0, -0.29), (54, -s * 12, 0), ua)
        gl = place("glove", (0, 0.0, -0.26), (0, 0, 0), fa)
        place("pole", (0, 0.0, -0.09), (-118, s * 8, 0), gl)


def render_showcase(parts):
    """Render front 3/4, back 3/4 (chase camera view!), and close-up ski/boot showcase."""
    # Hide original export-origin parts
    for obj in parts.values():
        obj.hide_render = True
        obj.hide_viewport = True

    # Assemble 3 poses side by side: Chase back-3/4, Front-3/4, Side profile
    assemble_pose_instance(parts, -1.35, 162.0)  # Back 3/4 (like chase camera!)
    assemble_pose_instance(parts,  0.00,  22.0)  # Front 3/4
    assemble_pose_instance(parts,  1.35,  90.0)  # Side athletic stance profile

    scene = bpy.context.scene
    for eng in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE", "CYCLES"):
        try:
            scene.render.engine = eng
            break
        except TypeError:
            continue
    scene.render.resolution_x = 1500
    scene.render.resolution_y = 840
    scene.render.filepath = str(PREVIEW_PATH)
    scene.render.image_settings.file_format = "PNG"

    world = bpy.data.worlds.new("SkierPreview")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.45, 0.62, 0.85, 1.0)
        bg.inputs["Strength"].default_value = 0.85

    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
    ground = bpy.context.active_object
    ground.data.materials.append(make_mat("SnowFloor", (0.86, 0.90, 0.95), roughness=0.52))

    sun_data = bpy.data.lights.new("Sun", type="SUN")
    sun_data.energy = 4.0
    sun_data.color = (1.0, 0.95, 0.86)
    sun = bpy.data.objects.new("Sun", sun_data)
    sun.rotation_euler = Euler((math.radians(52), math.radians(15), math.radians(-35)), "XYZ")
    bpy.context.collection.objects.link(sun)

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 50
    cam = bpy.data.objects.new("Cam", cam_data)
    cam.location = (0.0, -4.65, 1.15)
    direction = Vector((0.0, 0.0, 0.92)) - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    bpy.ops.render.render(write_still=True)
    print(f"Saved skier visual QA showcase to {PREVIEW_PATH}")


def main():
    clear_scene()
    mat = make_vcol_preview_mat()
    mats = [mat]

    parts = {
        "pelvis": build_pelvis(mats),
        "torso": build_torso(mats),
        "head": build_head(mats),
        "thigh": build_limb("Skier_Thigh", 0.44, 0.104, 0.088, 0.076, C_PANTS_SLATE, C_SHELL_DARK, mats, 0.14),
        "shin": build_limb("Skier_Shin", 0.42, 0.076, 0.078, 0.090, C_PANTS_SLATE, C_SHELL_DARK, mats, 0.28),
        "upper_arm": build_limb("Skier_UpperArm", 0.30, 0.078, 0.066, 0.058, C_SHELL_RUST, C_SHELL_DARK, mats, 0.14),
        "forearm": build_limb("Skier_Forearm", 0.27, 0.058, 0.052, 0.050, C_SHELL_RUST, C_SHELL_DARK, mats, 0.20),
        "glove": build_glove(mats),
        "boot": build_ski_boot(mats),
        "ski": build_alpine_ski(mats),
        "pole": build_ski_pole(mats),
    }

    for obj in parts.values():
        export_fbx(obj, OUT_DIR / f"{obj.name}.fbx")

    render_showcase(parts)


if __name__ == "__main__":
    main()
