#!/usr/bin/env python3
"""Blender 5.3 headless procedural alpine asset builder for Backcountry v0.3.

Generates multi-LOD conifer trees (SpruceTall, SpruceBroad, PineWindblown, FirSapling),
fractured alpine granite boulders/outcrops (AlpineBoulderA, AlpineBoulderB, AlpineOutcrop),
and a weathered wooden trail signpost (AlpineSign), exports Unity-ready FBX meshes to
Assets/Backcountry/Art/Models/, and renders a visual QA showcase image.

Run:
  ~/.local/bin/blender --background --python Tools/build_blender_assets.py
"""
import math
import os
import random
from pathlib import Path

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector, noise

ROOT = Path(__file__).resolve().parents[1]
TEX_DIR = ROOT / "Assets/Backcountry/Art/Textures"
OUT_DIR = ROOT / "Assets/Backcountry/Art/Models"
PREVIEW_PATH = ROOT / "Captures/blender_assets_preview.png"
OUT_DIR.mkdir(parents=True, exist_ok=True)
PREVIEW_PATH.parent.mkdir(parents=True, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_material(name: str, tex_albedo: str | None = None, tex_normal: str | None = None,
                  base_color=(0.5, 0.5, 0.5, 1.0), roughness=0.75, alpha_clip=False,
                  snow_mask: str | None = None):
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Base Color"].default_value = base_color
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    if tex_albedo and (TEX_DIR / tex_albedo).exists():
        img = bpy.data.images.load(str(TEX_DIR / tex_albedo), check_existing=True)
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        if snow_mask and (TEX_DIR / snow_mask).exists():
            # Blend snow tint on upward-facing foliage for accurate Blender preview
            s_img = bpy.data.images.load(str(TEX_DIR / snow_mask), check_existing=True)
            s_img.colorspace_settings.name = "Non-Color"
            s_tex = nt.nodes.new("ShaderNodeTexImage")
            s_tex.image = s_img
            geom = nt.nodes.new("ShaderNodeNewGeometry")
            sep = nt.nodes.new("ShaderNodeSeparateXYZ")
            nt.links.new(geom.outputs["Normal"], sep.inputs["Vector"])
            mul = nt.nodes.new("ShaderNodeMath")
            mul.operation = "MULTIPLY"
            nt.links.new(s_tex.outputs["Color"], mul.inputs[0])
            ramp = nt.nodes.new("ShaderNodeMapRange")
            ramp.inputs["From Min"].default_value = 0.05
            ramp.inputs["From Max"].default_value = 0.72
            nt.links.new(sep.outputs["Z"], ramp.inputs["Value"])
            nt.links.new(ramp.outputs["Result"], mul.inputs[1])
            mix = nt.nodes.new("ShaderNodeMix")
            mix.data_type = "RGBA"
            mix.inputs["B"].default_value = (0.90, 0.93, 0.97, 1.0)
            nt.links.new(mul.outputs["Value"], mix.inputs["Factor"])
            nt.links.new(tex.outputs["Color"], mix.inputs["A"])
            nt.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
        else:
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        if alpha_clip:
            nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])

    if tex_normal and (TEX_DIR / tex_normal).exists():
        n_img = bpy.data.images.load(str(TEX_DIR / tex_normal), check_existing=True)
        n_img.colorspace_settings.name = "Non-Color"
        n_tex = nt.nodes.new("ShaderNodeTexImage")
        n_tex.image = n_img
        nmap = nt.nodes.new("ShaderNodeNormalMap")
        nmap.inputs["Strength"].default_value = 0.85
        nt.links.new(n_tex.outputs["Color"], nmap.inputs["Color"])
        nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    return mat


