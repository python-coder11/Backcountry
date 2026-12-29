#!/usr/bin/env python3
"""Build Backcountry's skinned skier and equipment in Blender 5.3.
Blender +Y faces the downhill line. Leave the armature unbaked for SkierView.
"""
import math
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector
from mathutils.bvhtree import BVHTree

ROOT = Path(__file__).resolve().parents[1]
OUT_DIR = ROOT / "Assets/Backcountry/Art/Models/Skier"
TEX_DIR = ROOT / "Assets/Backcountry/Art/Textures"
PREVIEW_PATH = ROOT / "Captures/blender_skinned_skier_qa.png"
OUT_DIR.mkdir(parents=True, exist_ok=True)
TEX_DIR.mkdir(parents=True, exist_ok=True)
PREVIEW_PATH.parent.mkdir(parents=True, exist_ok=True)


def generate_ski_topsheet_texture():
    """Alpine contour print, layered ridges and a small split summit mark."""
    w, h = 256, 2048
    y, x = np.mgrid[0:1:h*1j, -0.5:0.5:w*1j]
    rgba = np.ones((h, w, 4), dtype=np.float32)
    rgb = rgba[:, :, :3]
    ink, ice, ember = (0.055, 0.105, 0.16), (0.87, 0.94, 0.89), (0.98, 0.29, 0.08)
    rgb[:] = ink
    rgb[y > 0.70] = (0.13, 0.35, 0.42)
    rgb[y > 0.78] = (0.38, 0.65, 0.68)
    rgb[y > 0.835] = ice
    rgb[y > 0.906] = ember
    for i, (base, color) in enumerate([(0.85, ice), (0.826, (0.38, 0.65, 0.68)),
                                        (0.80, (0.13, 0.35, 0.42)), (0.761, ink)]):
        ridge = base + 0.023*np.cos(x*6 + 4*i) + 0.009*np.sin(x*17 + i) + 0.004*np.cos(x*49)
        rgb[(y > 0.67) & (y < ridge)] = color
    contours = np.sin(x*4.7 + y*65) + np.cos(92*y) + 0.45*np.sin(x*9 - y*32)
    rgb[(contours*4 % 1 < 0.12) & (y < 0.90)] += 0.12
    rgb[y < 0.095] = ember
    rgb[(y > 0.1) & (y < 0.106)] = ice
    for base in (0.935, 0.139):
        peak = y - base + abs(x)*0.092
        rgb[(peak > 0) & (peak < 0.010) & (abs(x) < 0.255)] = ice
    rgb[y > 0.985] = ink
    rgb[np.abs(x) > 0.475] = ink
    rng = np.random.default_rng(38)
    rgb += rng.normal(0, 0.021, (h, w, 1))
    # Fine longitudinal scuffs in the lacquer, concentrated near the sidewalls.
    for _ in range(80):
        u = rng.choice([-1, 1]) * rng.uniform(0.20, 0.49)
        v = rng.uniform(0, 1)
        mask = (abs(x-u+(y-v)*rng.uniform(-0.9, 0.9)) < 0.002) & (abs(y-v) < rng.uniform(.004, .032))
        rgb[mask] = rgb[mask]*0.72 + np.array(ice)*0.28
    rgb[rng.random((h, w)) < (0.08 * (abs(x)*2)**12)] = ice
    np.clip(rgb, 0, 1, out=rgb)

    img = bpy.data.images.new("SkiTopsheetGen", width=w, height=h, alpha=False)
    img.pixels.foreach_set(rgba.ravel())
    path = TEX_DIR / "SkiTopsheetAlbedo.png"
    img.filepath_raw = str(path)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print(f"Wrote {path.name}")


def generate_shell_map():
    """Linear RG tangent relief, B fabric shade and A snow flecks on the outerwear UVs."""
    size = 1024
    y, x = np.mgrid[0:size, 0:size].astype(np.float32)/size
    rng = np.random.default_rng(86)
    height = np.zeros_like(x)
    shade = np.ones_like(x)
    # Short, oblique creases gather around the elbows, knees and closures.
    for _ in range(105):
        u = rng.uniform()
        v = rng.choice([0.24,0.49,0.77,0.91])+rng.normal(0,0.062)
        span = rng.uniform(0.035,0.145)
        width = rng.uniform(0.002,0.012)
        dx = (x-u+0.5)%1-0.5
        dy = y-v+dx*rng.uniform(-0.6,0.6)+dx*dx*rng.uniform(-1.9,1.9)
        valley = np.exp(-((dx/span)**2+(dy/width)**2))
        height -= valley*width*0.6
        shade -= valley*0.17

    # Ripstop grid with taped seams and twin rows of topstitching.
    # Shallow ripples between the broad folds break up uniform highlights.
    for scale in (19, 35, 63):
        bias = np.sin(math.tau*x*3 + 9*y) + 0.6*np.sin(math.tau*x*7 - 27*y)
        ripple = np.sin(math.tau*scale*y + bias*scale*0.21)
        height += (0.018/scale)*ripple*(0.65 + 0.35*np.sin(math.tau*scale*x))
    shade -= 0.065*((x*80%1 < 0.1) | (y*96%1 < 0.1))
    for d, along in [((x+0.11)%0.5-0.25,y), (y-0.859,x), (y-0.165,x)]:
        tape = np.abs(d)<0.011
        stitch = (np.abs(np.abs(d)-0.007)<0.0013) & (along*95%1 < 0.67)
        height += tape*0.0009 + stitch*0.0007
        shade -= tape*0.23
        shade += stitch*0.36
    dy, dx = np.gradient(height*size)
    snow = rng.random(x.shape) > 0.993
    snow = snow & (np.sin(45*x+20*y)+np.cos(62*y)>0.34)
    flakes = snow*0.75 + (np.roll(snow,1,axis=0).astype(float)+np.roll(snow,1,axis=1))*0.38
    rgba = np.stack((0.5-dx*0.5,0.5-dy*0.5,shade*0.73,flakes),axis=-1).astype(np.float32)
    img = bpy.data.images.new("ShellDetail",width=size,height=size,alpha=True)
    img.colorspace_settings.name = 'Non-Color'
    img.alpha_mode = 'CHANNEL_PACKED'
    img.pixels.foreach_set(np.clip(rgba,0,1).ravel())
    img.filepath_raw = str(TEX_DIR / "ShellDetail.png")
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


