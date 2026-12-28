#!/usr/bin/env python3
"""Blender 5.3 headless snow-pillowed winter conifer & CC0 Poly Haven cliff processor.

Replaces cactus-like flat speckled cards with genuine RDR2 / Steep style winter conifers:
  - Tall, slender subalpine spruce/fir silhouettes with realistic visible lower bark trunks
    and bare weathered lower deadwood branches
  - Submesh 0: Photographic CC0 Poly Haven pine bark trunk & woody bough structure
  - Submesh 1: Deep shadowed dark evergreen drooping spruce bough clusters (ZERO speckled white noise!)
  - Submesh 2: Thick, smooth, sculpted 3D VOLUMETRIC SNOW PILLOWS resting heavily on top of every
    drooping branch tier (shaded with true snow PBR normals, warm sunlight & deep alpine blue shadows!)

Also imports & decimates real CC0 Poly Haven photoscanned alpine rock cliffs and boulders
(rock_face_01, rock_face_02, boulder_01, rock_07) into clean Unity multi-LOD FBX meshes!

Renders a side-by-side daylight QA showcase to Captures/blender_winter_forest_qa.png.
"""
import math
import random
import shutil
from pathlib import Path

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector, noise

ROOT = Path(__file__).resolve().parents[1]
CACHE = ROOT / "Tools/Cache/models"
TEX_CC0 = ROOT / "Assets/Backcountry/Art/Textures/CC0"
TEX_DIR = ROOT / "Assets/Backcountry/Art/Textures"
OUT_DIR = ROOT / "Assets/Backcountry/Art/Models"
PREVIEW_PATH = ROOT / "Captures/blender_winter_forest_qa.png"
OUT_DIR.mkdir(parents=True, exist_ok=True)
TEX_CC0.mkdir(parents=True, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def copy_rock_textures():
    """Copy real CC0 Poly Haven photoscanned rock diffuse & normal maps into Assets/Backcountry/Art/Textures/CC0/."""
    for name in ("rock_face_01", "rock_face_02", "boulder_01", "rock_07"):
        tdir = CACHE / name / "textures"
        if not tdir.exists():
            continue
        for src in tdir.glob("*.jpg"):
            if "_diff_" in src.name:
                shutil.copy2(src, TEX_CC0 / f"{name}_Albedo.jpg")
            elif "_nor_gl_" in src.name:
                shutil.copy2(src, TEX_CC0 / f"{name}_Normal.jpg")


def make_mat(name, base_color=(0.5, 0.5, 0.5, 1.0), tex_albedo=None, tex_normal=None,
             roughness=0.8, alpha_clip=False):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = base_color
    bsdf.inputs["Roughness"].default_value = roughness
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    if tex_albedo and Path(tex_albedo).exists():
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = bpy.data.images.load(str(tex_albedo), check_existing=True)
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        if alpha_clip:
            nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    if tex_normal and Path(tex_normal).exists():
        ntex = nt.nodes.new("ShaderNodeTexImage")
        img = bpy.data.images.load(str(tex_normal), check_existing=True)
        img.colorspace_settings.name = "Non-Color"
        ntex.image = img
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.8
        nt.links.new(ntex.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    return mat


def add_trunk_and_deadwood(bm, uv_layer, col_layer, height, base_r, top_r,
                           lean_x, lean_y, bend, seed, crown_base, lod):
    rng = random.Random(seed)
    segs = 9 if lod == 0 else (6 if lod == 1 else 5)
    rings = 8 if lod == 0 else (5 if lod == 1 else 3)
    root_depth = 1.4

    def spine(z):
        tz = max(0.0, min(1.0, z / max(0.001, height)))
        cx = lean_x * (tz ** 1.35) + math.sin(tz * math.pi * 1.3 + seed) * bend * tz
        cy = lean_y * (tz ** 1.35) + math.cos(tz * math.pi * 1.1 + seed) * bend * tz * 0.7
        return Vector((cx, cy, z))

    ring_verts = []
    for r in range(rings + 1):
        t = r / rings
        z = -root_depth + t * (height * 0.94 + root_depth)
        tz = max(0.0, min(1.0, z / max(0.001, height)))
        rad = base_r * ((1.0 - tz) ** 0.85) + top_r * tz
        if z < 0.35:
            rad *= 1.0 + 0.32 * max(0.0, (0.35 - z) / (root_depth + 0.35))
        c = spine(z)
        row = []
        for s in range(segs):
            ang = s * 2.0 * math.pi / segs
            wob = 1.0 + 0.06 * math.sin(ang * 3.0 + r + seed)
            v = bm.verts.new((c.x + math.cos(ang) * rad * wob, c.y + math.sin(ang) * rad * wob, z))
            row.append((v, s / segs, z * 0.40, tz))
        ring_verts.append(row)

    for r in range(rings):
        for s in range(segs):
            ns = (s + 1) % segs
            v00, u00, w00, tz0 = ring_verts[r][s]
            v01, u01, w01, _ = ring_verts[r][ns]
            v11, u11, w11, tz1 = ring_verts[r + 1][ns]
            v10, u10, w10, _ = ring_verts[r + 1][s]
            f = bm.faces.new((v00, v01, v11, v10))
            f.material_index = 0
            u_next = 1.0 if ns == 0 else u01
            for lp, uv, tz_v in zip(f.loops, [(u00, w00), (u_next, w01), (u_next, w11), (u00, w10)], [tz0, tz0, tz1, tz1]):
                lp[uv_layer].uv = uv
                lp[col_layer] = (0.04 * tz_v, 0.55 + 0.35 * tz_v, 0.0, 1.0)

    # Add realistic weathered bare dead lower branches below crown_base (iconic in RDR2 & Steep!)
    if lod == 0 and crown_base > 0.14:
        n_dead = 7
        for i in range(n_dead):
            z = height * rng.uniform(0.05, crown_base + 0.04)
            c = spine(z)
            ang = rng.uniform(0, 2 * math.pi)
            blen = base_r * rng.uniform(3.2, 6.2)
            dx, dy = math.cos(ang), math.sin(ang)
            b_end = c + Vector((dx * blen, dy * blen, -blen * rng.uniform(0.25, 0.55)))
            # Simple 4-sided tapered deadwood twig
            perp = Vector((-dy, dx, 0))
            upv = Vector((0, 0, 1))
            r0, r1 = base_r * 0.18, base_r * 0.05
            base_ring = [bm.verts.new(c + perp * (math.cos(k * 1.57) * r0) + upv * (math.sin(k * 1.57) * r0)) for k in range(4)]
            end_ring  = [bm.verts.new(b_end + perp * (math.cos(k * 1.57) * r1) + upv * (math.sin(k * 1.57) * r1)) for k in range(4)]
            for k in range(4):
                nk = (k + 1) % 4
                f = bm.faces.new((base_ring[k], base_ring[nk], end_ring[nk], end_ring[k]))
                f.material_index = 0
                for lp in f.loops:
                    lp[uv_layer].uv = (0.2, 0.2)
                    lp[col_layer] = (0.05, 0.55, 0.0, 1.0)

    return spine


def add_drooping_bough_and_snow_pillow(bm, uv_layer, col_layer, origin: Vector, angle: float,
                                       length: float, width: float, droop: float, pitch_deg: float,
                                       snow_thickness: float, shade_var: float, ao_inner: float,
                                       flex_scale: float, lod: int, seed: int):
    """Build ONE realistic alpine spruce bough:
      - Submesh 1 (Foliage): drooping multi-angled curved pine frond (deep shadowed dark spruce underside!)
      - Submesh 2 (SnowPillow): plump, smooth, softly rounded 3D SNOW BLANKET draped directly on top!
    This 2-layer architecture is how RDR2 & Steep achieve photorealistic snow-heavy conifers!
    """
    rot_z = Matrix.Rotation(angle, 3, "Z")
    rot_p = Matrix.Rotation(math.radians(pitch_deg), 3, "X")
    basis = rot_z @ rot_p

    # 1. Drooping evergreen frond (Submesh 1) — clean botanical foliage card arched & drooping down
    sub_l = 3 if lod == 0 else 2
    sub_w = 2 if lod == 0 else 1
    grid = []
    for il in range(sub_l + 1):
        vl = il / sub_l
        row = []
        w_env = math.sin(max(0.15, vl) * math.pi * 0.88) * 0.45 + 0.55
        z_curve = -droop * (vl ** 1.65) + 0.06 * length * math.sin(vl * math.pi)
        y_pos = vl * length
        for iw in range(sub_w + 1):
            ul = iw / sub_w
            x_off = (ul - 0.5) * width * w_env
            z_cup = -abs(ul - 0.5) * width * 0.22 * (0.4 + 0.6 * vl)
            p = origin + basis @ Vector((x_off, y_pos, z_curve + z_cup))
            row.append((bm.verts.new(p), ul, vl))
        grid.append(row)

    for il in range(sub_l):
        for iw in range(sub_w):
            v00, u00, l00 = grid[il][iw]
            v01, u01, l01 = grid[il][iw + 1]
            v11, u11, l11 = grid[il + 1][iw + 1]
            v10, u10, l10 = grid[il + 1][iw]
            f = bm.faces.new((v00, v01, v11, v10))
            f.material_index = 1
            for lp, (u, l) in zip(f.loops, [(u00, l00), (u01, l01), (u11, l11), (u10, l10)]):
                lp[uv_layer].uv = (u, l)
                ao = ao_inner + (1.0 - ao_inner) * (0.28 + 0.72 * l)
                lp[col_layer] = (min(1.0, (0.15 + 0.85 * l) * flex_scale), ao, 0.0, shade_var)

    # 2. Sleek sculpted 3D SNOW DRIFT BLANKET draped organically onto the drooping bough (Submesh 2)!
    # Thinner, wider draped shelf with feathered needle-tip exposure (like RDR2 Ref #8/#9 & Steep Ref #1/#7 — NOT round blobs!)
    if snow_thickness > 0.018:
        p_l = 3 if lod == 0 else 2
        p_w = 3 if lod == 0 else 2
        p_len = length * 0.86
        p_wid = width * 0.72
        pgrid = []
        for il in range(p_l + 1):
            vl = il / p_l
            l_env = math.sin(vl * math.pi)
            l_thick = (l_env ** 0.72) * snow_thickness * 0.66
            w_env = (math.sin(max(0.06, vl) * math.pi * 0.90) ** 0.68)
            z_base = -droop * (vl ** 1.65) + 0.06 * length * math.sin(vl * math.pi) + 0.02
            y_pos = vl * p_len + length * 0.03
            row = []
            for iw in range(p_w + 1):
                ul = iw / p_w
                s_x = (ul - 0.5) * 2.0  # -1..1
                x_off = s_x * (p_wid * 0.5) * w_env
                dome = max(0.0, 1.0 - s_x * s_x)
                # Flatter draped blanket profile: hugs bough contour closely, dipping smoothly at rims!
                z_puff = (dome ** 0.85) * l_thick - (1.0 - dome) * 0.07 * width * w_env
                n_jit = noise.noise(Vector((x_off * 2.8 + seed, y_pos * 2.8, angle))) * 0.06 * snow_thickness
                p = origin + basis @ Vector((x_off, y_pos, z_base + z_puff + n_jit))
                row.append((bm.verts.new(p), ul, vl, dome * l_env))
            pgrid.append(row)

        for il in range(p_l):
            for iw in range(p_w):
                v00, u00, l00, d00 = pgrid[il][iw]
                v01, u01, l01, d01 = pgrid[il][iw + 1]
                v11, u11, l11, d11 = pgrid[il + 1][iw + 1]
                v10, u10, l10, d10 = pgrid[il + 1][iw]
                f = bm.faces.new((v00, v01, v11, v10))
                f.material_index = 2
                for lp, u, l, d in zip(f.loops, [u00, u01, u11, u10], [l00, l01, l11, l10], [d00, d01, d11, d10]):
                    lp[uv_layer].uv = (u, l)
                    lp[col_layer] = (min(1.0, (0.12 + 0.88 * l) * flex_scale * 0.5), 0.72 + 0.28 * d, 1.0, 1.0)


def compute_tree_normals(bm, crown_mid_z: float, height: float):
    """Keep crisp sculpted dome normals on 3D snow pillows (mat 2) & bark (mat 0),
    and smooth volumetric outward normals on dark needle fronds (mat 1).
    """
    bm.normal_update()
    loop_normals = []
    for f in bm.faces:
        for lp in f.loops:
            if f.material_index != 1:
                loop_normals.append(lp.vert.normal.normalized())
            else:
                p = lp.vert.co
                radial = Vector((p.x, p.y, (p.z - crown_mid_z) * 0.30 + height * 0.10))
                if radial.length < 1e-4:
                    radial = Vector((0, 0, 1))
                else:
                    radial.normalize()
                gn = f.normal.normalized()
                if gn.dot(radial) < 0:
                    gn = -gn
                loop_normals.append(gn.lerp(radial, 0.70).normalized())
    return loop_normals


def build_winter_conifer(name: str, lod: int, height: float, crown_base: float, max_radius: float,
                         trunk_r: float, whorls: int, boughs_per_whorl: int, droop_factor: float,
                         lean: tuple, bend: float, asymmetry: float, snow_load: float,
                         seed: int, mats: list):
    rng = random.Random(seed)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.new("Color")

    spine = add_trunk_and_deadwood(bm, uv_layer, col_layer, height, trunk_r, trunk_r * 0.08,
                                   lean[0], lean[1], bend, seed, crown_base, lod)

    if lod < 2:
        w_count = whorls if lod == 0 else max(7, int(round(whorls * 0.56)))
        b_base = boughs_per_whorl if lod == 0 else max(4, int(round(boughs_per_whorl * 0.68)))
        size_boost = 1.0 if lod == 0 else 1.24
        golden = 2.39996323

        for w in range(w_count):
            t = w / max(1, w_count - 1)
            z = height * (crown_base + (0.955 - crown_base) * (t ** 0.90))
            center = spine(z)

            # Slender, authentic Rocky Mountain subalpine fir / Engelmann spruce profile (like Ref #1, #8, #9!)
            if t < 0.12:
                env = 0.72 + 0.28 * (t / 0.12)
            else:
                env = max(0.14, (1.0 - (t - 0.12) / 0.88) ** 0.86)
            # Natural irregular branch length clusters so silhouette has organic tiers, NOT a smooth cone!
            tier_wave = 0.86 + 0.28 * abs(math.sin(t * 14.0 + seed))
            tier_r = max(0.38, max_radius * env * tier_wave) * rng.uniform(0.88, 1.12)
            n_boughs = max(4, int(round(b_base * (1.0 - 0.35 * t))))
            phase = w * golden + rng.uniform(-0.3, 0.3)

            for b in range(n_boughs):
                ang = phase + b * (2.0 * math.pi / n_boughs) + rng.uniform(-0.22, 0.22)
                asym = 1.0 + asymmetry * math.cos(ang - 0.6)
                b_len = tier_r * asym * size_boost * rng.uniform(0.84, 1.16)
                b_wid = b_len * (0.82 + 0.18 * (1.0 - t)) * size_boost * rng.uniform(0.90, 1.12)
                b_droop = b_len * droop_factor * (0.98 - 0.38 * t) * rng.uniform(0.86, 1.15)
                pitch = -28.0 * (1.0 - t) - 8.0 * t + rng.uniform(-6.0, 6.0)
                b_origin = center + Vector((math.cos(ang) * trunk_r * 0.25,
                                            math.sin(ang) * trunk_r * 0.25,
                                            rng.uniform(-0.18, 0.18) * (1.0 - 0.5 * t)))
                # Lush natural snow cushions with 26% dark evergreen boughs peeking out (just like Ref #8 & #9!)
                s_thick = snow_load * b_len * (0.22 + 0.07 * t) * rng.uniform(0.70, 1.22)
                if rng.random() < (0.28 if t < 0.72 else 0.18):
                    s_thick = 0.0
                add_drooping_bough_and_snow_pillow(
                    bm, uv_layer, col_layer, b_origin, ang, b_len, b_wid, b_droop, pitch,
                    s_thick, rng.uniform(0.75, 1.0), 0.30 + 0.30 * t, 0.30 + 0.70 * t, lod, seed + w * 13 + b
                )

        # Snow-capped spire top (plump sculpted snow hood + tight dark apex needles — ZERO bare stick!)
        for idx, (zt, rf) in enumerate([(0.88, 0.28), (0.935, 0.19), (0.975, 0.11)]):
            ct = spine(height * zt)
            for k in range(4 if lod == 0 else 3):
                ang = k * (2.0 * math.pi / (4 if lod == 0 else 3)) + idx * 0.85
                sl = max(0.36, max_radius * rf) * size_boost
                add_drooping_bough_and_snow_pillow(
                    bm, uv_layer, col_layer, ct, ang, sl, sl * 0.92, sl * 0.35, -18.0 + idx * 14.0,
                    snow_load * sl * 0.36, 0.9, 0.55, 0.95, lod, seed + 900 + idx * 7 + k
                )
    else:
        # LOD2: True simplified drooping-tier snow-draped conifer (NO bright-green flat billboards!)
        # 6 lightweight drooping bough + snow-blanket whorls so distant hillsides match foreground forests!
        z0 = height * crown_base
        z1 = height * 0.99
        w_tiers = 6
        for w in range(w_tiers):
            tt = w / max(1, w_tiers - 1)
            zt = z0 + (z1 - z0) * tt
            ct = spine(zt)
            env = max(0.16, (1.0 - tt) ** 0.84)
            rt = max(0.45, max_radius * env * 1.24)
            n_b = 4 if tt < 0.75 else 3
            for b in range(n_b):
                ang = b * (2.0 * math.pi / n_b) + w * 2.39996
                add_drooping_bough_and_snow_pillow(
                    bm, uv_layer, col_layer, ct, ang, rt, rt * 1.12, rt * 0.44, -24.0 + 12.0 * tt,
                    snow_load * rt * 0.24, 0.85, 0.45 + 0.25 * tt, 0.25, lod=1, seed=seed + w * 31 + b
                )

    custom_n = compute_tree_normals(bm, height * 0.5 * (1.0 + crown_base), height)
    mesh = bpy.data.meshes.new(f"{name}_LOD{lod}")
    bm.to_mesh(mesh)
    bm.free()
    for m in mats:
        mesh.materials.append(m)
    for p in mesh.polygons:
        p.use_smooth = True
    if len(custom_n) == len(mesh.loops):
        mesh.normals_split_custom_set(custom_n)
    obj = bpy.data.objects.new(f"{name}_LOD{lod}", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def import_and_decimate_cc0_rock(scan_name: str, out_base: str, target_size_m: float, mat_override):
    """Import a real CC0 Poly Haven photogrammetry cliff/rock scan, normalize scale & ground pivot,
    and export crisp Unity-ready LOD0 & LOD1 FBX meshes!
    """
    gltf_files = list((CACHE / scan_name).glob("*.gltf"))
    if not gltf_files:
        print(f"WARN: Missing CC0 scan {scan_name}")
        return None
    bpy.ops.import_scene.gltf(filepath=str(gltf_files[0]))
    meshes = [o for o in bpy.context.selected_objects if o.type == "MESH"]
    if not meshes:
        return None
    bpy.ops.object.select_all(action="DESELECT")
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = f"{out_base}_LOD0"

    # Apply transforms & normalize scale so rock matches target_size_m with buried base skirt
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bb = [Vector(c) for c in obj.bound_box]
    min_v = Vector((min(p.x for p in bb), min(p.y for p in bb), min(p.z for p in bb)))
    max_v = Vector((max(p.x for p in bb), max(p.y for p in bb), max(p.z for p in bb)))
    dims = max_v - min_v
    max_dim = max(dims.x, dims.y, dims.z, 0.001)
    scale = target_size_m / max_dim
    center_xy = Vector(((min_v.x + max_v.x) * 0.5, (min_v.y + max_v.y) * 0.5, min_v.z + dims.z * 0.16))
    for v in obj.data.vertices:
        v.co = (v.co - center_xy) * scale
    obj.data.update()

    # Add crisp AO vertex colors if absent
    if not obj.data.color_attributes:
        obj.data.color_attributes.new(name="Color", type="BYTE_COLOR", domain="CORNER")
    col_data = obj.data.color_attributes[0].data
    for poly in obj.data.polygons:
        poly.use_smooth = True
        for li in poly.loop_indices:
            v = obj.data.vertices[obj.data.loops[li].vertex_index]
            ao = max(0.45, min(1.0, 0.55 + 0.45 * (v.co.z / max(0.5, dims.z * scale))))
            col_data[li].color = (ao, ao, ao, 1.0)

    obj.data.materials.clear()
    obj.data.materials.append(mat_override)

    # Weld duplicate glTF split vertices before decimating so triangle counts drop cleanly!
    bm_clean = bmesh.new()
    bm_clean.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm_clean, verts=bm_clean.verts, dist=0.005)
    bm_clean.to_mesh(obj.data)
    bm_clean.free()
    obj.data.update()

    # Decimate cleanly to real-time LOD0 (~1,600 tris) and LOD1 (~420 tris)
    cur_tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    if cur_tris > 1800:
        dec = obj.modifiers.new("Decimate0", "DECIMATE")
        dec.ratio = min(1.0, 1600.0 / cur_tris)
        bpy.ops.object.modifier_apply(modifier=dec.name)
    export_fbx(obj, OUT_DIR / f"{out_base}_LOD0.fbx")

    lod1 = obj.copy()
    lod1.data = obj.data.copy()
    lod1.name = f"{out_base}_LOD1"
    bpy.context.collection.objects.link(lod1)
    bpy.ops.object.select_all(action="DESELECT")
    lod1.select_set(True)
    bpy.context.view_layer.objects.active = lod1
    cur1 = sum(len(p.vertices) - 2 for p in lod1.data.polygons)
    if cur1 > 450:
        dec1 = lod1.modifiers.new("Decimate1", "DECIMATE")
        dec1.ratio = min(1.0, 420.0 / cur1)
        bpy.ops.object.modifier_apply(modifier=dec1.name)
    export_fbx(lod1, OUT_DIR / f"{out_base}_LOD1.fbx")
    lod1.hide_render = True
    lod1.hide_viewport = True
    return obj


def build_alpine_shrub(mat_bark, mat_snow):
    """Natural frost-rimed winter alpine willow/heather brush poking out of snowbanks
    along forest edges, glades and rocks (like RDR2 Ref #8/#9 & Steep Ref #4).
    Submesh 0 = dark weathered winter twigs (ConiferBark), Submesh 2 (as submesh 1) = frosted snow puffs.
    """
    rng = random.Random(7701)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.new("Color")

    def add_twig(p0, p1, r0, r1, mat_idx=0):
        d = p1 - p0
        if d.length < 0.01:
            return
        up = Vector((0, 0, 1)) if abs(d.normalized().z) < 0.92 else Vector((1, 0, 0))
        side = d.cross(up).normalized()
        up2 = side.cross(d).normalized()
        ring0, ring1 = [], []
        for k in range(4):
            a = k * (math.pi * 0.5)
            off = side * math.cos(a) + up2 * math.sin(a)
            ring0.append(bm.verts.new(p0 + off * r0))
            ring1.append(bm.verts.new(p1 + off * r1))
        for k in range(4):
            nk = (k + 1) % 4
            f = bm.faces.new((ring0[k], ring0[nk], ring1[nk], ring1[k]))
            f.material_index = mat_idx
            for lp in f.loops:
                lp[uv_layer].uv = (0.3, 0.3)
                lp[col_layer] = (0.18, 0.58, 0.0, 1.0)

    # 13 crooked woody alpine twigs radiating out of a low snow mound
    for i in range(13):
        ang = i * 2.39996 + rng.uniform(-0.25, 0.25)
        lean = rng.uniform(0.32, 0.78)
        h = rng.uniform(0.42, 0.95)
        base = Vector((math.cos(ang) * rng.uniform(0.02, 0.16), math.sin(ang) * rng.uniform(0.02, 0.16), -0.18))
        mid = base + Vector((math.cos(ang) * h * lean * 0.55, math.sin(ang) * h * lean * 0.55, h * 0.58))
        tip = mid + Vector((math.cos(ang + rng.uniform(-0.4, 0.4)) * h * lean * 0.55,
                            math.sin(ang + rng.uniform(-0.4, 0.4)) * h * lean * 0.55, h * 0.44))
        add_twig(base, mid, 0.024, 0.013)
        add_twig(mid, tip, 0.013, 0.005)
        # Forked sub-twig
        for _ in range(2):
            fang = ang + rng.uniform(-0.9, 0.9)
            flen = h * rng.uniform(0.24, 0.42)
            ftip = mid + Vector((math.cos(fang) * flen, math.sin(fang) * flen, flen * rng.uniform(0.35, 0.75)))
            add_twig(mid, ftip, 0.011, 0.004)

    # Small snow drift mound nestled at base of shrub (mat_idx=1 -> ConiferSnow)
    bm_mound = bmesh.new()
    bmesh.ops.create_icosphere(bm_mound, subdivisions=2, radius=1.0)
    for v in bm_mound.verts:
        v.co = Vector((v.co.x * 0.42, v.co.y * 0.38, v.co.z * 0.15 - 0.02))
    bm_mound.faces.ensure_lookup_table()
    # Transfer mound into bm
    vert_map = {}
    for v in bm_mound.verts:
        vert_map[v.index] = bm.verts.new(v.co)
    for f in bm_mound.faces:
        nf = bm.faces.new([vert_map[v.index] for v in f.verts])
        nf.material_index = 1
        for lp in nf.loops:
            lp[uv_layer].uv = (0.5, 0.5)
            lp[col_layer] = (0.02, 0.85, 1.0, 1.0)
    bm_mound.free()

    bm.normal_update()
    mesh = bpy.data.meshes.new("AlpineShrub")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(mat_bark)
    mesh.materials.append(mat_snow)
    for p in mesh.polygons:
        p.use_smooth = True
    obj = bpy.data.objects.new("AlpineShrub", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def build_fallen_log(mat_bark, mat_snow):
    """Weathered 4.8m fallen spruce deadfall log with a thick snow blanket draped along its top
    (iconic visual landmark in alpine forests & glades like Steep Ref #7 & RDR2 Ref #8)."""
    rng = random.Random(7802)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.new("Color")

    segs, rings = 10, 9
    length = 4.8
    ring_verts = []
    for r in range(rings + 1):
        t = r / rings
        y = (t - 0.5) * length
        rad = 0.28 * (1.0 - 0.38 * t)
        bend_x = math.sin(t * math.pi) * 0.22
        bend_z = 0.22 + math.sin(t * math.pi) * 0.10
        row = []
        for s in range(segs):
            a = s * 2.0 * math.pi / segs
            wob = 1.0 + 0.08 * math.sin(a * 3.0 + r * 1.4)
            v = bm.verts.new((bend_x + math.cos(a) * rad * wob, y, bend_z + math.sin(a) * rad * wob))
            row.append((v, s / segs, y * 0.55))
        ring_verts.append(row)
    for r in range(rings):
        for s in range(segs):
            ns = (s + 1) % segs
            v00, u00, w00 = ring_verts[r][s]
            v01, u01, w01 = ring_verts[r][ns]
            v11, u11, w11 = ring_verts[r + 1][ns]
            v10, u10, w10 = ring_verts[r + 1][s]
            f = bm.faces.new((v00, v01, v11, v10))
            f.material_index = 0
            un = 1.0 if ns == 0 else u01
            for lp, uv in zip(f.loops, [(u00, w00), (un, w01), (un, w11), (u00, w10)]):
                lp[uv_layer].uv = uv
                lp[col_layer] = (0.0, 0.72, 0.0, 1.0)
    # Cap both weathered ends
    for row, rev in ((ring_verts[0], True), (ring_verts[-1], False)):
        vs = [x[0] for x in row]
        f = bm.faces.new(list(reversed(vs)) if rev else vs)
        f.material_index = 0
        for lp in f.loops:
            lp[uv_layer].uv = (0.5, 0.5)
            lp[col_layer] = (0.0, 0.55, 0.0, 1.0)

    # Thick snow drift blanket resting smoothly along the top of the fallen log (mat_idx=1 -> ConiferSnow)
    p_l, p_w = 8, 4
    pgrid = []
    for il in range(p_l + 1):
        vl = il / p_l
        y = (vl - 0.5) * (length * 0.90)
        rad = 0.28 * (1.0 - 0.38 * vl)
        bend_x = math.sin(vl * math.pi) * 0.22
        bend_z = 0.22 + math.sin(vl * math.pi) * 0.10
        l_env = math.sin(vl * math.pi) ** 0.45
        row = []
        for iw in range(p_w + 1):
            ul = iw / p_w
            sx = (ul - 0.5) * 2.0
            dome = max(0.0, 1.0 - sx * sx)
            x = bend_x + sx * rad * 1.08
            z = bend_z + rad * 0.45 + (dome ** 0.75) * (0.20 * l_env) + noise.noise(Vector((x * 3.0, y * 1.8, 1.0))) * 0.03
            row.append((bm.verts.new((x, y, z)), ul, vl, dome))
        pgrid.append(row)
    for il in range(p_l):
        for iw in range(p_w):
            v00, u00, l00, d00 = pgrid[il][iw]
            v01, u01, l01, d01 = pgrid[il][iw + 1]
            v11, u11, l11, d11 = pgrid[il + 1][iw + 1]
            v10, u10, l10, d10 = pgrid[il + 1][iw]
            f = bm.faces.new((v00, v01, v11, v10))
            f.material_index = 1
            for lp, u, l, d in zip(f.loops, [u00, u01, u11, u10], [l00, l01, l11, l10], [d00, d01, d11, d10]):
                lp[uv_layer].uv = (u, l)
                lp[col_layer] = (0.0, 0.74 + 0.26 * d, 1.0, 1.0)

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    mesh = bpy.data.meshes.new("FallenLog")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(mat_bark)
    mesh.materials.append(mat_snow)
    for p in mesh.polygons:
        p.use_smooth = True
    obj = bpy.data.objects.new("FallenLog", mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def export_fbx(obj, path: Path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=str(path),
        use_selection=True,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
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


def render_showcase(objects):
    scene = bpy.context.scene
    for eng in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE", "CYCLES"):
        try:
            scene.render.engine = eng
            break
        except TypeError:
            continue
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    scene.render.filepath = str(PREVIEW_PATH)
    scene.render.image_settings.file_format = "PNG"

    world = bpy.data.worlds.new("WinterForestQA")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.24, 0.44, 0.78, 1.0)
        bg.inputs["Strength"].default_value = 0.80

    bpy.ops.mesh.primitive_plane_add(size=180, location=(0, 0, 0))
    ground = bpy.context.active_object
    ground.data.materials.append(make_mat("SnowGround", (0.88, 0.91, 0.96, 1.0), roughness=0.52))

    x_pos = [-16.0, -9.5, -3.5, 1.5, 6.2, 11.0, 17.5]
    for obj, x in zip(objects, x_pos):
        if obj is not None:
            obj.location = (x, 0, 0)

    # Low crisp golden alpine sun casting rich shadows!
    sun_d = bpy.data.lights.new("Sun", type="SUN")
    sun_d.energy = 4.6
    sun_d.color = (1.0, 0.93, 0.80)
    sun = bpy.data.objects.new("Sun", sun_d)
    sun.rotation_euler = Euler((math.radians(68), math.radians(10), math.radians(-35)), "XYZ")
    bpy.context.collection.objects.link(sun)

    cam_d = bpy.data.cameras.new("Cam")
    cam_d.lens = 40
    cam = bpy.data.objects.new("Cam", cam_d)
    cam.location = (0.0, -34.0, 7.5)
    cam.rotation_euler = (Vector((0.5, 0.0, 6.2)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(cam)
    scene.camera = cam
    bpy.ops.render.render(write_still=True)
    print(f"Saved winter conifer & CC0 rock showcase to {PREVIEW_PATH}")


def main():
    copy_rock_textures()
    clear_scene()

    mat_bark = make_mat("ConiferBark", tex_albedo=TEX_CC0 / "pine_bark_Albedo.jpg",
                        tex_normal=TEX_CC0 / "pine_bark_Normal.jpg", roughness=0.92)
    mat_foliage = make_mat("ConiferFoliage", tex_albedo=TEX_DIR / "ConiferBranchAlbedo.png",
                           tex_normal=TEX_DIR / "ConiferBranchNormal.png", roughness=0.78, alpha_clip=True)
    mat_snow = make_mat("ConiferSnow", base_color=(0.90, 0.93, 0.97, 1.0),
                        tex_normal=TEX_CC0 / "snow_02_Normal.jpg", roughness=0.58)
    mat_rock = make_mat("ScannedRock", tex_albedo=TEX_CC0 / "cliff_side_Albedo.jpg",
                        tex_normal=TEX_CC0 / "cliff_side_Normal.jpg", roughness=0.86)

    tree_mats = [mat_bark, mat_foliage, mat_snow]

    # Slender, authentic Rocky Mountain / Alpine snow-pillowed conifers (like Ref #1, #7, #8, #9!)
    tree_specs = [
        # name, height, crown_base, max_r, trunk_r, whorls, boughs, droop, lean, bend, asym, snow_load, seed
        ("SpruceTall",    19.0, 0.20, 2.45, 0.26, 23, 6, 0.46, (0.18, -0.14), 0.16, 0.14, 1.08, 3101),
        ("SpruceBroad",   14.8, 0.18, 2.85, 0.25, 19, 7, 0.50, (-0.16, 0.18), 0.18, 0.16, 1.00, 3202),
        ("PineWindblown", 11.2, 0.30, 2.55, 0.24, 15, 5, 0.36, (0.62,  0.24), 0.38, 0.36, 0.82, 3303),
        ("FirSapling",     5.4, 0.10, 1.50, 0.11, 13, 5, 0.42, (0.08, -0.06), 0.08, 0.12, 1.12, 3404),
    ]

    showcase = []
    for name, h, cb, mr, tr, wh, bp, dr, lean, bend, asym, sn, seed in tree_specs:
        for lod in (0, 1, 2):
            obj = build_winter_conifer(name, lod, h, cb, mr, tr, wh, bp, dr, lean, bend, asym, sn, seed, tree_mats)
            export_fbx(obj, OUT_DIR / f"{name}_LOD{lod}.fbx")
            if lod == 0:
                showcase.append(obj)
            else:
                obj.hide_render = True
                obj.hide_viewport = True

    # Real CC0 Poly Haven photogrammetry rocks & cliff faces!
    r1 = import_and_decimate_cc0_rock("boulder_01",   "AlpineBoulderA", 3.4, mat_rock)
    r2 = import_and_decimate_cc0_rock("rock_07",      "AlpineBoulderB", 4.6, mat_rock)
    r3 = import_and_decimate_cc0_rock("rock_face_01", "AlpineOutcrop", 11.5, mat_rock)
    showcase.extend([r1, r2, r3])

    # Close-range winter understory detail: frosted alpine shrubs & snow-blanketed fallen logs!
    shrub = build_alpine_shrub(mat_bark, mat_snow)
    export_fbx(shrub, OUT_DIR / "AlpineShrub.fbx")
    shrub.location = (-6.0, -5.5, 0)

    log = build_fallen_log(mat_bark, mat_snow)
    export_fbx(log, OUT_DIR / "FallenLog.fbx")
    log.location = (3.5, -5.5, 0)

    render_showcase(showcase)


if __name__ == "__main__":
    main()
