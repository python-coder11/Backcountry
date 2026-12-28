#!/usr/bin/env python3
"""Blender 5.3 headless continuous-mesh rigged humanoid alpine skier & freeride equipment builder.

Builds a realistic, anatomically proportioned, continuous skinned humanoid freeride skier:
  - Athletic V-tapered Gore-Tex shell jacket (burnt-crimson/rust with charcoal reinforcement panels,
    tailored waist, cloth creases, collar & dropped storm hood)
  - Detailed matte charcoal + alpine teal Cordura backcountry pack with straps & hipbelt
  - Baggy articulated charcoal snow pants with natural knee folds & gaiter cuffs over 4-buckle boots
  - Realistic matte-black alpine freeride helmet, wide strap, curved amber-iridium frameless goggles
  - Bound to a clean 19-bone Unity-ready Armature (exported with axis_forward="-Z", axis_up="Y"
    so Blender +Y maps cleanly to Unity +Z forward and -X/+X map strictly to Left/Right!)

Also builds high-detail UV-mapped freeride skis (with outward-recalculated normals so the vibrant
orange-chevron topsheet graphic shines in both 1st-person and chase views) and freeride poles.
"""
import math
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

ROOT = Path(__file__).resolve().parents[1]
OUT_DIR = ROOT / "Assets/Backcountry/Art/Models/Skier"
TEX_DIR = ROOT / "Assets/Backcountry/Art/Textures"
PREVIEW_PATH = ROOT / "Captures/blender_skinned_skier_qa.png"
OUT_DIR.mkdir(parents=True, exist_ok=True)
TEX_DIR.mkdir(parents=True, exist_ok=True)
PREVIEW_PATH.parent.mkdir(parents=True, exist_ok=True)