def create_mesh_object(name: str, bm: bmesh.types.BMesh, materials: list,
                       custom_normals: list | None = None):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    for m in materials:
        mesh.materials.append(m)
    for poly in mesh.polygons:
        poly.use_smooth = True
    if custom_normals is not None and len(custom_normals) == len(mesh.loops):
        mesh.normals_split_custom_set(custom_normals)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def add_tapered_trunk(bm, uv_layer, col_layer, height, base_r, top_r, segments, rings,
                      lean_x, lean_y, bend, seed, mat_index=0, root_depth=1.25):
    rng = random.Random(seed)
    ring_verts = []
    for r in range(rings + 1):
        t = r / rings
        # Extend below z=0 so trunk never floats on steep alpine slopes
        z = -root_depth + t * (height + root_depth)
        tz = max(0.0, min(1.0, z / max(0.001, height)))
        rad = base_r * ((1.0 - tz) ** 0.82) + top_r * tz
        if z < 0.25:
            rad *= 1.0 + 0.35 * max(0.0, (0.25 - z) / (root_depth + 0.25))
        cx = lean_x * (tz ** 1.35) + math.sin(tz * math.pi * 1.4 + seed) * bend * tz
        cy = lean_y * (tz ** 1.35) + math.cos(tz * math.pi * 1.1 + seed) * bend * tz * 0.7
        row = []
        for s in range(segments):
            ang = s * 2.0 * math.pi / segments
            wob = 1.0 + 0.08 * math.sin(ang * 3.0 + r * 0.9 + seed)
            v = bm.verts.new((cx + math.cos(ang) * rad * wob,
                              cy + math.sin(ang) * rad * wob, z))
            row.append((v, s / segments, z * 0.45, tz))
        ring_verts.append(row)

    for r in range(rings):
        for s in range(segments):
            ns = (s + 1) % segments
            v00, u00, w00, tz0 = ring_verts[r][s]
            v01, u01, w01, _ = ring_verts[r][ns]
            v11, u11, w11, tz1 = ring_verts[r + 1][ns]
            v10, u10, w10, _ = ring_verts[r + 1][s]
            u_next = 1.0 if ns == 0 else u01
            f = bm.faces.new((v00, v01, v11, v10))
            f.material_index = mat_index
            uvs = [(u00, w00), (u_next, w01), (u_next, w11), (u00, w10)]
            tzs = [tz0, tz0, tz1, tz1]
            for loop, uv, tz_v in zip(f.loops, uvs, tzs):
                loop[uv_layer].uv = uv
                # R=flex (tiny on trunk), G=AO (darker near ground), B=snow(0), A=1
                loop[col_layer] = (0.08 * tz_v, 0.55 + 0.35 * tz_v, 0.0, 1.0)


def add_curved_bough_card(bm, uv_layer, col_layer, origin: Vector, direction_angle: float,
                          length: float, width: float, droop: float, arch: float,
                          pitch_deg: float, roll_deg: float, shade_var: float,
                          ao_inner: float, snow_weight: float, flex_scale: float,
                          subdivs_l=3, subdivs_w=2, mat_index=1):
    """Add a curved, natural snow-weighted 3D conifer bough card (not a flat quad!)."""
    rot_z = Matrix.Rotation(direction_angle, 3, "Z")
    rot_p = Matrix.Rotation(math.radians(pitch_deg), 3, "X")
    rot_r = Matrix.Rotation(math.radians(roll_deg), 3, "Y")
    basis = rot_z @ rot_p @ rot_r

    grid = []
    for il in range(subdivs_l + 1):
        vl = il / subdivs_l  # 0 at trunk attachment, 1 at outer needle tip
        row = []
        # Taper width gently toward base & tip while staying lush in the middle
        w_env = math.sin(max(0.12, vl) * math.pi * 0.85) * 0.45 + 0.55
        # Snow-weighted droop curve: arches gently, droops under snow, curls up slightly at tip
        z_curve = -droop * (vl ** 1.45) + arch * math.sin(vl * math.pi) + 0.08 * length * (vl ** 3)
        y_pos = vl * length
        for iw in range(subdivs_w + 1):
            ul = iw / subdivs_w  # 0 left edge, 0.5 spine, 1 right edge
            x_off = (ul - 0.5) * width * w_env
            # Subtle V-cup cross-section so bough catches light & snow volumetrically
            z_cup = -abs(ul - 0.5) * width * 0.16 * (0.4 + 0.6 * vl)
            local = Vector((x_off, y_pos, z_curve + z_cup))
            world = origin + basis @ local
            v = bm.verts.new(world)
            row.append((v, ul, vl))
        grid.append(row)

    for il in range(subdivs_l):
        for iw in range(subdivs_w):
            v00, u00, l00 = grid[il][iw]
            v01, u01, l01 = grid[il][iw + 1]
            v11, u11, l11 = grid[il + 1][iw + 1]
            v10, u10, l10 = grid[il + 1][iw]
            f = bm.faces.new((v00, v01, v11, v10))
            f.material_index = mat_index
            for loop, (u, l) in zip(f.loops, [(u00, l00), (u01, l01), (u11, l11), (u10, l10)]):
                # In our ConiferBranchAlbedo.png, base stem is at bottom (v=0), tip is at top (v=1)
                loop[uv_layer].uv = (u, l)
                flex = min(1.0, (0.15 + 0.85 * l) * flex_scale)
                ao = ao_inner + (1.0 - ao_inner) * (0.35 + 0.65 * l)
                snow = snow_weight * (0.45 + 0.55 * (1.0 - abs(u - 0.5) * 1.4)) * (1.0 - 0.25 * l)
                loop[col_layer] = (flex, max(0.25, min(1.0, ao)), max(0.0, min(1.0, snow)), shade_var)