# Vertex RGB encodes colour. Alpha sets smoothness and selects material detail in EquipmentPBR.
C_JACKET_MAIN = (0.82, 0.105, 0.035, 0.22)
C_JACKET_SHAD = (0.42, 0.055, 0.025, 0.20)   # Darker storm-flap / seam panels
C_JACKET_DARK = (0.055, 0.102, 0.14, 0.22)   # Matte charcoal reinforced shoulders, collar & cuffs
C_PANTS_DARK  = (0.105, 0.151, 0.175, 0.22)   # Deep graphite-charcoal insulated snow pants
C_PANTS_KNEE  = (0.07, 0.115, 0.155, 0.25)   # Articulated reinforced knee & scuff cuffs
C_PACK_TEAL   = (0.09, 0.42, 0.44, 0.30)
C_PACK_DARK   = (0.05, 0.06, 0.08, 0.26)   # Matte black pack panels, lid & harness straps
C_ACCENT_RED  = (0.90, 0.26, 0.06, 0.44)   # Avalanche pull-tab / pack accent strap
C_HELMET      = (0.81, 0.84, 0.78, 0.44)
C_GOGGLE_LENS = (0.92, 0.48, 0.09, 0.94)   # Reflective curved amber-gold iridium goggle lens
C_BALACLAVA   = (0.05, 0.06, 0.07, 0.16)   # Matte merino balaclava
C_GLOVE       = (0.07, 0.08, 0.09, 0.36)   # Black leather freeride gloves
C_BOOT_SHELL  = (0.11, 0.13, 0.17, 0.56)   # Molded alpine touring boot shell
C_BOOT_ACCENT = (0.86, 0.30, 0.06, 0.54)   # Boot power strap
C_LEATHER = (0.56, 0.275, 0.098, 0.38)
C_PALM = (0.33, 0.136, 0.057, 0.32)
C_STITCH = (0.91, 0.67, 0.39, 0.33)
C_WEBBING = (0.14, 0.16, 0.17, 0.24)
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
    """Build garments in bind pose and weight them to the shared skeleton."""
    bm = bmesh.new()
    col = bm.loops.layers.color.new("Color")
    uv = bm.loops.layers.uv.new("UVMap")
    part_layer = bm.verts.layers.int.new("PartID")
    I = Matrix.Identity(3)

    def box(center, size, color, part, bevel=0.003, rot=(0, 0, 0)):
        add_beveled_box(bm, center, size, rot, bevel, color, col, uv, part_layer, part)

    def loft(rings, part, segments=24, fold=0):
        return add_organic_tube(bm, rings, col, uv, part_layer, part, segments,
                                cap_start=True, cap_end=True, cloth_fold=fold, crease_z=0.2)

    def cord(points, radius, color, part, width=1):
        pts = list(map(Vector, points))
        rings = []
        for i, p in enumerate(pts):
            t = pts[min(i + 1, len(pts)-1)] - pts[max(0, i-1)]
            rings.append((p, radius*width, radius, t.to_track_quat("Z", "Y").to_matrix(), color, 0))
        loft(rings, part, 8)

    def garment(rows, part, segments, depth):
        # Sew the folds into the pattern. Pair a compressed valley with a ridge on the bias.
        rings = [(Vector(p), w, h, rot, color, 0.02) for p, w, h, rot, color, _ in rows]
        surface = loft(rings, part, segments)
        for i, ((p, w, h, rot, color, bunch), ring) in enumerate(zip(rows, surface)):
            for j, (v, *_) in enumerate(ring):
                a = math.tau*j/segments
                skew = math.sin(2*a+i*0.61) + 0.48*math.cos(3*a-i*0.55)
                r = 1 + depth*(0.46*math.sin(5*a+0.5*i) + 0.27*math.cos(8*a-i*0.32)
                               + bunch*(0.63*math.cos(3*a+i) + 0.4*math.sin(i*2.2)))
                v.co = Vector(p) + rot @ Vector((math.cos(a)*w*r, math.sin(a)*h*r,
                                                  0.012*skew*bunch))
        return surface

    def seam(surface, indices, column, part, radius=0.003, color=C_PACK_DARK):
        cord([surface[k][column][0].co.copy() for k in indices], radius, color, part)

    # Long storm shell. The skirt flares over the seat and bunches above the pack belt.
    shell = garment([((0, y, z), w, d, I, c, fold) for z, y, w, d, c, fold in [
        (0.823,-0.012,0.208,0.158,C_JACKET_SHAD,0.6),
        (0.831,-0.012,0.222,0.164,C_JACKET_SHAD,0.6),
        (0.838,-0.012,0.222,0.164,C_JACKET_MAIN,0.6),
        (0.896,-0.009,0.219,0.161,C_JACKET_MAIN,1),
        (0.943,-0.006,0.220,0.155,C_JACKET_MAIN,1),
        (0.967,-0.005,0.202,0.142,C_JACKET_SHAD,0.6),
        (0.993, 0.004,0.187,0.138,C_JACKET_MAIN,0.1),
        (1.032, 0.004,0.182,0.134,C_JACKET_MAIN,0.2),
        (1.049, 0.004,0.211,0.151,C_JACKET_MAIN,0.8),
        (1.076, 0.007,0.209,0.158,C_JACKET_MAIN,1),
        (1.095, 0.008,0.190,0.132,C_JACKET_SHAD,1),
        (1.117, 0.010,0.203,0.146,C_JACKET_MAIN,1),
        (1.196, 0.010,0.207,0.148,C_JACKET_MAIN,0.8),
        (1.282, 0.009,0.219,0.149,C_JACKET_MAIN,0.5),
        (1.332, 0.010,0.226,0.149,C_JACKET_MAIN,0.6),
        (1.356, 0.010,0.226,0.147,C_JACKET_MAIN,0.6),
        (1.361, 0.010,0.226,0.147,C_JACKET_DARK,0.6),
        (1.422, 0.005,0.225,0.132,C_JACKET_DARK,0.3),
        (1.476, 0.002,0.163,0.113,C_JACKET_DARK,0.4),
        (1.495, 0.006,0.109,0.110,C_JACKET_DARK,0.2),
    ]], 0, 40, 0.077)
    # Shorter front hem clears the thighs in deep flexion.
    for i,ring in enumerate(shell[:5]):
        for v,*_ in ring:
            v.co.z += max(0, v.co.y)*0.68*(1-i/5)
    seam(shell, range(1,19), 10, 0, 0.005)
    for side in (-1,1):
        seam(shell, range(11,16), 10+side*3, 0, 0.005)
        seam(shell, range(2,6), 10+side*6, 0, 0.004)
        box((side*0.093,0.142,1.326),(0.009,0.009,0.04), C_METAL, 0)
    loft([((0,-0.014,z), w,d,I,C_PANTS_DARK,0) for z,w,d in [
        (0.756,0.119,0.079),(0.797,0.187,0.129),(0.862,0.202,0.146),(0.933,0.18,0.13)]],0)
    # Accordion collar with a contrasting rolled hood.
    loft([((0,0.013,z),w,d,I,c,0) for z,w,d,c in [
        (1.435,0.15,0.128,C_JACKET_DARK),(1.50,0.122,0.121,C_JACKET_MAIN),
        (1.537,0.137,0.135,C_JACKET_MAIN),(1.559,0.124,0.135,C_JACKET_SHAD),
        (1.59,0.123,0.131,C_JACKET_MAIN),(1.594,0.117,0.125,C_PACK_DARK)]],1,32,0.055)
    loft([((0,y,z),w,d,Matrix.Rotation(a,3,"X"),c,0) for y,z,w,d,a,c in [
        (-0.114,1.359,0.102,0.066,0.46,C_JACKET_SHAD),
        (-0.140,1.424,0.161,0.071,0.45,C_JACKET_MAIN),
        (-0.119,1.454,0.160,0.062,0.39,C_JACKET_SHAD),
        (-0.112,1.472,0.183,0.079,0.37,C_JACKET_MAIN),
        (-0.094,1.515,0.162,0.074,0.34,C_JACKET_MAIN),
        (-0.082,1.525,0.142,0.067,0.32,C_JACKET_DARK)]],1,32,0.10)

    # Compressed touring pack, shovel pocket, twin compression loops and webbing.
    pack = garment([((0,y,z),w,d,I,c,0.45) for z,y,w,d,c in [
        (0.985,-0.178,0.092,0.052,C_PACK_DARK),(1.021,-0.196,0.148,0.085,C_PACK_DARK),
        (1.083,-0.203,0.157,0.095,C_PACK_DARK),(1.092,-0.203,0.157,0.095,C_PACK_TEAL),
        (1.231,-0.202,0.149,0.093,C_PACK_TEAL),(1.323,-0.194,0.144,0.081,C_PACK_TEAL),
        (1.373,-0.172,0.140,0.084,C_PACK_TEAL),(1.393,-0.161,0.132,0.076,C_PACK_DARK),
        (1.409,-0.156,0.131,0.076,C_PACK_TEAL),(1.447,-0.147,0.089,0.048,C_PACK_TEAL)]],1,32,0.05)
    loft([((0,y,z),w,d,I,c,0) for z,y,w,d,c in [
        (1.038,-0.254,0.085,0.032,C_PACK_DARK),(1.089,-0.27,0.114,0.047,C_JACKET_DARK),
        (1.236,-0.269,0.106,0.053,C_JACKET_DARK),(1.304,-0.25,0.091,0.047,C_JACKET_DARK),
        (1.333,-0.231,0.065,0.03,C_PACK_DARK)]],1,24,0.04)
    for side in (-1,1):
        seam(pack,range(1,9),24+side*5,1,0.005)
        cord([(side*0.11,-0.158,1.378),(side*0.135,-0.066,1.482),(side*0.133,0.035,1.489),
              (side*0.138,0.156,1.38),(side*0.122,0.162,1.24),(side*0.153,0.115,1.092),
              (side*0.175,0.055,1.019)],0.018,C_PACK_DARK,1,1.6)
        for z in (1.123,1.278):
            cord([(side*0.144,-0.162,z),(side*0.159,-0.21,z),(side*0.127,-0.276,z),
                  (side*0.079,-0.306,z),(side*0.046,-0.309,z)],0.006,C_PACK_DARK,1,2)
            box((side*0.077,-0.304,z),(0.036,0.021,0.029),C_WEBBING,1,0.004)
            box((side*0.077,-0.315,z),(0.014,0.004,0.018),C_METAL,1,0.001)
        box((side*0.028,-0.324,1.227),(0.013,0.008,0.076),C_HELMET,1,0.002,(0,side*0.64,0))
    cord([(0,-0.322,1.162),(0,-0.326,1.096),(0.024,-0.322,1.087),(0.02,-0.314,1.16)],0.006,C_ACCENT_RED,1)
    loft([((0,0,z),0.198,0.149,I,C_PACK_DARK,0) for z in (0.979,0.985,1.023,1.029)],0)
    box((0,0.151,1.005),(0.071,0.02,0.044),C_WEBBING,0)
    box((0,0.163,1.005),(0.031,0.008,0.028),C_METAL,0)

    # Sternum strap and buckle over the two shoulder straps.
    cord([(-0.135,0.145,1.302),(-0.07,0.163,1.298),(0,0.171,1.298),
          (0.07,0.163,1.298),(0.135,0.145,1.302)],0.008,C_PACK_DARK,1,1.55)
    box((0.033,0.176,1.298),(0.051,0.014,0.034),C_WEBBING,1)
    box((0.043,0.185,1.298),(0.012,0.005,0.023),C_ACCENT_RED,1,0.001)

    # Helmet shell, low rim, ear pads, vents, woven strap and keeper.
    loft([((0,y,z),w,d,I,C_BALACLAVA,0) for z,y,w,d in [
        (1.495,0.003,0.068,0.074),(1.565,0.019,0.081,0.082),
        (1.615,0.022,0.091,0.104),(1.682,0.012,0.091,0.10)]],2)
    loft([((0,y,z),w,d,Matrix.Rotation(a,3,'X'),c,0) for z,y,w,d,a,c in [
        (1.632,-0.014,0.101,0.123,0.49,C_PACK_DARK),
        (1.645,-0.008,0.115,0.142,0.48,C_PACK_DARK),
        (1.651,-0.008,0.118,0.147,0.48,C_HELMET),
        (1.671,-0.007,0.122,0.147,0.40,C_HELMET),
        (1.719,-0.009,0.120,0.131,0.19,C_HELMET),
        (1.762,-0.013,0.102,0.115,0.10,C_HELMET),
        (1.795,-0.017,0.067,0.079,0.04,C_HELMET),
        (1.804,-0.021,0.034,0.039,0,C_HELMET)]],2,40)
    for side in (-1,1):
        for z in (1.669,1.682):
            box((side*0.124,-0.013,z),(0.008,0.045,0.005),C_WEBBING,2,0.002)
        box((side*0.098,-0.006,1.609),(0.039,0.102,0.119),C_PACK_DARK,2,0.018)
        for x,z in [(0.034,1.799),(0.064,1.785)]:
            box((side*x,-0.024,z),(0.012,0.073,0.010),C_GLOVE,2,0.004,(0,side*0.52,0))
        for j in range(3):
            box((side*(0.108-j*0.004),-0.058-j*0.011,1.717),
                (0.011,0.007,0.031),C_PACK_DARK,2,0.003,(0.47,side*0.34,0))
    loft([((0,-0.01,z),0.124,0.148,I,c,0) for z,c in [
        (1.635,C_PACK_DARK),(1.638,C_PACK_DARK),(1.641,C_PACK_TEAL),(1.644,C_PACK_TEAL),
        (1.646,C_PACK_DARK),(1.670,C_PACK_DARK),(1.672,C_HELMET),(1.675,C_PACK_DARK)]],2,40)
    for side in (-1,1):
        # Rear exhaust slots follow the helmet curve just above the strap.
        for i in range(3):
            x = side*(0.025+0.015*i)
            box((x,-0.144+0.005*i,1.706),(0.008,0.014,0.025),
                C_PACK_DARK,2,0.003,(-0.48,0,side*0.33))
        box((side*0.095,-0.106,1.652),(0.009,0.035,0.038),
            C_WEBBING,2,0.004,(0,0,-side*0.60))
    box((0,-0.157,1.652),(0.027,0.015,0.059),C_GLOVE,2,0.005)
    box((0,-0.166,1.638),(0.018,0.005,0.009),C_ACCENT_RED,2,0.002)
    # Cylindrical mirrored shield with a raised nose bridge.
    for rim in (True,False):
        rings=[]
        for j in range(-12,13):
            a=j/12
            arc=a*1.28
            radius=0.136 if rim else 0.142
            nose=0.012*math.exp(-a*a*48)
            z=1.656+nose+0.008*abs(a)
            half_height=(0.055 if rim else 0.048)-nose-0.021*a**6
            rings.append(((radius*math.sin(arc),0.017+radius*math.cos(arc),z),0.011,half_height,
                          Euler((math.pi/2,0,math.pi/2-arc)).to_matrix(),
                          C_PACK_DARK if rim else C_GOGGLE_LENS,0))
        loft(rings,2,16)

    # Pre-curved trousers, knee darts, outer thigh pockets and reinforced gaiters.
    for side, s, pid in (("L",-1,3),("R",1,4)):
        bx = s*0.115
        leg = garment([((bx,y,z),w,d,I,c,b) for z,y,w,d,c,b in [
            (0.93,0,0.098,0.105,C_PANTS_DARK,0.2),(0.843,0,0.115,0.123,C_PANTS_DARK,0.5),
            (0.764,0,0.111,0.119,C_PANTS_DARK,0.5),(0.689,0.009,0.106,0.113,C_PANTS_DARK,0.7),
            (0.654,0.008,0.102,0.103,C_PANTS_DARK,1),(0.62,0.009,0.11,0.112,C_PANTS_DARK,0.9),
            (0.601,0.01,0.093,0.099,C_PANTS_KNEE,0.8),(0.57,0.016,0.099,0.111,C_PANTS_KNEE,0.6),
            (0.519,0.023,0.102,0.116,C_PANTS_KNEE,0.6),(0.471,0.018,0.095,0.102,C_PANTS_KNEE,0.8),
            (0.448,0.014,0.091,0.092,C_PANTS_KNEE,1),(0.423,0.008,0.098,0.105,C_PANTS_DARK,1),
            (0.38,0.0,0.091,0.092,C_PANTS_DARK,0.7),(0.325,0.0,0.098,0.10,C_PANTS_DARK,1),
            (0.289,0.004,0.096,0.095,C_PANTS_DARK,1),(0.268,0.006,0.083,0.089,C_PANTS_DARK,1),
            (0.245,0.003,0.106,0.103,C_PANTS_DARK,1),(0.214,0.003,0.095,0.097,C_PANTS_KNEE,0.9),
            (0.187,0.003,0.101,0.101,C_PANTS_KNEE,0.6),(0.179,0.003,0.10,0.098,C_PACK_DARK,0.6)]],pid,32,0.095)
        seam(leg,range(2,19),8-6*s,pid,0.003)
        seam(leg,range(6,11),8+4*s,pid,0.0025,C_WEBBING)
        box((bx+s*0.082,0.056,0.726),(0.039,0.122,0.164),C_PANTS_KNEE,pid,0.017,(0,0,s*0.52))
        box((bx+s*0.091,0.067,0.778),(0.018,0.118,0.012),C_PACK_DARK,pid,0.004,(0,0,s*0.52))
        box((bx+s*0.062,0.114,0.76),(0.009,0.011,0.039),C_ACCENT_RED,pid)
        boot = pid+6
        box((bx,0.048,0.014),(0.112,0.326,0.028),C_PACK_DARK,boot,0.008)
        loft([((bx,y,z),w,h,Matrix.Rotation(-math.pi/2,3,"X"),c,0)
              for y,z,w,h,c in [(-0.104,0.053,0.042,0.036,C_PACK_DARK),
                               (-0.079,0.06,0.056,0.056,C_BOOT_SHELL),
                               (0.043,0.062,0.061,0.061,C_HELMET),
                               (0.145,0.056,0.060,0.045,C_HELMET),
                               (0.191,0.05,0.053,0.033,C_BOOT_SHELL),
                               (0.207,0.05,0.041,0.021,C_PACK_DARK)]],boot,20)
        loft([((bx,y,z),w,d,I,c,0) for z,y,w,d,c in [
            (0.034,0.023,0.066,0.125,C_BOOT_SHELL),(0.078,0.009,0.069,0.115,C_BOOT_SHELL),
            (0.116,-0.002,0.064,0.091,C_BOOT_SHELL),(0.149,0.001,0.072,0.078,C_HELMET),
            (0.213,0.022,0.068,0.073,C_BOOT_ACCENT)]],boot)
        for z,y in [(0.096,0.147),(0.104,0.104),(0.144,0.078),(0.176,0.086)]:
            box((bx,y,z),(0.098,0.017,0.018),C_PACK_DARK,boot)
            box((bx+s*0.036,y+0.005,z),(0.045,0.019,0.012),C_METAL,boot)
        box((bx,-0.087,0.122),(0.046,0.022,0.122),C_GLOVE,boot,0.007,(-0.14,0,0))
        box((bx,-0.101,0.132),(0.028,0.012,0.052),C_METAL,boot,0.004,(-0.14,0,0))
        box((bx+s*0.065,-0.005,0.106),(0.017,0.034,0.034),C_ACCENT_RED,boot,0.008)

    # Sleeve grading follows the two arm bones. Stack folds at the elbow and over the wrist closure.
    for side, s, pid in (("L",-1,5),("R",1,6)):
        shoulder, elbow, wrist = [arm_obj.data.bones[name+"_"+side].head_local.copy()
                                  for name in ("UpperArm","Forearm","Hand")]
        def sleeve_frame(t):
            blend = min(1,max(0,(t-0.35)/0.3))
            tangent = (elbow-shoulder).lerp(wrist-elbow,blend)
            center = shoulder.lerp(elbow,t*2) if t<0.5 else elbow.lerp(wrist,2*t-1)
            return center, tangent.to_track_quat("Z","Y").to_matrix()
        rows=[]
        for t,w,c,b in [
            (-0.14,0.053,C_JACKET_DARK,0),(-0.075,0.089,C_JACKET_DARK,0.2),
            (0.028,0.102,C_JACKET_DARK,0.35),(0.13,0.096,C_JACKET_DARK,0.45),
            (0.145,0.095,C_JACKET_MAIN,0.45),(0.21,0.086,C_JACKET_MAIN,0.55),
            (0.295,0.084,C_JACKET_MAIN,0.85),(0.345,0.091,C_JACKET_MAIN,0.9),
            (0.38,0.077,C_JACKET_SHAD,1),(0.417,0.089,C_JACKET_MAIN,1),
            (0.46,0.076,C_JACKET_MAIN,0.9),(0.49,0.081,C_JACKET_SHAD,1),
            (0.52,0.087,C_JACKET_MAIN,1),(0.56,0.073,C_JACKET_MAIN,0.99),
            (0.595,0.082,C_JACKET_MAIN,1),(0.65,0.079,C_JACKET_MAIN,0.8),
            (0.71,0.073,C_JACKET_MAIN,0.7),(0.76,0.078,C_JACKET_MAIN,0.95),
            (0.795,0.061,C_JACKET_SHAD,0.78),(0.82,0.073,C_JACKET_MAIN,0.87),
            (0.85,0.071,C_JACKET_MAIN,0.6),(0.866,0.063,C_JACKET_DARK,0.4),
            (0.908,0.058,C_JACKET_DARK,0.15),(0.943,0.052,C_PACK_DARK,0.1),
            (0.986,0.047,C_GLOVE,0)]:
            p,rot=sleeve_frame(t)
            rows.append((p,w,w*1.04,rot,c,b))
        sleeve=garment(rows,pid,32,0.15)
        seam(sleeve,range(1,22),4,pid,0.0024,C_JACKET_SHAD)
        if side == "L":
            # Bonded pass pocket on the left sleeve. Fit the zipper to the folds before skinning.
            seam(sleeve,range(13,20),19,pid,0.005,C_PACK_DARK)
            edge = [sleeve[j][19][0].co.copy() for j in range(13,20)]
            outward = (edge[1] - sleeve[14][3][0].co).normalized()
            cord([p+outward*0.004 for p in edge],0.0014,C_WEBBING,pid)
            slider = edge[1]+outward*0.006
            direction = (edge[2]-edge[1]).normalized()
            across = direction.cross(outward).normalized()
            cord([slider-direction*0.009,slider+direction*0.01],0.006,C_METAL,pid)
            pull = slider + direction*0.044 + outward*0.006
            cord([slider, pull-across*0.008, pull+across*0.008, slider],0.0025,C_PACK_DARK,pid)
            cord([pull-across*0.008,pull+across*0.008],0.004,C_PACK_TEAL,pid)
        else:
            seam(sleeve,range(4,9),16,pid,0.004)
        # Bound cuff edge and a rubber pull tab on the wrist closure.
        for idx in (20,21):
            seam_points = [v.co.copy() for v,*_ in sleeve[idx]]
            cord(seam_points+seam_points[:2],0.0025,C_JACKET_SHAD,pid)
        # Gusseted gauntlet and adjustable cinch.
        cuff=[]
        for t,r,c in [(0.849,0.068,C_GLOVE),(0.853,0.073,C_WEBBING),(0.864,0.072,C_GLOVE),
                      (0.90,0.063,C_GLOVE),(0.905,0.063,C_WEBBING),(0.934,0.061,C_WEBBING),
                      (0.94,0.059,C_GLOVE),(0.986,0.053,C_GLOVE),(1.025,0.041,C_GLOVE)]:
            p,rot=sleeve_frame(t)
            cuff.append((p,r,r,rot,c,0))
        tab = loft(cuff,pid,32,0.022)
        # Sew a double welt into the cuff and inset a small woven pull tab.
        for j in (4,5):
            edge = [v.co.copy() for v,*_ in tab[j]]
            cord(edge+edge[:2],0.0016,C_PACK_DARK,pid)
        top = 3 if s > 0 else 19
        for k in range(top-3,top+4):
            a,b = [tab[j][k][0].co.copy() for j in (4,5)]
            cord([a,b],0.003,C_GLOVE,pid)
        for k in (top-1,top,top+1):
            a,b = [tab[j][k][0].co.copy() for j in (4,5)]
            offset = (a-sleeve_frame(0.905)[0]).normalized()*0.003
            cord([a+offset,b+offset],0.0016,C_ACCENT_RED,pid)

        # Rigid glove in pole space. The leather fingers curl around a 34 mm grip.
        hand=pid+2
        grip=wrist+Vector((0,0.065,0.055))
        def local(x,y,z):
            return grip+Vector((s*x,y,z))
        palm=[]
        for y,x,z,w,h,c in [(-0.097,0,-0.071,0.03,0.043,C_GLOVE),
                             (-0.073,0,-0.057,0.045,0.056,C_GLOVE),
                             (-0.058,0.003,-0.043,0.046,0.059,C_GLOVE),
                             (-0.053,0.004,-0.037,0.045,0.059,C_LEATHER),
                             (-0.034,0.012,-0.020,0.042,0.063,C_LEATHER),
                             (-0.012,0.024,-0.007,0.030,0.065,C_LEATHER),
                             (0.009,0.029,0,0.020,0.061,C_LEATHER),
                             (0.022,0.025,0,0.013,0.050,C_PALM)]:
            palm.append((local(x,y,z),w,h,Matrix.Rotation(-math.pi/2,3,"X"),c,0))
        loft(palm,hand,28,0.059)
        # The padded panel wraps around the heel of the hand and tapers towards the index finger.
        panel = [local(x,y,z) for x,y,z in [(-0.027,-0.056,-0.014),(-0.023,-0.051,0.012),
                 (-0.012,-0.039,0.037),(0.009,-0.024,0.047),(0.031,-0.016,0.046)]]
        cord(panel,0.004,C_PALM,hand)
        for a,b in zip(panel,panel[1:]):
            for k in range(3):
                lift=Vector((0,-0.0034,0.002))
                cord([a.lerp(b,k/3)+lift,a.lerp(b,(k+0.64)/3)+lift],0.00085,C_STITCH,hand)
        for j,z in enumerate((0.042,0.014,-0.014,-0.041)):
            points=[local(x,y,z+dz) for x,y,dz in [(0.033,-0.012,-0.008),(0.036,0.014,0),
                    (0.02,0.031,0),(0,0.035,0),(-0.022,0.026,-0.003),
                    (-0.033,0.008,-0.005),(-0.029,-0.003,-0.006)]]
            cord(points,0.016 if j<3 else 0.014,C_PALM,hand)
            cord(points[:5],0.0168 if j<3 else 0.0148,C_LEATHER,hand)
            cord([local(0.044,-0.009,z-0.008),local(0.047,0.013,z),local(0.035,0.027,z)],
                 0.003,C_PALM,hand)
        cord([local(-0.011,-0.062,-0.027),local(-0.026,-0.047,0.002),local(-0.036,-0.032,0.025),
              local(-0.038,-0.004,0.031),local(-0.033,0.017,0.021)],0.022,C_LEATHER,hand)
        cord([local(-0.044,-0.043,0.006),local(-0.056,-0.023,0.026),local(-0.058,0,0.033),
              local(-0.048,0.016,0.024)],0.003,C_PALM,hand)
        # Flat straps sweep back along the glove and tuck underneath the wrist.
        for flank in (-1,1):
            strap=[]
            for x,y,z,angle in [(0.009,-0.009,0.070,0.0),(0.017,-0.023,0.068,0.24),
                                (0.035,-0.034,0.048,0.83),(0.047,-0.045,0.021,1.25),
                                (0.050,-0.062,-0.013,1.42),(0.046,-0.088,-0.046,1.57),
                                (0.027,-0.105,-0.076,2.04),(0,-0.101,-0.091,2.43)]:
                across = Vector((s*flank*math.cos(angle), -math.sin(angle), 0))
                strap.append((local(x*flank,y,z),across))
            rings=[]
            for j,(point,across) in enumerate(strap):
                tangent = (strap[min(len(strap)-1,j+1)][0]-strap[max(0,j-1)][0]).normalized()
                normal = tangent.cross(across).normalized()
                frame = Matrix((normal.cross(tangent),normal,tangent)).transposed()
                rings.append((point,0.0095,0.0023,frame,C_PACK_DARK,0))
            web = loft(rings,hand,12)
            seam(web,range(1,7),0,hand,0.0013,C_WEBBING)
            seam(web,range(1,7),6,hand,0.0013,C_WEBBING)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    # Bake short-range contact shade into the cloth under webbing, seams and folded panels.
    tree = BVHTree.FromBMesh(bm)
    rays = []
    for i in range(40):
        z = (i+0.5)/20 - 1
        r = math.sqrt(1-z*z)
        rays.append(Vector((r*math.cos(i*2.4),r*math.sin(i*2.4),z)))
    for v in bm.verts:
        origin = v.co + v.normal*0.002
        shade = 0
        for ray in rays:
            weight = v.normal.dot(ray)
            if weight <= 0:
                continue
            distance = tree.ray_cast(origin, ray, 0.095)[3]
            if distance is not None:
                shade += weight*(1-distance/0.095)
        for loop in v.link_loops:
            r,g,b,a = loop[col]
            factor = max(0.42,1-shade*0.084)
            loop[col] = (r*factor,g*factor,b*factor,a)

    def build_sub_mesh(obj_name, is_head_collar: bool):
        bm_sub = bm.copy()
        pid_l = bm_sub.verts.layers.int["PartID"]
        def face_is_head_or_collar(f):
            # Keep the zipped shell and belt visible between the legs and sleeves.
            return any(v[pid_l] in (1,2) for v in f.verts)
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
            if pid in (7,8,9,10):
                bone = {7:"Hand_L",8:"Hand_R",9:"Foot_L",10:"Foot_R"}[pid]
                obj.vertex_groups[bone].add([v.index],1.0,"REPLACE")
                continue
            if pid == 2:
                candidates = ["Head", "Neck"] if p.z > 1.55 else ["Neck", "Chest", "Head"]
                sharpness = 26.0
            elif pid == 1:
                candidates = ["Chest", "Spine"]
                sharpness = 22.0
            elif pid in (5,6):
                side = "L" if pid == 5 else "R"
                candidates = ["UpperArm_"+side, "Forearm_"+side]
                if p.z > 1.34:
                    candidates.append("Shoulder_"+side)
                sharpness = 72.0
            elif pid in (3,4):
                side = "L" if pid == 3 else "R"
                candidates = ["Thigh_"+side, "Shin_"+side]
                if p.z > 0.81:
                    candidates.append("Hips")
                sharpness = 59.0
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
        (-0.84, 0.036, 0.005, 0.032),
        (-0.83, 0.049, 0.006, 0.027),
        (-0.80, 0.059, 0.007, 0.017),
        (-0.70, 0.063, 0.009, 0.006),
        (-0.48, 0.058, 0.012, 0.001),
        (-0.22, 0.054, 0.015, 0.003),
        ( 0.00, 0.052, 0.017, 0.005),
        ( 0.28, 0.054, 0.014, 0.003),
        ( 0.56, 0.061, 0.011, 0.002),
        ( 0.74, 0.066, 0.009, 0.009),
        ( 0.84, 0.068, 0.008, 0.023),
        ( 0.91, 0.065, 0.007, 0.043),
        ( 0.96, 0.055, 0.006, 0.066),
        ( 0.98, 0.044, 0.006, 0.079),
        ( 0.995, 0.026, 0.005, 0.092),
        ( 1.00, 0.010, 0.005, 0.096),
    ]

    rings = []
    # Smooth the shovel and rocker through the measured sections.
    sections = np.array(stations)
    tangents = np.gradient(sections, sections[:,0], axis=0)
    for i, (a, b) in enumerate(zip(sections, sections[1:])):
        midpoint = (a+b)*0.5 + (b[0]-a[0])*(tangents[i]-tangents[i+1])/8
        stations[2*i+1:2*i+1] = [midpoint]
    for y, hw, th, rz in stations:
        v_coord = (y + 0.84) / 1.84
        pts = [
            (-hw,        y, rz),
            ( hw,        y, rz),
            ( hw,        y, rz + 0.002),
            ( hw * 0.94, y, rz + th),
            (-hw * 0.94, y, rz + th),
            (-hw,        y, rz + 0.002),
        ]
        rings.append(([bm.verts.new(p) for p in pts], v_coord))

    C_TOPSHEET = (1.0, 1.0, 1.0, 0.76)
    C_BASE = (0.04, 0.04, 0.05, 0.58)
    # Create ALL topsheet faces (s == 3, material_index = 0) FIRST so Unity's FBX importer
    # assigns the graphic topsheet to submesh 0.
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
            c = C_BASE if s == 0 else (C_METAL if s in (1, 5) else C_PACK_DARK)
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

    # 326 mm sole, 33 mm deck. Open jaws wrap the lugs rather than filling the toe.
    add_binding_part((0, 0.025, .024), (.069, .453, .010), .003, C_PACK_DARK)
    for y in (.167, -.088):
        add_binding_part((0, y, .031), (.085, .063, .004), .001, C_METAL)
    add_binding_part((0, .232, .046), (.075, .044, .041), .007, C_BOOT_SHELL)
    add_binding_part((0, .243, .068), (.042, .020, .009), .003, C_ACCENT_RED)
    for side in (-1, 1):
        add_binding_part((side*.053, .204, .053), (.019, .056, .042), .005, C_PACK_DARK)
        add_binding_part((side*.044, .202, .067), (.028, .035, .009), .003, C_METAL)
        add_binding_part((side*.045, -.141, .061), (.016, .067, .020), .004, C_METAL)
        add_binding_part((side*.057, -.084, .032), (.006, .100, .006), .002, C_METAL)
        add_binding_part((side*.057, -.132, .035), (.011, .054, .012), .003, C_PACK_DARK)
    add_binding_part((0, -.164, .055), (.075, .076, .065), .009, C_BOOT_SHELL)
    add_binding_part((0, -.129, .078), (.073, .049, .020), .006, C_PACK_DARK)
    add_binding_part((0, -.195, .088), (.056, .055, .018), .004, C_ACCENT_RED)
    for y in (-.211, -.20, -.189):
        add_binding_part((0, y, .098), (.044, .004, .004), .001, C_PACK_DARK)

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
        ((0, 0,  0.083), 0.005, 0.005, I, C_METAL, 0.0),
        ((0, 0,  0.083), 0.007, 0.007, I, C_GLOVE, 0.0),
        ((0, 0,  0.083), 0.016, 0.016, I, C_GLOVE, 0.0),
        ((0, 0,  0.082), 0.017, 0.017, I, C_ACCENT_RED, 0.0),
        ((0, 0,  0.082), 0.020, 0.020, I, C_ACCENT_RED, 0.0),
        ((0, 0,  0.081), 0.022, 0.023, I, C_GLOVE, 0.0),
        ((0, 0,  0.078), 0.025, 0.025, I, C_GLOVE, 0.0),
        ((0, 0,  0.069), 0.025, 0.025, I, C_WEBBING, 0.0),
        ((0, 0,  0.066), 0.024, 0.024, I, C_ACCENT_RED, 0.0),
        ((0, 0,  0.064), 0.023, 0.024, I, C_ACCENT_RED, 0.0),
        ((0, 0,  0.058), 0.016, 0.018, I, C_PACK_DARK, 0.0),
        ((0, 0, -0.075), 0.016, 0.018, I, C_PACK_DARK, 0.0),
        ((0, 0, -0.082), 0.023, 0.024, I, C_PACK_DARK, 0.0),
        ((0, 0, -0.095), 0.016, 0.017, I, C_GLOVE, 0.0),
        ((0, 0, -0.238), 0.014, 0.014, I, C_GLOVE, 0.0),
        ((0, 0, -0.242), 0.014, 0.014, I, C_ACCENT_RED, 0.0),
        ((0, 0, -0.248), 0.009, 0.009, I, C_ACCENT_RED, 0.0),
        ((0, 0, -0.620), 0.008, 0.008, I, C_ACCENT_RED, 0.0),
        ((0, 0, -1.040), 0.006, 0.006, I, C_PACK_DARK, 0.0),
        ((0, 0, -1.140), 0.003, 0.003, I, C_METAL, 0.0),
    ]
    add_organic_tube(bm, pole, col, uv, segments=24, cap_start=True, cap_end=True)
    for z in (0.050,0.044,0.038):
        add_organic_tube(bm,[((0,0,z+dz),r,r,I,C_WEBBING,0) for dz,r in
                         [(0,0.017),(0.002,0.019),(0.004,0.017)]],col,uv,segments=20)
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
    generate_shell_map()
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