def generate_ski_topsheet_texture():
    """Create a vibrant, crisp modern freeride ski topsheet graphic (512x1024)."""
    w, h = 512, 1024
    ys, xs = np.meshgrid(np.linspace(0, 1, h, dtype=np.float32),
                         np.linspace(0, 1, w, dtype=np.float32), indexing="ij")
    rgba = np.ones((h, w, 4), dtype=np.float32)

    # Matte charcoal-graphite midsection
    rgba[:, :, 0] = 0.09
    rgba[:, :, 1] = 0.11
    rgba[:, :, 2] = 0.14

    stripe = ((np.arange(h) // 4) % 2 == 0).astype(np.float32)[:, None] * 0.022
    rgba[:, :, :3] += stripe[:, :, None]

    # Deep alpine teal tail section with bold orange tail tip
    tail_m = ys < 0.30
    rgba[tail_m, 0] = 0.06
    rgba[tail_m, 1] = 0.28
    rgba[tail_m, 2] = 0.34
    tail_tip = ys < 0.09
    rgba[tail_tip, :3] = (0.95, 0.38, 0.06)

    # Bold luminous amber-orange freeride nose shovel (ys > 0.66 — iconic in 1st-person like Ref #1 & #5!)
    tip_m = ys > 0.66
    t_tip = np.clip((ys - 0.66) / 0.34, 0.0, 1.0)
    rgba[:, :, 0] = np.where(tip_m, 0.96, rgba[:, :, 0])
    rgba[:, :, 1] = np.where(tip_m, 0.36 + 0.36 * t_tip, rgba[:, :, 1])
    rgba[:, :, 2] = np.where(tip_m, 0.05, rgba[:, :, 2])

    # Crisp diagonal racing stripes across mid-shovel
    diag = ys - 0.14 * xs
    s1 = (diag > 0.59) & (diag < 0.65)
    s2 = (diag > 0.65) & (diag < 0.68)
    rgba[s1, :3] = (0.06, 0.08, 0.10)
    rgba[s2, :3] = (0.96, 0.97, 0.99)

    # Sharp mountain-peak chevron emblem on shovel
    cx = np.abs(xs - 0.5)
    peak_outer = (ys > 0.76) & (ys < 0.91 - cx * 0.52)
    peak_inner = (ys > 0.785) & (ys < 0.885 - cx * 0.52)
    peak_core  = (ys > 0.785) & (ys < 0.845 - cx * 0.52)
    rgba[peak_outer, :3] = (0.06, 0.08, 0.10)
    rgba[peak_inner, :3] = (0.96, 0.97, 0.99)
    rgba[peak_core,  :3] = (0.94, 0.38, 0.06)

    # Bright brushed-steel edge borders
    edge_m = (xs < 0.055) | (xs > 0.945)
    rgba[edge_m, :3] = (0.78, 0.82, 0.86)

    img = bpy.data.images.new("SkiTopsheetGen", width=w, height=h, alpha=False)
    img.pixels.foreach_set(rgba.ravel())
    path = TEX_DIR / "SkiTopsheetAlbedo.png"
    img.filepath_raw = str(path)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print(f"Wrote {path.name}")


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


# Realistic technical alpine freeride outerwear palette (Ref #3, #5, #6, #7!)
C_JACKET_MAIN = (0.70, 0.17, 0.06, 0.22)   # Vibrant burnt-orange/rust Gore-Tex shell (Ref #3 & #5!)
C_JACKET_SHAD = (0.52, 0.11, 0.04, 0.20)   # Darker storm-flap / seam panels
C_JACKET_DARK = (0.07, 0.09, 0.11, 0.22)   # Matte charcoal reinforced shoulders, collar & cuffs
C_PANTS_DARK  = (0.08, 0.10, 0.12, 0.22)   # Deep graphite-charcoal insulated snow pants
C_PANTS_KNEE  = (0.11, 0.13, 0.15, 0.25)   # Articulated reinforced knee & scuff cuffs
C_PACK_TEAL   = (0.06, 0.36, 0.42, 0.30)   # Distinct alpine teal Cordura pack body (Ref #5!)
C_PACK_DARK   = (0.05, 0.06, 0.08, 0.26)   # Matte black pack panels, lid & harness straps
C_ACCENT_RED  = (0.90, 0.26, 0.06, 0.44)   # Avalanche pull-tab / pack accent strap
C_HELMET      = (0.07, 0.08, 0.10, 0.44)   # Matte-satin black freeride helmet
C_GOGGLE_LENS = (0.92, 0.48, 0.09, 0.94)   # Reflective curved amber-gold iridium goggle lens
C_BALACLAVA   = (0.05, 0.06, 0.07, 0.16)   # Matte merino balaclava
C_GLOVE       = (0.07, 0.08, 0.09, 0.36)   # Black leather freeride gloves
C_BOOT_SHELL  = (0.11, 0.13, 0.17, 0.56)   # Molded alpine touring boot shell
C_BOOT_ACCENT = (0.86, 0.30, 0.06, 0.54)   # Boot power strap
C_METAL       = (0.78, 0.82, 0.86, 0.86)   # Buckles & binding steel


def add_organic_tube(bm, rings_spec, col_layer, uv_layer, part_layer=None, part_id=0,
                     segments=20, cap_start=False, cap_end=False, cloth_fold=0.0, crease_z=0.0):
    """Loft a smooth organic outerwear tube with realistic cloth folds & anatomical cross-section."""
    ring_verts = []
    for r_i, (center, rx, ry, rot, col, pinch) in enumerate(rings_spec):
        v_coord = r_i / max(1, len(rings_spec) - 1)
        row = []
        for s in range(segments):
            ang = s * 2.0 * math.pi / segments
            ca, sa = math.cos(ang), math.sin(ang)
            fold = 1.0 + cloth_fold * (
                math.sin(ang * 3.0 + r_i * 1.4) * 0.45
                + math.cos(ang * 5.0 - r_i * 1.1) * 0.35
                + math.sin(r_i * 2.4) * crease_z
            )
            px = ca * rx * (1.0 - pinch * sa * sa) * fold
            py = sa * ry * fold
            p = Vector(center) + rot @ Vector((px, py, 0.0))
            v = bm.verts.new(p)
            if part_layer is not None:
                v[part_layer] = part_id
            row.append((v, s / segments, v_coord, col))
        ring_verts.append(row)

    for r in range(len(ring_verts) - 1):
        for s in range(segments):
            ns = (s + 1) % segments
            v00, u00, w00, c00 = ring_verts[r][s]
            v01, u01, w01, c01 = ring_verts[r][ns]
            v11, u11, w11, c11 = ring_verts[r + 1][ns]
            v10, u10, w10, c10 = ring_verts[r + 1][s]
            f = bm.faces.new((v00, v01, v11, v10))
            for lp, uv, cc in zip(f.loops,
                                  [(u00, w00), (1.0 if ns == 0 else u01, w01),
                                   (1.0 if ns == 0 else u11, w11), (u10, w10)],
                                  [c00, c01, c11, c10]):
                lp[uv_layer].uv = uv
                lp[col_layer] = cc

    if cap_start:
        c0 = bm.verts.new(rings_spec[0][0])
        if part_layer is not None:
            c0[part_layer] = part_id
        col0 = rings_spec[0][4]
        for s in range(segments):
            ns = (s + 1) % segments
            f = bm.faces.new((c0, ring_verts[0][ns][0], ring_verts[0][s][0]))
            for lp in f.loops:
                lp[col_layer] = col0
                lp[uv_layer].uv = (0.5, 0.0)
    if cap_end:
        c1 = bm.verts.new(rings_spec[-1][0])
        if part_layer is not None:
            c1[part_layer] = part_id
        col1 = rings_spec[-1][4]
        for s in range(segments):
            ns = (s + 1) % segments
            f = bm.faces.new((c1, ring_verts[-1][s][0], ring_verts[-1][ns][0]))
            for lp in f.loops:
                lp[col_layer] = col1
                lp[uv_layer].uv = (0.5, 1.0)
    return ring_verts


def add_beveled_box(bm, center, size, rot_euler, bevel_amt, color, col_layer, uv_layer,
                    part_layer=None, part_id=0):
    existing = set(bm.faces)
    m = (Matrix.Translation(center)
         @ Euler(rot_euler, "XYZ").to_matrix().to_4x4()
         @ Matrix.Diagonal((size[0], size[1], size[2], 1.0)))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    edges = list({e for v in res["verts"] for e in v.link_edges})
    if bevel_amt > 0:
        bmesh.ops.bevel(bm, geom=edges, offset=bevel_amt, segments=2, affect="EDGES", clamp_overlap=True)
    for f in set(bm.faces) - existing:
        for lp in f.loops:
            lp[col_layer] = color
            if part_layer is not None:
                lp.vert[part_layer] = part_id
            p = lp.vert.co
            lp[uv_layer].uv = (p.x * 2.5, p.z * 2.5)


def build_armature():
    """Anatomically proportioned 1.78m human skeleton in neutral A-pose.
    Blender space: +Y forward (goggles/toes), -Y back (pack/hood), +Z up, -X Left, +X Right.
    Exported with axis_forward="-Z", axis_up="Y" -> Unity +Z forward, +Y up, -X Left, +X Right!
    """
    arm_data = bpy.data.armatures.new("SkierArmature")
    arm_obj = bpy.data.objects.new("SkierArmature", arm_data)
    bpy.context.collection.objects.link(arm_obj)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="EDIT")

    eb = arm_data.edit_bones

    def make_bone(name, head, tail, parent=None, roll=0.0):
        b = eb.new(name)
        b.head = Vector(head)
        b.tail = Vector(tail)
        b.roll = roll
        if parent:
            b.parent = eb[parent]
        return b

    make_bone("Hips",  (0, 0.00, 0.94), (0, 0.00, 1.06))
    make_bone("Spine", (0, 0.00, 1.06), (0, 0.00, 1.25), "Hips")
    make_bone("Chest", (0, 0.00, 1.25), (0, 0.00, 1.47), "Spine")
    make_bone("Neck",  (0, 0.00, 1.47), (0, 0.008, 1.55), "Chest")
    make_bone("Head",  (0, 0.008, 1.55), (0, 0.008, 1.79), "Neck")

    for side, s in (("L", -1.0), ("R", 1.0)):
        make_bone(f"Thigh_{side}", (s * 0.105, 0.00, 0.92), (s * 0.115, 0.015, 0.51), "Hips")
        make_bone(f"Shin_{side}",  (s * 0.115, 0.015, 0.51), (s * 0.115, -0.01, 0.11), f"Thigh_{side}")
        make_bone(f"Foot_{side}",  (s * 0.115, -0.01, 0.11), (s * 0.115, 0.18, 0.04), f"Shin_{side}")

    for side, s in (("L", -1.0), ("R", 1.0)):
        sh_head = Vector((s * 0.06, 0.00, 1.41))
        sh_tail = Vector((s * 0.20, 0.00, 1.42))
        el_pos  = Vector((s * 0.37, -0.02, 1.18))
        wr_pos  = Vector((s * 0.50,  0.03, 0.97))
        hd_tip  = Vector((s * 0.56,  0.06, 0.89))
        make_bone(f"Shoulder_{side}", sh_head, sh_tail, "Chest")
        make_bone(f"UpperArm_{side}", sh_tail, el_pos, f"Shoulder_{side}")
        make_bone(f"Forearm_{side}",  el_pos,  wr_pos, f"UpperArm_{side}")
        make_bone(f"Hand_{side}",     wr_pos,  hd_tip, f"Forearm_{side}")

    bpy.ops.object.mode_set(mode="OBJECT")
    return arm_obj


def build_continuous_skier_mesh(arm_obj):
    """Sculpt an athletic, tailored-yet-relaxed technical Gore-Tex freeride skier with real outerwear
    structure: V-tapered broad shoulders, cinched waist with subtle creases, flared powder-skirt hem,
    dropped storm hood, detailed teal/black backcountry pack, baggy articulated snow pants,
    realistic helmet + frameless iridium goggles, and strong insulated jacket sleeves.
    """
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")
    part_layer = bm.verts.layers.int.new("PartID")
    I = Matrix.Identity(3)

    # 1. ATHLETIC V-TAPERED GORE-TEX FREERIDE JACKET (PartID 0 -> Hips/Spine/Chest/Neck)
    # Real jacket silhouette: slight flare at powder-skirt hem, cinched athletic waist, broad shoulders!
    jacket_rings = [
        ((0, -0.004, 0.875), 0.214, 0.156, I, C_JACKET_DARK, 0.10), # Dark reinforced storm-skirt hem draping cleanly over pants
        ((0, -0.002, 0.935), 0.204, 0.148, I, C_JACKET_MAIN, 0.12), # Hip drape
        ((0,  0.002, 1.015), 0.180, 0.130, I, C_JACKET_SHAD, 0.14), # Subtle waist cinch crease!
        ((0,  0.006, 1.110), 0.186, 0.136, I, C_JACKET_MAIN, 0.14), # Mid torso
        ((0,  0.010, 1.220), 0.210, 0.146, I, C_JACKET_MAIN, 0.16), # Expanding lats/ribcage
        ((0,  0.012, 1.335), 0.232, 0.150, I, C_JACKET_MAIN, 0.18), # Broad athletic upper chest
        ((0,  0.006, 1.420), 0.238, 0.138, I, C_JACKET_DARK, 0.18), # Charcoal Gore-Tex shoulder yoke
        ((0,  0.002, 1.475), 0.172, 0.114, I, C_JACKET_DARK, 0.14), # Trapezius slope
        ((0,  0.004, 1.525), 0.106, 0.106, I, C_JACKET_DARK, 0.06), # High insulated storm collar
        ((0,  0.008, 1.590), 0.100, 0.102, I, C_JACKET_DARK, 0.04), # Tall wind-collar base
    ]
    add_organic_tube(bm, jacket_rings, col, uv, part_layer, 0, segments=26,
                     cap_start=True, cap_end=True, cloth_fold=0.042, crease_z=0.35)

    # Front waterproof center storm-zipper & chest vents for crisp technical detail
    add_beveled_box(bm, (0, 0.142, 1.19), (0.022, 0.016, 0.56), (0.04, 0, 0), 0.005, C_JACKET_DARK, col, uv, part_layer, 0)
    for s in (-1.0, 1.0):
        add_beveled_box(bm, (s * 0.105, 0.132, 1.29), (0.012, 0.012, 0.14), (0, 0.14 * s, 0), 0.003, C_JACKET_DARK, col, uv, part_layer, 0)

    # Dark snow-pants seat/pelvis block tucked cleanly under the flared jacket hem
    pelvis_pants = [
        ((0, -0.006, 0.785), 0.194, 0.132, I, C_PANTS_DARK, 0.10),
        ((0, -0.004, 0.865), 0.204, 0.140, I, C_PANTS_DARK, 0.10),
        ((0, -0.002, 0.935), 0.194, 0.134, I, C_PANTS_DARK, 0.10),
    ]
    add_organic_tube(bm, pelvis_pants, col, uv, part_layer, 0, segments=20, cap_start=True, cap_end=True)

    # Dropped Gore-Tex storm hood resting naturally at back of neck (PartID 1 -> Chest)
    hood_rings = [
        ((0, -0.092, 1.44), 0.118, 0.048, Matrix.Rotation(0.24, 3, "X"), C_JACKET_MAIN, 0.0),
        ((0, -0.125, 1.50), 0.134, 0.058, Matrix.Rotation(0.10, 3, "X"), C_JACKET_MAIN, 0.0),
        ((0, -0.102, 1.56), 0.108, 0.046, Matrix.Rotation(-0.16, 3, "X"), C_JACKET_DARK, 0.0),
    ]
    add_organic_tube(bm, hood_rings, col, uv, part_layer, 1, segments=16, cap_start=True, cap_end=True, cloth_fold=0.05)

    # 2. HIGH-DETAIL FREERIDE BACKCOUNTRY PACK (PartID 1 -> Chest/Spine, clearly visible behind skier!)
    pack_rings = [
        ((0, -0.160, 1.01), 0.128, 0.058, I, C_PACK_DARK, 0.14),
        ((0, -0.195, 1.12), 0.150, 0.078, I, C_PACK_DARK, 0.16),
        ((0, -0.205, 1.26), 0.152, 0.084, I, C_PACK_TEAL, 0.16),  # Iconic teal Cordura pack body (Ref #5!)
        ((0, -0.186, 1.38), 0.134, 0.070, I, C_PACK_TEAL, 0.14),
        ((0, -0.155, 1.45), 0.098, 0.044, I, C_PACK_DARK, 0.10),  # Top lid cap
    ]
    add_organic_tube(bm, pack_rings, col, uv, part_layer, 1, segments=20, cap_start=True, cap_end=True, cloth_fold=0.025)
    # Molded back-panel pocket, diagonal ski-carry strap & red avalanche pull-loop!
    add_beveled_box(bm, (0, -0.268, 1.23), (0.160, 0.044, 0.25), (0, 0, 0), 0.016, C_PACK_DARK, col, uv, part_layer, 1)
    add_beveled_box(bm, (0, -0.292, 1.24), (0.020, 0.014, 0.19), (0, 0.28, 0), 0.004, C_ACCENT_RED, col, uv, part_layer, 1)
    add_beveled_box(bm, (0, -0.292, 1.35), (0.145, 0.016, 0.024), (0, 0, 0), 0.005, C_PACK_DARK, col, uv, part_layer, 1)
    add_beveled_box(bm, (0, -0.292, 1.12), (0.145, 0.016, 0.024), (0, 0, 0), 0.005, C_PACK_DARK, col, uv, part_layer, 1)
    # Contoured pack shoulder harness + waist hipbelt wrapping around jacket
    for s in (-1.0, 1.0):
        strap_rings = [
            ((s * 0.128, -0.145, 1.40), 0.026, 0.014, I, C_PACK_DARK, 0.0),
            ((s * 0.138,  0.010, 1.46), 0.026, 0.014, I, C_PACK_DARK, 0.0),
            ((s * 0.142,  0.148, 1.33), 0.025, 0.013, I, C_PACK_DARK, 0.0),
            ((s * 0.130,  0.136, 1.06), 0.022, 0.012, I, C_PACK_DARK, 0.0),
        ]
        add_organic_tube(bm, strap_rings, col, uv, part_layer, 1, segments=8, cap_start=True, cap_end=True)
    # Waist hipbelt wings hugging lower jacket
    hipbelt = [
        ((0, -0.002, 0.995), 0.189, 0.136, I, C_PACK_DARK, 0.12),
        ((0, -0.002, 1.032), 0.189, 0.136, I, C_PACK_DARK, 0.12),
    ]
    add_organic_tube(bm, hipbelt, col, uv, part_layer, 1, segments=22)

    # 3. HEAD: BALACLAVA + PROPORTIONAL FREERIDE HELMET + FRAMELESS IRIDIUM GOGGLES (PartID 2)
    neck_face = [
        ((0,  0.004, 1.50), 0.072, 0.076, I, C_BALACLAVA, 0.0),
        ((0,  0.008, 1.56), 0.078, 0.086, I, C_BALACLAVA, 0.0),
        ((0,  0.012, 1.63), 0.084, 0.095, I, C_BALACLAVA, 0.0),
        ((0,  0.008, 1.69), 0.086, 0.096, I, C_BALACLAVA, 0.0),
    ]
    add_organic_tube(bm, neck_face, col, uv, part_layer, 2, segments=18, cap_start=True, cap_end=True)

    helmet = [
        ((0, -0.016, 1.600), 0.104, 0.114, Matrix.Rotation(-0.10, 3, "X"), C_HELMET, 0.04),
        ((0, -0.008, 1.655), 0.118, 0.128, Matrix.Rotation(-0.04, 3, "X"), C_HELMET, 0.05),
        ((0,  0.000, 1.715), 0.118, 0.130, I, C_HELMET, 0.05),
        ((0, -0.004, 1.762), 0.094, 0.106, I, C_HELMET, 0.04),
        ((0, -0.006, 1.792), 0.052, 0.058, I, C_HELMET, 0.02),
    ]
    add_organic_tube(bm, helmet, col, uv, part_layer, 2, segments=24, cap_start=True, cap_end=True)

    # Wide elastic goggle strap around helmet + rear clip
    goggle_strap = [
        ((0, -0.004, 1.654), 0.122, 0.134, I, C_PACK_TEAL, 0.04),
        ((0, -0.004, 1.690), 0.122, 0.134, I, C_PACK_TEAL, 0.04),
    ]
    add_organic_tube(bm, goggle_strap, col, uv, part_layer, 2, segments=24)
    add_beveled_box(bm, (0, -0.132, 1.672), (0.028, 0.018, 0.044), (0, 0, 0), 0.004, C_ACCENT_RED, col, uv, part_layer, 2)

    # Curved reflective amber-iridium goggle lens on FRONT (+Y) of face!
    goggle_lens = [
        ((0, 0.114, 1.642), 0.084, 0.024, I, C_GOGGLE_LENS, 0.12),
        ((0, 0.122, 1.670), 0.090, 0.027, I, C_GOGGLE_LENS, 0.14),
        ((0, 0.114, 1.698), 0.082, 0.023, I, C_GOGGLE_LENS, 0.12),
    ]
    add_organic_tube(bm, goggle_lens, col, uv, part_layer, 2, segments=18, cap_start=True, cap_end=True)

    # 4. BAGGY ARTICULATED SNOW PANTS + 4-BUCKLE SKI BOOTS (PartID 3=L, 4=R)
    for side, s, pid in (("L", -1.0, 3), ("R", 1.0, 4)):
        hip_c  = Vector((s * 0.105, -0.005, 0.93))
        knee_c = Vector((s * 0.115,  0.016, 0.51))
        ank_c  = Vector((s * 0.115, -0.008, 0.13))
        leg_pts = [
            (hip_c + Vector((0, 0, 0.03)),      0.116, 0.118, C_PANTS_DARK),
            (hip_c.lerp(knee_c, 0.18),          0.114, 0.118, C_PANTS_DARK),
            (hip_c.lerp(knee_c, 0.50),          0.106, 0.112, C_PANTS_DARK),
            (hip_c.lerp(knee_c, 0.80),          0.100, 0.106, C_PANTS_DARK),
            (knee_c,                            0.104, 0.112, C_PANTS_KNEE),  # Articulated baggy knee!
            (knee_c.lerp(ank_c, 0.25),          0.098, 0.104, C_PANTS_DARK),
            (knee_c.lerp(ank_c, 0.62),          0.096, 0.102, C_PANTS_DARK),
            (knee_c.lerp(ank_c, 0.86),          0.104, 0.112, C_PANTS_KNEE),  # Flared boot cuff drape
            (ank_c + Vector((0, 0.015, -0.01)), 0.102, 0.110, C_PANTS_KNEE),
        ]
        leg_rings = [(p, rx, ry, I, c, 0.06) for p, rx, ry, c in leg_pts]
        add_organic_tube(bm, leg_rings, col, uv, part_layer, pid, segments=18,
                         cap_start=True, cap_end=True, cloth_fold=0.052, crease_z=0.40)

        bx = s * 0.115
        add_beveled_box(bm, (bx, 0.048, 0.056), (0.106, 0.312, 0.096), (0, 0, 0), 0.022, C_BOOT_SHELL, col, uv, part_layer, pid)
        add_beveled_box(bm, (bx, 0.048, 0.015), (0.112, 0.326, 0.028), (0, 0, 0), 0.006, C_PACK_DARK, col, uv, part_layer, pid)
        boot_cuff = [
            ((bx, -0.015, 0.075), 0.060, 0.070, I, C_BOOT_SHELL, 0.0),
            ((bx,  0.005, 0.165), 0.064, 0.074, I, C_BOOT_SHELL, 0.0),
            ((bx,  0.020, 0.220), 0.068, 0.076, I, C_BOOT_ACCENT, 0.0),
        ]
        add_organic_tube(bm, boot_cuff, col, uv, part_layer, pid, segments=14, cap_start=True, cap_end=True)
        for bz, by in ((0.088, 0.118), (0.145, 0.068)):
            add_beveled_box(bm, (bx, by, bz), (0.096, 0.024, 0.016), (0, 0, 0), 0.004, C_METAL, col, uv, part_layer, pid)

    # 5. STRONG INSULATED RAGLAN JACKET SLEEVES + DETAILED FIRST-PERSON FREERIDE GLOVES (PartID 5=L, 6=R)
    for side, s, pid in (("L", -1.0, 5), ("R", 1.0, 6)):
        p_sh = Vector((s * 0.155,  0.002, 1.390))
        p_ua = Vector((s * 0.275, -0.008, 1.292))
        p_el = Vector((s * 0.365, -0.018, 1.180))
        p_fa = Vector((s * 0.435,  0.005, 1.075))
        p_wr = Vector((s * 0.500,  0.030, 0.970))
        p_hd = Vector((s * 0.555,  0.055, 0.895))

        pts = [
            (p_sh, 0.106, 0.112, C_JACKET_DARK),
            (p_sh.lerp(p_ua, 0.55), 0.094, 0.098, C_JACKET_MAIN),
            (p_ua, 0.086, 0.088, C_JACKET_MAIN),
            (p_el, 0.082, 0.084, C_JACKET_SHAD),  # Elbow articulation fold
            (p_fa, 0.075, 0.077, C_JACKET_MAIN),
            (p_wr + (p_fa - p_wr).normalized() * 0.055, 0.071, 0.073, C_JACKET_DARK), # Gore-Tex gauntlet cuff
            (p_wr + (p_fa - p_wr).normalized() * 0.025, 0.064, 0.066, C_ACCENT_RED),  # Crisp wrist velcro strap accent!
            (p_wr, 0.059, 0.061, C_GLOVE),
            (p_wr.lerp(p_hd, 0.55), 0.055, 0.062, C_GLOVE),
            (p_hd, 0.039, 0.046, C_GLOVE),
        ]

        arm_rings = []
        for idx, (pt, rx, ry, cc) in enumerate(pts):
            if idx == 0:
                tangent = (pts[1][0] - pt).normalized()
            elif idx == len(pts) - 1:
                tangent = (pt - pts[idx - 1][0]).normalized()
            else:
                tangent = (pts[idx + 1][0] - pts[idx - 1][0]).normalized()
            rot = tangent.to_track_quat("Z", "Y").to_matrix()
            arm_rings.append((pt, rx, ry, rot, cc, 0.05))

        add_organic_tube(bm, arm_rings, col, uv, part_layer, pid, segments=16,
                         cap_start=True, cap_end=True, cloth_fold=0.048, crease_z=0.35)

        # Articulated freeride glove thumb curling naturally around pole grip for 1st-person close-up detail!
        thumb_a = p_wr.lerp(p_hd, 0.35) + Vector((-s * 0.032, 0.025, -0.010))
        thumb_b = thumb_a + Vector((-s * 0.028, 0.035, -0.028))
        t_rot = (thumb_b - thumb_a).normalized().to_track_quat("Z", "Y").to_matrix()
        add_organic_tube(bm, [
            (thumb_a, 0.018, 0.018, t_rot, C_GLOVE, 0.0),
            (thumb_b, 0.013, 0.014, t_rot, C_GLOVE, 0.0),
        ], col, uv, part_layer, pid, segments=10, cap_start=True, cap_end=True)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()

    # Split cleanly into TWO SkinnedMeshRenderers on the SAME 19-bone Armature:
    #  - Skier_HeadCollar (helmet, goggles, balaclava, dropped storm hood & high collar z > 1.43) -> ShadowsOnly in 1st-person!
    #  - Skier_Body       (continuous torso, sleeves, gloves, pack, snow pants & boots — ZERO severed limb caps!) -> VISIBLE in 1st-person!
    def build_sub_mesh(obj_name, is_head_collar: bool):
        bm_sub = bm.copy()
        pid_l = bm_sub.verts.layers.int["PartID"]
        def face_is_head_or_collar(f):
            # Head/helmet/goggles (pid==2), dropped storm hood (pid==1 & z > 1.41), or high jacket collar (pid==0 & z > 1.43)
            for v in f.verts:
                pid = v[pid_l]
                if pid == 2:
                    return True
                if pid == 1 and v.co.z > 1.41:
                    return True
                if pid == 0 and v.co.z > 1.43:
                    return True
            return False
        to_del = [f for f in bm_sub.faces if (face_is_head_or_collar(f) != is_head_collar)]
        bmesh.ops.delete(bm_sub, geom=to_del, context="FACES")
        orphan_verts = [v for v in bm_sub.verts if not v.link_faces]
        if orphan_verts:
            bmesh.ops.delete(bm_sub, geom=orphan_verts, context="VERTS")
        bm_sub.normal_update()

        mesh = bpy.data.meshes.new(obj_name)
        bm_sub.to_mesh(mesh)
        bm_sub.free()

        mat = make_preview_mat(f"{obj_name}_Mat")
        mesh.materials.append(mat)
        for poly in mesh.polygons:
            poly.use_smooth = True

        obj = bpy.data.objects.new(obj_name, mesh)
        bpy.context.collection.objects.link(obj)
        obj.parent = arm_obj

        bone_segs = {}
        for b in arm_obj.data.bones:
            obj.vertex_groups.new(name=b.name)
            bone_segs[b.name] = (b.head_local.copy(), b.tail_local.copy())

        def point_seg_dist(p: Vector, a: Vector, b: Vector) -> float:
            ab = b - a
            l2 = ab.length_squared
            if l2 < 1e-8:
                return (p - a).length
            t = max(0.0, min(1.0, (p - a).dot(ab) / l2))
            return (p - (a + ab * t)).length

        pid_attr = obj.data.attributes["PartID"].data
        for v in obj.data.vertices:
            p = v.co
            pid = pid_attr[v.index].value
            if pid == 2:
                candidates = ["Head", "Neck"] if p.z > 1.55 else ["Neck", "Chest", "Head"]
                sharpness = 26.0
            elif pid == 1:
                candidates = ["Chest", "Spine"]
                sharpness = 22.0
            elif pid == 5:
                candidates = ["Shoulder_L", "UpperArm_L", "Forearm_L", "Hand_L"]
                sharpness = 24.0
            elif pid == 6:
                candidates = ["Shoulder_R", "UpperArm_R", "Forearm_R", "Hand_R"]
                sharpness = 24.0
            elif pid == 3:
                candidates = ["Foot_L"] if p.z < 0.14 else (["Thigh_L", "Shin_L", "Foot_L", "Hips"] if p.z > 0.80 else ["Thigh_L", "Shin_L", "Foot_L"])
                sharpness = 24.0
            elif pid == 4:
                candidates = ["Foot_R"] if p.z < 0.14 else (["Thigh_R", "Shin_R", "Foot_R", "Hips"] if p.z > 0.80 else ["Thigh_R", "Shin_R", "Foot_R"])
                sharpness = 24.0
            else:
                candidates = ["Hips", "Spine", "Chest", "Neck"]
                sharpness = 20.0

            raw_w = []
            for bname in candidates:
                a, b = bone_segs[bname]
                d = point_seg_dist(p, a, b)
                w = math.exp(-sharpness * d * d * 2.4)
                raw_w.append((bname, w))

            raw_w.sort(key=lambda x: x[1], reverse=True)
            top = raw_w[:4]
            total = sum(w for _, w in top)
            if total < 1e-8:
                obj.vertex_groups[candidates[0]].add([v.index], 1.0, "REPLACE")
            else:
                for bname, w in top:
                    nw = w / total
                    if nw > 0.005:
                        obj.vertex_groups[bname].add([v.index], nw, "REPLACE")

        sub = obj.modifiers.new("Subsurf", "SUBSURF")
        sub.levels = 1
        sub.render_levels = 1
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=sub.name)

        mod = obj.modifiers.new("Armature", "ARMATURE")
        mod.object = arm_obj
        return obj

    body_obj = build_sub_mesh("Skier_Body", is_head_collar=False)
    head_obj = build_sub_mesh("Skier_HeadCollar", is_head_collar=True)
    bm.free()
    return body_obj, head_obj