def compute_conical_foliage_normals(bm, crown_center_z: float, height: float,
                                    trunk_mat_index=0, blend_outward=0.78):
    """Blend foliage card normals outward from tree spine for lush volumetric lighting."""
    bm.normal_update()
    loop_normals = []
    for f in bm.faces:
        for loop in f.loops:
            if f.material_index == trunk_mat_index:
                loop_normals.append(loop.vert.normal.normalized())
            else:
                p = loop.vert.co
                # Radial outward vector from tree center + gentle upward bias
                radial = Vector((p.x, p.y, (p.z - crown_center_z) * 0.42 + height * 0.16))
                if radial.length < 1e-4:
                    radial = Vector((0.0, 0.0, 1.0))
                else:
                    radial.normalize()
                # Blend geometric face normal with conical volume normal
                geom_n = f.normal.normalized()
                if geom_n.dot(radial) < 0:
                    geom_n = -geom_n
                n = geom_n.lerp(radial, blend_outward).normalized()
                loop_normals.append(n)
    return loop_normals


def build_conifer(name: str, lod: int, height: float, crown_base: float, max_radius: float,
                  trunk_r: float, whorls: int, boughs_per_whorl: int, droop_factor: float,
                  lean: tuple[float, float], bend: float, asymmetry: float,
                  snow_load: float, seed: int, mats: list):
    rng = random.Random(seed)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.new("Color")

    trunk_segs = 8 if lod == 0 else (6 if lod == 1 else 5)
    trunk_rings = 7 if lod == 0 else (4 if lod == 1 else 3)
    # Taper trunk cleanly into the spire so it never pokes out bare at top
    add_tapered_trunk(bm, uv_layer, col_layer, height * 0.90, trunk_r, trunk_r * 0.08,
                      trunk_segs, trunk_rings, lean[0], lean[1], bend, seed, mat_index=0)

    def spine_at(z):
        tz = max(0.0, min(1.0, z / max(0.001, height)))
        cx = lean[0] * (tz ** 1.35) + math.sin(tz * math.pi * 1.4 + seed) * bend * tz
        cy = lean[1] * (tz ** 1.35) + math.cos(tz * math.pi * 1.1 + seed) * bend * tz * 0.7
        return Vector((cx, cy, z))

    if lod < 2:
        w_count = whorls if lod == 0 else max(8, int(round(whorls * 0.60)))
        b_base = boughs_per_whorl if lod == 0 else max(4, int(round(boughs_per_whorl * 0.70)))
        sub_l = 2 if lod == 0 else 2
        sub_w = 2 if lod == 0 else 1
        size_boost = 1.0 if lod == 0 else 1.26

        golden = 2.39996323
        for w in range(w_count):
            t = w / max(1, w_count - 1)  # 0 bottom of crown, 1 apex
            # Pack whorls tighter in the upper crown so spire is lush and continuous
            z_t = t ** 0.88
            z = height * (crown_base + (0.96 - crown_base) * z_t)
            center = spine_at(z)

            # Full natural alpine spruce silhouette (broad draped lower skirt, conical lush spire)
            if t < 0.14:
                env = 0.80 + 0.20 * (t / 0.14)
            else:
                env = max(0.16, (1.0 - (t - 0.14) / 0.86) ** 0.78)
            tier_r = max(0.45, max_radius * env) * rng.uniform(0.88, 1.14)
            n_boughs = max(4, int(round(b_base * (1.0 - 0.32 * t))))
            phase = w * golden + rng.uniform(-0.32, 0.32)

            for b in range(n_boughs):
                ang = phase + b * (2.0 * math.pi / n_boughs) + rng.uniform(-0.22, 0.22)
                asym = 1.0 + asymmetry * math.cos(ang - 0.8)
                b_len = tier_r * asym * size_boost * rng.uniform(0.86, 1.18)
                # Wider overlapping bough fans so silhouette is lush with zero pancake gaps
                b_wid = b_len * (0.92 + 0.28 * (1.0 - t)) * size_boost * rng.uniform(0.90, 1.15)
                # Pronounced snow-weighted downward drape so eye-level camera sees full lush needles & snow!
                b_droop = b_len * droop_factor * (0.92 - 0.35 * t) * rng.uniform(0.85, 1.18)
                b_arch = b_len * 0.16 * rng.uniform(0.7, 1.25)
                # Steep downward snow-draped pitch (-32 to -12 deg) shows rich 3D volume from eye level!
                pitch = -34.0 * (1.0 - t) - 10.0 * t + rng.uniform(-7.0, 7.0)
                roll = rng.uniform(-26.0, 26.0)
                b_origin = center + Vector((math.cos(ang) * trunk_r * 0.22,
                                            math.sin(ang) * trunk_r * 0.22,
                                            rng.uniform(-0.16, 0.16) * (1.0 - 0.5 * t)))
                shade_var = rng.uniform(0.76, 1.0)
                ao_inner = 0.34 + 0.30 * t
                snow_w = snow_load * (0.72 + 0.34 * t) * rng.uniform(0.78, 1.14)
                add_curved_bough_card(
                    bm, uv_layer, col_layer, b_origin, ang, b_len, b_wid, b_droop, b_arch,
                    pitch, roll, shade_var, ao_inner, snow_w,
                    flex_scale=0.35 + 0.65 * t, subdivs_l=sub_l, subdivs_w=sub_w, mat_index=1
                )

            # Angled vertical-draped skirt/core filler cards eliminate see-through horizontal gaps
            if (lod == 0 and w % 2 == 0) or (lod == 1 and w % 3 == 0):
                n_fill = 4 if t < 0.65 else 3
                for b in range(n_fill):
                    ang = phase + (b + 0.5) * (2.0 * math.pi / n_fill) + rng.uniform(-0.18, 0.18)
                    f_len = tier_r * 0.88 * size_boost * rng.uniform(0.85, 1.12)
                    f_wid = f_len * 0.96
                    b_origin = center + Vector((0, 0, 0.15))
                    add_curved_bough_card(
                        bm, uv_layer, col_layer, b_origin, ang, f_len, f_wid,
                        f_len * 0.25, f_len * 0.12,
                        -50.0 + 18.0 * t, rng.uniform(-28.0, 28.0),
                        rng.uniform(0.64, 0.86), 0.30 + 0.26 * t, snow_load * (0.55 + 0.35 * t),
                        flex_scale=0.25 + 0.55 * t, subdivs_l=2, subdivs_w=1, mat_index=1
                    )

        # Dense snow-draped spire crown wrapping seamlessly over the upper 18% of the tree
        for tier_idx, (zt, rad_f, pitch_d) in enumerate([(0.82, 0.36, -24.0), (0.89, 0.25, -14.0), (0.94, 0.16, 18.0), (0.97, 0.10, 58.0)]):
            c_top = spine_at(height * zt)
            n_sp = 5 if tier_idx < 2 else (4 if lod == 0 else 3)
            for k in range(n_sp):
                ang = k * (2.0 * math.pi / n_sp) + tier_idx * 0.9 + rng.uniform(-0.2, 0.2)
                s_len = max(0.55, max_radius * rad_f) * size_boost
                add_curved_bough_card(
                    bm, uv_layer, col_layer, c_top, ang,
                    s_len, s_len * 0.95, s_len * 0.22, s_len * 0.10,
                    pitch_d, rng.uniform(-16, 16), rng.uniform(0.84, 1.0), 0.56 + 0.2 * tier_idx * 0.3,
                    snow_load * 1.08, flex_scale=0.95, subdivs_l=2 if lod == 0 else 1, subdivs_w=1, mat_index=1
                )
    else:
        # LOD2: Ultra-efficient crossed silhouette canopy (~70-90 tris) preserving exact volume & height
        z0 = height * crown_base
        z1 = height * 1.02
        c0 = spine_at(z0)
        c1 = spine_at(z1)
        for k in range(3):
            ang = k * (math.pi / 3.0)
            dx, dy = math.cos(ang), math.sin(ang)
            r0 = max_radius * 1.08
            r_mid = max_radius * 0.68
            zm = z0 + (z1 - z0) * 0.45
            cm = spine_at(zm)
            v_bl = bm.verts.new((c0.x - dx * r0, c0.y - dy * r0, z0))
            v_br = bm.verts.new((c0.x + dx * r0, c0.y + dy * r0, z0))
            v_ml = bm.verts.new((cm.x - dx * r_mid, cm.y - dy * r_mid, zm))
            v_mr = bm.verts.new((cm.x + dx * r_mid, cm.y + dy * r_mid, zm))
            v_tl = bm.verts.new((c1.x - dx * 0.12, c1.y - dy * 0.12, z1))
            v_tr = bm.verts.new((c1.x + dx * 0.12, c1.y + dy * 0.12, z1))
            for verts, uvs, cols in [
                ((v_bl, v_br, v_mr, v_ml), [(0, 0), (1, 0), (1, 0.48), (0, 0.48)], [0.52, 0.52, 0.72, 0.72]),
                ((v_ml, v_mr, v_tr, v_tl), [(0, 0.48), (1, 0.48), (1, 1.0), (0, 1.0)], [0.72, 0.72, 0.92, 0.92]),
            ]:
                f = bm.faces.new(verts)
                f.material_index = 1
                for loop, uv, ao in zip(f.loops, uvs, cols):
                    loop[uv_layer].uv = uv
                    loop[col_layer] = (uv[1] * 0.6, ao, snow_load * (0.65 + 0.35 * uv[1]), 0.9)
        for tier_t in (0.20, 0.48, 0.72):
            zt = z0 + (z1 - z0) * tier_t
            ct = spine_at(zt)
            rt = max_radius * (1.0 - tier_t * 0.72) * 0.98
            for b in range(4):
                ang = b * (math.pi * 0.5) + tier_t * 1.1
                add_curved_bough_card(
                    bm, uv_layer, col_layer, ct, ang, rt * 1.1, rt * 1.05,
                    rt * 0.30, 0.05, -24.0 + 12.0 * tier_t, 0.0,
                    0.9, 0.55, snow_load * 0.95, flex_scale=0.5, subdivs_l=1, subdivs_w=1, mat_index=1
                )

    custom_n = compute_conical_foliage_normals(bm, height * (0.5 * (1.0 + crown_base)), height)
    obj = create_mesh_object(f"{name}_LOD{lod}", bm, mats, custom_normals=custom_n)
    return obj