def build_freeride_ski():
    """High-detail 1.84m freeride ski with outward-verified normals so vibrant orange topsheet
    faces cleanly UPWARD (+Z in Blender / +Y in Unity) and rocker tips point FORWARD (+Y -> +Z)!
    """
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")

    stations = [
        (-0.84, 0.022, 0.005, 0.052),
        (-0.79, 0.056, 0.007, 0.024),
        (-0.70, 0.064, 0.009, 0.006),
        (-0.48, 0.060, 0.012, 0.001),
        (-0.22, 0.054, 0.015, 0.003),
        ( 0.00, 0.052, 0.017, 0.005),
        ( 0.28, 0.056, 0.014, 0.003),
        ( 0.56, 0.066, 0.011, 0.004),
        ( 0.74, 0.070, 0.009, 0.024),
        ( 0.87, 0.064, 0.007, 0.068),
        ( 0.96, 0.040, 0.006, 0.120),
        ( 1.00, 0.015, 0.005, 0.155),
    ]

    rings = []
    for idx, (y, hw, th, rz) in enumerate(stations):
        v_coord = idx / (len(stations) - 1)
        pts = [
            (-hw,        y, rz),
            ( hw,        y, rz),
            ( hw * 0.96, y, rz + th * 0.48),
            ( hw * 0.84, y, rz + th),
            (-hw * 0.84, y, rz + th),
            (-hw * 0.96, y, rz + th * 0.48),
        ]
        rings.append(([bm.verts.new(p) for p in pts], v_coord))

    C_TOPSHEET = (1.0, 1.0, 1.0, 0.76)
    C_BASE = (0.04, 0.04, 0.05, 0.58)
    # Create ALL topsheet faces (s == 3, material_index = 0) FIRST so Unity's FBX importer
    # ALWAYS assigns the vibrant orange-chevron graphic topsheet to Submesh 0!
    for i in range(len(rings) - 1):
        r0, v0 = rings[i]
        r1, v1 = rings[i + 1]
        s, ns = 3, 4
        f = bm.faces.new((r0[ns], r0[s], r1[s], r1[ns]))
        f.material_index = 0
        for lp, uvc in zip(f.loops, [(0.0, v0), (1.0, v0), (1.0, v1), (0.0, v1)]):
            lp[col] = C_TOPSHEET
            lp[uv].uv = uvc

    # Then create base, sidewalls & steel edges (material_index = 1 -> Submesh 1!)
    for i in range(len(rings) - 1):
        r0, v0 = rings[i]
        r1, v1 = rings[i + 1]
        for s in (0, 1, 2, 4, 5):
            ns = (s + 1) % 6
            f = bm.faces.new((r0[ns], r0[s], r1[s], r1[ns]))
            f.material_index = 1
            c = C_BASE if s == 0 else (C_METAL if s in (1, 5) else C_ACCENT_RED)
            for lp in f.loops:
                lp[col] = c
                lp[uv].uv = (0.5, 0.5)

    for r_verts, rev in ((rings[0][0], False), (rings[-1][0], True)):
        f = bm.faces.new(tuple(reversed(r_verts)) if rev else tuple(r_verts))
        f.material_index = 1
        for lp in f.loops:
            lp[col] = C_ACCENT_RED
            lp[uv].uv = (0.5, 0.5)

    def add_binding_part(center, size, bevel, c):
        existing = set(bm.faces)
        add_beveled_box(bm, center, size, (0, 0, 0), bevel, c, col, uv)
        for f in set(bm.faces) - existing:
            f.material_index = 1

    add_binding_part((0, 0.02, 0.022), (0.068, 0.42, 0.012), 0.003, C_PACK_DARK)
    add_binding_part((0, 0.195, 0.042), (0.080, 0.090, 0.036), 0.008, C_BOOT_SHELL)
    add_binding_part((0, 0.185, 0.045), (0.094, 0.042, 0.018), 0.004, C_METAL)
    add_binding_part((0, -0.155, 0.056), (0.072, 0.114, 0.062), 0.010, C_PACK_DARK)
    add_binding_part((0, -0.175, 0.082), (0.058, 0.052, 0.020), 0.004, C_ACCENT_RED)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    mesh = bpy.data.meshes.new("Ski_Freeride")
    bm.to_mesh(mesh)
    bm.free()

    mat_top = make_topsheet_preview_mat()
    mat_bind = make_preview_mat("BindingMat")
    mesh.materials.append(mat_top)
    mesh.materials.append(mat_bind)
    for p in mesh.polygons:
        p.use_smooth = True
    obj = bpy.data.objects.new("Ski_Freeride", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def build_freeride_pole():
    """1.22m red/carbon freeride pole with ergonomic grip & wide powder basket."""
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")
    I = Matrix.Identity(3)

    pole = [
        ((0, 0,  0.075), 0.020, 0.022, I, C_PACK_DARK, 0.0),
        ((0, 0, -0.075), 0.016, 0.018, I, C_PACK_DARK, 0.0),
        ((0, 0, -0.095), 0.010, 0.010, I, C_ACCENT_RED, 0.0),
        ((0, 0, -0.620), 0.008, 0.008, I, C_ACCENT_RED, 0.0),
        ((0, 0, -1.040), 0.006, 0.006, I, C_PACK_DARK, 0.0),
        ((0, 0, -1.140), 0.003, 0.003, I, C_METAL, 0.0),
    ]
    add_organic_tube(bm, pole, col, uv, segments=10, cap_start=True, cap_end=True)
    basket = [
        ((0, 0, -1.015), 0.012, 0.012, I, C_PACK_DARK, 0.0),
        ((0, 0, -1.028), 0.054, 0.054, I, C_PACK_DARK, 0.0),
        ((0, 0, -1.040), 0.054, 0.054, I, C_PACK_DARK, 0.0),
        ((0, 0, -1.048), 0.010, 0.010, I, C_PACK_DARK, 0.0),
    ]
    add_organic_tube(bm, basket, col, uv, segments=14, cap_start=True, cap_end=True)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    mesh = bpy.data.meshes.new("Pole_Freeride")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(make_preview_mat("PoleMat"))
    for p in mesh.polygons:
        p.use_smooth = True
    obj = bpy.data.objects.new("Pole_Freeride", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def make_preview_mat(name):
    mat = bpy.data.materials.new(name)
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


def make_topsheet_preview_mat():
    mat = bpy.data.materials.new("SkiTopsheet")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(TEX_DIR / "SkiTopsheetAlbedo.png"), check_existing=True)
    bsdf.inputs["Roughness"].default_value = 0.24
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def export_fbx(objs, path: Path, include_armature=False):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    # Static meshes (bake_space_transform=True) need axis_forward="Z" so Blender +Y (ski shovel tip)
    # maps cleanly to Unity +Z (forward)! Armature meshes keep axis_forward="-Z" (rotated 180 in SkierView).
    bpy.ops.export_scene.fbx(
        filepath=str(path),
        use_selection=True,
        object_types={"ARMATURE", "MESH"} if include_armature else {"MESH"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z" if include_armature else "Z",
        axis_up="Y",
        bake_space_transform=not include_armature,
        use_mesh_modifiers=not include_armature,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        use_armature_deform_only=True,
        bake_anim=False,
        path_mode="AUTO",
        embed_textures=False,
    )
    print(f"Exported {path.name}")


def render_posed_qa(arm_obj, body_obj, ski_obj, pole_obj):
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="POSE")
    pb = arm_obj.pose.bones

    def rot(name, rx, ry, rz):
        b = pb[name]
        b.rotation_mode = "XYZ"
        b.rotation_euler = Euler((math.radians(rx), math.radians(ry), math.radians(rz)), "XYZ")

    pb["Hips"].location = Vector((0, -0.05, -0.14))
    rot("Hips", 8, 0, 0)
    rot("Spine", 10, 0, 0)
    rot("Chest", 12, 0, 0)
    rot("Head", -18, 0, 0)
    for side, s in (("L", -1.0), ("R", 1.0)):
        rot(f"Thigh_{side}", -38, 0, 0)
        rot(f"Shin_{side}",   56, 0, 0)
        rot(f"Foot_{side}",  -18, 0, 0)
        rot(f"UpperArm_{side}", -28, s * 18, s * 22)
        rot(f"Forearm_{side}",  -48, 0, -s * 12)

    bpy.ops.object.mode_set(mode="OBJECT")
    bpy.context.view_layer.update()

    for s in (-1.0, 1.0):
        sk = ski_obj.copy()
        sk.data = ski_obj.data
        sk.location = (s * 0.12, 0.0, 0.0)
        bpy.context.collection.objects.link(sk)
    ski_obj.hide_render = True
    pole_obj.hide_render = True

    scene = bpy.context.scene
    for eng in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE", "CYCLES"):
        try:
            scene.render.engine = eng
            break
        except TypeError:
            continue
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 820
    scene.render.filepath = str(PREVIEW_PATH)
    scene.render.image_settings.file_format = "PNG"

    world = bpy.data.worlds.new("SkierQA")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.32, 0.52, 0.82, 1.0)
        bg.inputs["Strength"].default_value = 0.85

    bpy.ops.mesh.primitive_plane_add(size=30, location=(0, 0, 0))
    sun_d = bpy.data.lights.new("Sun", type="SUN")
    sun_d.energy = 4.5
    sun_d.color = (1.0, 0.94, 0.84)
    sun = bpy.data.objects.new("Sun", sun_d)
    sun.rotation_euler = Euler((math.radians(66), math.radians(12), math.radians(-42)), "XYZ")
    bpy.context.collection.objects.link(sun)

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 45
    cam = bpy.data.objects.new("Cam", cam_d)
    cam.location = (-1.95, -2.95, 1.38)
    cam.rotation_euler = (Vector((0, 0.05, 0.88)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    bpy.ops.render.render(write_still=True)
    print(f"Saved skinned skier QA preview to {PREVIEW_PATH}")


def main():
    generate_ski_topsheet_texture()
    clear_scene()
    arm = build_armature()
    body, head = build_continuous_skier_mesh(arm)
    ski = build_freeride_ski()
    pole = build_freeride_pole()

    export_fbx([arm, body, head], OUT_DIR / "Skier_Rigged.fbx", include_armature=True)
    export_fbx([ski], OUT_DIR / "Ski_Freeride.fbx", include_armature=False)
    export_fbx([pole], OUT_DIR / "Pole_Freeride.fbx", include_armature=False)

    render_posed_qa(arm, body, ski, pole)


if __name__ == "__main__":
    main()