def build_alpine_rock(name: str, lod: int, scale: tuple[float, float, float],
                      seed: int, mat):
    """Fractured, angular alpine granite boulder/outcrop with buried slope skirt."""
    rng = random.Random(seed)
    bm = bmesh.new()
    subdiv = 3 if lod == 0 else 2
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)

    # Generate angular cleavage fracture planes
    planes = []
    for _ in range(9):
        n = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.6, 1.0))).normalized()
        d = rng.uniform(0.58, 0.95)
        planes.append((n, d))

    offset = Vector((seed * 7.13, seed * 3.71, seed * 11.29))
    uv_layer = bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.new("Color")

    for v in bm.verts:
        p = v.co.copy()
        # Flatten along fracture planes for sharp alpine granite cleavage
        for n, d in planes:
            proj = p.dot(n)
            if proj > d:
                p -= n * (proj - d) * 0.72
        # Multi-scale angular noise displacement
        n1 = noise.noise(p * 1.65 + offset)
        n2 = abs(noise.noise(p * 3.8 + offset * 1.7))
        disp = 1.0 + 0.24 * n1 - 0.14 * n2
        p *= disp
        # Apply non-uniform rock proportions
        p.x *= scale[0]
        p.y *= scale[1]
        # Extend bottom downward so boulders seat cleanly into steep terrain
        if p.z < -0.15:
            p.z = p.z * scale[2] * 1.35 - 0.45
        else:
            p.z *= scale[2]
        v.co = p

    bm.normal_update()
    # Triplanar-style UV unwrap + cavity/height vertex color AO
    for f in bm.faces:
        f.material_index = 0
        an = Vector((abs(f.normal.x), abs(f.normal.y), abs(f.normal.z)))
        for loop in f.loops:
            p = loop.vert.co
            if an.z >= an.x and an.z >= an.y:
                uv = (p.x * 0.28, p.y * 0.28)
            elif an.x >= an.y:
                uv = (p.y * 0.28, p.z * 0.28)
            else:
                uv = (p.x * 0.28, p.z * 0.28)
            loop[uv_layer].uv = uv
            ao = max(0.38, min(1.0, 0.55 + 0.45 * (p.z / max(0.5, scale[2]))))
            loop[col_layer] = (ao, ao, ao, 1.0)

    return create_mesh_object(f"{name}_LOD{lod}", bm, [mat])


def build_alpine_sign(name: str, mat):
    """Minimal weathered cedar alpine trail junction signpost."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.new("Color")

    def add_box(center, size, rot_z=0.0):
        m = Matrix.Translation(center) @ Matrix.Rotation(rot_z, 4, "Z") @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
        res = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
        verts = res["verts"]
        faces = [f for f in bm.faces if all(v in verts for v in f.verts)]
        for f in faces:
            f.material_index = 0
            an = Vector((abs(f.normal.x), abs(f.normal.y), abs(f.normal.z)))
            for loop in f.loops:
                p = loop.vert.co
                if an.z >= an.x and an.z >= an.y:
                    loop[uv_layer].uv = (p.x * 0.8, p.y * 0.8)
                elif an.x >= an.y:
                    loop[uv_layer].uv = (p.y * 0.8, p.z * 0.8)
                else:
                    loop[uv_layer].uv = (p.x * 0.8, p.z * 0.8)
                loop[col_layer] = (0.88, 0.88, 0.88, 1.0)

    # Sturdy timber post extending 0.7m into snow, standing 2.65m tall
    add_box((0.0, 0.0, 0.98), (0.16, 0.16, 3.35))
    # Upper angled directional sign blade
    add_box((0.36, 0.0, 2.28), (0.95, 0.06, 0.24), rot_z=0.04)
    # Lower cross blade pointing opposite direction
    add_box((-0.32, 0.0, 1.94), (0.86, 0.06, 0.22), rot_z=-0.06)
    # Small timber cap bevel on post top
    add_box((0.0, 0.0, 2.68), (0.20, 0.20, 0.05))
    bm.normal_update()
    return create_mesh_object(name, bm, [mat])


def export_fbx(obj, path: Path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    # Unity uses Y-up, -Z forward; Blender is Z-up. Apply transform cleanly so Unity receives upright meshes!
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
    """Render all generated assets side-by-side in crisp alpine daylight for visual QA."""
    scene = bpy.context.scene
    for eng in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE", "CYCLES"):
        try:
            scene.render.engine = eng
            break
        except TypeError:
            continue
    if scene.render.engine == "CYCLES":
        scene.cycles.samples = 32
        scene.cycles.use_denoising = True
    scene.render.resolution_x = 1600
    scene.render.resolution_y = 900
    scene.render.filepath = str(PREVIEW_PATH)
    scene.render.image_settings.file_format = "PNG"

    # Crisp sky world
    world = bpy.data.worlds.new("AlpinePreview")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs["Color"].default_value = (0.38, 0.56, 0.82, 1.0)
        bg.inputs["Strength"].default_value = 0.85

    # Ground snow plane
    bpy.ops.mesh.primitive_plane_add(size=120, location=(0, 0, 0))
    ground = bpy.context.active_object
    gmat = make_material("SnowPreview", base_color=(0.86, 0.90, 0.96, 1.0), roughness=0.55)
    ground.data.materials.append(gmat)

    # Arrange showcase assets in a neat readable row
    x_positions = [-17, -10.5, -4.5, 0.5, 5.2, 10.2, 16.5, 22.0]
    for obj, x in zip(objects, x_positions):
        obj.location = (x, 0, 0)

    # Warm crisp alpine sun
    sun_data = bpy.data.lights.new("Sun", type="SUN")
    sun_data.energy = 4.2
    sun_data.color = (1.0, 0.95, 0.86)
    sun = bpy.data.objects.new("Sun", sun_data)
    sun.rotation_euler = Euler((math.radians(56), math.radians(15), math.radians(-38)), "XYZ")
    bpy.context.collection.objects.link(sun)

    # Framing camera
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.lens = 42
    cam = bpy.data.objects.new("Cam", cam_data)
    cam.location = (2.0, -34.0, 7.2)
    direction = Vector((1.5, 0.0, 5.2)) - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    bpy.ops.render.render(write_still=True)
    print(f"Saved Blender visual QA showcase to {PREVIEW_PATH}")


def main():
    clear_scene()
    mat_bark = make_material("ConiferBark", "ConiferBarkAlbedo.png", "ConiferBarkNormal.png", roughness=0.92)
    mat_foliage = make_material("ConiferFoliage", "ConiferBranchAlbedo.png", "ConiferBranchNormal.png",
                                roughness=0.68, alpha_clip=True, snow_mask="ConiferBranchSnowMask.png")
    mat_rock = make_material("AlpineRock", "AlpineRockAlbedo.png", "AlpineRockNormal.png", roughness=0.84)
    mat_wood = make_material("AlpineWood", "WoodSignAlbedo.png", "WoodSignNormal.png", roughness=0.82)

    tree_specs = [
        # name, height, crown_base, max_r, trunk_r, whorls, boughs, droop, lean, bend, asym, snow, seed
        ("SpruceTall", 15.0, 0.08, 2.75, 0.24, 22, 7, 0.36, (0.22, -0.15), 0.16, 0.14, 0.95, 1101),
        ("SpruceBroad", 11.8, 0.07, 3.25, 0.25, 19, 8, 0.40, (-0.18, 0.20), 0.20, 0.18, 0.85, 1202),
        ("PineWindblown", 8.2, 0.18, 2.75, 0.23, 15, 6, 0.28, (0.68, 0.26), 0.42, 0.40, 0.65, 1303),
        ("FirSapling", 4.6, 0.05, 1.65, 0.11, 13, 6, 0.32, (0.08, -0.06), 0.08, 0.12, 1.00, 1404),
    ]

    showcase_objs = []
    for name, h, cb, mr, tr, wh, bp, dr, lean, bend, asym, sn, seed in tree_specs:
        for lod in (0, 1, 2):
            obj = build_conifer(name, lod, h, cb, mr, tr, wh, bp, dr, lean, bend, asym, sn, seed,
                                [mat_bark, mat_foliage])
            export_fbx(obj, OUT_DIR / f"{name}_LOD{lod}.fbx")
            if lod == 0:
                showcase_objs.append(obj)
            else:
                obj.hide_render = True
                obj.hide_viewport = True

    rock_specs = [
        ("AlpineBoulderA", (1.65, 1.35, 1.05), 2101),
        ("AlpineBoulderB", (2.45, 1.55, 1.25), 2202),
        ("AlpineOutcrop", (4.60, 2.80, 2.75), 2303),
    ]
    for name, scale, seed in rock_specs:
        for lod in (0, 1):
            obj = build_alpine_rock(name, lod, scale, seed, mat_rock)
            export_fbx(obj, OUT_DIR / f"{name}_LOD{lod}.fbx")
            if lod == 0:
                showcase_objs.append(obj)
            else:
                obj.hide_render = True
                obj.hide_viewport = True

    sign = build_alpine_sign("AlpineSign", mat_wood)
    export_fbx(sign, OUT_DIR / "AlpineSign.fbx")
    showcase_objs.append(sign)

    render_showcase(showcase_objs)


if __name__ == "__main__":
    main()
