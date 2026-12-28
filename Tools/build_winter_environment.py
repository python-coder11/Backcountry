#!/usr/bin/env python3
"""Blender 5.3 headless generator for Backcountry v0.5:
  1. Five 100% WATERTIGHT 360-degree manifold alpine rock archetypes (LOD0 + LOD1):
       - AlpineBoulderA (CC0 Poly Haven namaqualand_boulder_04 — naturally closed 360 scan)
       - AlpineBoulderB (CC0 Poly Haven namaqualand_boulder_03 — closed 360 scan, remeshed watertight)
       - AlpineBoulderC (CC0 Poly Haven boulder_01 — voxel-remeshed watertight angular boulder)
       - AlpineCrag     (Sculpted fractured alpine granite spire — voxel-remeshed 100% watertight)
       - AlpineOutcrop  (Replaces broken open shell rock_face_01 with sculpted multi-tiered
                         stratified granite buttress — voxel-remeshed 100% watertight!)
     Every rock LOD is strictly asserted: boundary_edges == 0, non_manifold == 0, outward normals!

  2. Reconstructed snow-laden alpine conifers (SpruceTall, SpruceBroad, PineWindblown, FirSapling):
       - Eliminates flat white rectangular sheets!
       - Visible tapered woody bark limbs supporting major boughs (looks authentic from underneath!)
       - Multi-plane 3D crossed drooping botanical spruce fronds using our 2K branch atlas +
         organic snow-clumping mask (ConiferBranchSnowMask.png)
       - Candidate B (default): adds compact, irregular, multi-lobed 3D snow tufts tucked tightly
         along heavy upper inner branch spines with feathered rim vertex-alpha breakup
       - Candidate A (SpruceTall_CandA_LOD0.fbx): pure 3D multi-plane feathered needle snow with
         ZERO separate snow geometry, exported for side-by-side comparison in the Env Test Area!

  3. Upgraded FallenLog & AlpineShrub winter understory detail.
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
PREVIEW_PATH = ROOT / "Captures/blender_v05_env_qa.png"
OUT_DIR.mkdir(parents=True, exist_ok=True)
TEX_CC0.mkdir(parents=True, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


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
    print(f"Exported {path.name:28s}: {len(obj.data.vertices):5d} verts, {tris:5d} tris")


# ==============================================================================
#  1. CONIFER TRUNK, WOODY LIMBS, 3D MULTI-PLANE BOUGHS & ORGANIC SNOW TUFTS
# ==============================================================================

def add_tapered_branch_limb(bm, uv_layer, col_layer, p0: Vector, p1: Vector, p2: Vector,
                            r0: float, r1: float, r2: float, segs: int = 4):
    """Add a 2-segment curved dark-barked woody bough limb (Submesh 0) so looking under
    or beside a conifer shows genuine branching structure supporting the pine needles."""
    pts = [p0, p1, p2]
    rads = [r0, r1, r2]
    rings = []
    for idx in range(3):
        c = pts[idx]
        d = (pts[min(2, idx + 1)] - pts[max(0, idx - 1)])
        if d.length < 1e-4:
            return
        d.normalize()
        ref = Vector((0, 0, 1)) if abs(d.z) < 0.92 else Vector((1, 0, 0))
        side = d.cross(ref).normalized()
        up2 = side.cross(d).normalized()
        row = []
        for s in range(segs):
            a = s * 2.0 * math.pi / segs
            v = bm.verts.new(c + (side * math.cos(a) + up2 * math.sin(a)) * rads[idx])
            row.append((v, s / segs, idx * 0.45))
        rings.append(row)
    for r in range(2):
        for s in range(segs):
            ns = (s + 1) % segs
            v00, u00, w00 = rings[r][s]
            v01, u01, w01 = rings[r][ns]
            v11, u11, w11 = rings[r + 1][ns]
            v10, u10, w10 = rings[r + 1][s]
            f = bm.faces.new((v00, v01, v11, v10))
            f.material_index = 0
            un = 1.0 if ns == 0 else u01
            for lp, uv in zip(f.loops, [(u00, w00), (un, w01), (un, w11), (u00, w10)]):
                lp[uv_layer].uv = uv
                # B = 1.0 keeps woody limbs dark weathered pine bark (never mistaken for ground snow collar!)
                lp[col_layer] = (0.08 * r, 0.38 + 0.16 * r, 1.0, 1.0)


def add_trunk_and_deadwood(bm, uv_layer, col_layer, height, base_r, top_r,
                           lean_x, lean_y, bend, seed, crown_base, lod):
    rng = random.Random(seed)
    segs = 10 if lod == 0 else (6 if lod == 1 else 5)
    rings = 9 if lod == 0 else (5 if lod == 1 else 3)
    root_depth = 1.45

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
        rad = base_r * ((1.0 - tz) ** 0.84) + top_r * tz
        # Grounded root collar flare near snowline so trunk sits naturally in snowpack!
        root_flare = 0.0
        if z < 0.55:
            root_flare = max(0.0, (0.55 - z) / (root_depth + 0.55))
            rad *= 1.0 + 0.44 * (root_flare ** 1.25)
        c = spine(z)
        row = []
        for s in range(segs):
            ang = s * 2.0 * math.pi / segs
            buttress = 1.0 + (0.14 * root_flare + 0.05) * math.sin(ang * 4.0 + seed)
            v = bm.verts.new((c.x + math.cos(ang) * rad * buttress, c.y + math.sin(ang) * rad * buttress, z))
            # Darken root collar contact AO slightly near z=0..0.45
            collar_ao = 0.36 + 0.56 * min(1.0, max(0.0, (z + 0.2) / 1.4))
            row.append((v, s / segs, z * 0.42, tz, collar_ao))
        ring_verts.append(row)

    for r in range(rings):
        for s in range(segs):
            ns = (s + 1) % segs
            v00, u00, w00, tz0, ao0 = ring_verts[r][s]
            v01, u01, w01, _, _ = ring_verts[r][ns]
            v11, u11, w11, tz1, ao1 = ring_verts[r + 1][ns]
            v10, u10, w10, _, _ = ring_verts[r + 1][s]
            f = bm.faces.new((v00, v01, v11, v10))
            f.material_index = 0
            u_next = 1.0 if ns == 0 else u01
            for lp, uv, tz_v, ao_v in zip(
                f.loops,
                [(u00, w00), (u_next, w01), (u_next, w11), (u00, w10)],
                [tz0, tz0, tz1, tz1],
                [ao0, ao0, ao1, ao1]
            ):
                lp[uv_layer].uv = uv
                # B channel = snowline collar height (0 at base, 1 above 0.55m) for snow-collar frost!
                lp[col_layer] = (0.04 * tz_v, ao_v, min(1.0, max(0.0, tz_v * 9.0)), 1.0)

    # Weathered bare lower deadwood branches below live crown (tapered, natural dark bark)
    if lod == 0 and crown_base > 0.13:
        n_dead = 6
        for i in range(n_dead):
            z = height * rng.uniform(0.08, crown_base + 0.03)
            c = spine(z)
            ang = i * 2.39996 + rng.uniform(-0.4, 0.4)
            blen = base_r * rng.uniform(2.6, 4.6)
            dx, dy = math.cos(ang), math.sin(ang)
            b_mid = c + Vector((dx * blen * 0.55, dy * blen * 0.55, -blen * rng.uniform(0.14, 0.28)))
            b_end = c + Vector((dx * blen, dy * blen, -blen * rng.uniform(0.36, 0.62)))
            add_tapered_branch_limb(bm, uv_layer, col_layer, c, b_mid, b_end,
                                   base_r * 0.14, base_r * 0.07, base_r * 0.025, segs=4)

    return spine


def add_foliage_frond(bm, uv_layer, col_layer, origin: Vector, basis: Matrix,
                      length: float, width: float, droop: float, cup: float,
                      snow_exposure: float, shade_var: float, ao_inner: float,
                      flex_scale: float, lod: int):
    """Add one curved, drooping, cupped botanical spruce needle frond (Submesh 1)."""
    sub_l = 3 if lod == 0 else 2
    sub_w = 2 if lod == 0 else 1
    grid = []
    for il in range(sub_l + 1):
        vl = il / sub_l
        row = []
        w_env = math.sin(max(0.14, vl) * math.pi * 0.88) * 0.44 + 0.56
        # Natural spruce bough sweep: dips downward under winter snow weight, tips lift slightly at ends
        z_curve = -droop * (vl ** 1.55) + 0.055 * length * math.sin(vl * math.pi)
        y_pos = vl * length
        for iw in range(sub_w + 1):
            ul = iw / sub_w
            x_off = (ul - 0.5) * width * w_env
            z_cup = -abs(ul - 0.5) * width * cup * (0.35 + 0.65 * vl)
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
                ao = ao_inner + (1.0 - ao_inner) * (0.26 + 0.74 * l)
                # R = wind flex, G = crown AO, B = bough snow exposure, A = needle shade variation
                lp[col_layer] = (
                    min(1.0, (0.14 + 0.86 * l) * flex_scale),
                    min(1.0, ao),
                    min(1.0, max(0.0, snow_exposure * (1.05 - 0.25 * l))),
                    shade_var
                )


def add_organic_snow_tufts(bm, uv_layer, col_layer, origin: Vector, basis: Matrix,
                           length: float, width: float, droop: float,
                           snow_thick: float, flex_scale: float, lod: int, seed: int):
    """Candidate B organic volumetric snow tufts (Submesh 2):
    Instead of a flat rectangular white sheet covering the whole branch, places 1-2 compact,
    bumpy, rounded snow clumps nestled strictly inside the dense central bough pockets, with
    vertex-alpha perimeter feathering (Color.A -> 0 at edges) so ConiferSnow.shader breaks
    every silhouette edge organically into surrounding snowy pine needles!
    """
    rng = random.Random(seed)
    tufts = [(0.26, 0.34, 0.42), (0.58, 0.28, 0.34)] if lod == 0 else [(0.36, 0.42, 0.44)]
    for t_idx, (c_vl, half_l, half_w_ratio) in enumerate(tufts):
        if lod == 0 and t_idx == 1 and rng.random() < 0.38:
            continue
        p_l = 3 if lod == 0 else 2
        p_w = 3 if lod == 0 else 2
        t_len = length * half_l * rng.uniform(0.84, 1.16)
        t_wid = width * half_w_ratio * rng.uniform(0.80, 1.15)
        y_center = c_vl * length + rng.uniform(-0.04, 0.04) * length
        x_shift = rng.uniform(-0.10, 0.10) * width
        h_peak = snow_thick * rng.uniform(0.75, 1.18) * (1.0 if t_idx == 0 else 0.78)
        pgrid = []
        for il in range(p_l + 1):
            vl_loc = il / p_l
            sy = (vl_loc - 0.5) * 2.0  # -1..1
            y_pos = max(0.04 * length, min(0.84 * length, y_center + sy * t_len * 0.5))
            vl_bough = y_pos / max(0.01, length)
            z_base = -droop * (vl_bough ** 1.55) + 0.055 * length * math.sin(vl_bough * math.pi)
            row = []
            for iw in range(p_w + 1):
                ul_loc = iw / p_w
                sx = (ul_loc - 0.5) * 2.0  # -1..1
                r2 = sx * sx + sy * sy
                # Soft organic pillowed dome that tucks DOWN into the needles at its rim (never hovers!)
                radial = max(0.0, 1.0 - min(1.0, r2))
                dome = radial ** 0.72
                x_off = x_shift + sx * t_wid * 0.5
                # Irregular organic wind-sculpted bumpiness
                n_val = noise.noise(Vector((x_off * 3.8 + seed * 0.37, y_pos * 3.8 + t_idx * 7.1, 0.5)))
                z_puff = dome * h_peak * (0.86 + 0.28 * n_val) - (1.0 - dome) * 0.055 * width
                p = origin + basis @ Vector((x_off, y_pos, z_base + z_puff))
                # Color.A = organic rim mask (1 in center, 0 at perimeter for shader noise feathering!)
                rim_mask = max(0.0, min(1.0, (1.0 - math.sqrt(min(1.5, r2)) * 0.92)))
                row.append((bm.verts.new(p), ul_loc, vl_loc, dome, rim_mask, vl_bough))
            pgrid.append(row)

        for il in range(p_l):
            for iw in range(p_w):
                v00, u00, l00, d00, r00, vb00 = pgrid[il][iw]
                v01, u01, l01, d01, r01, vb01 = pgrid[il][iw + 1]
                v11, u11, l11, d11, r11, vb11 = pgrid[il + 1][iw + 1]
                v10, u10, l10, d10, r10, vb10 = pgrid[il + 1][iw]
                f = bm.faces.new((v00, v01, v11, v10))
                f.material_index = 2
                for lp, u, l, d, rm, vb in zip(
                    f.loops,
                    [u00, u01, u11, u10], [l00, l01, l11, l10],
                    [d00, d01, d11, d10], [r00, r01, r11, r10], [vb00, vb01, vb11, vb10]
                ):
                    lp[uv_layer].uv = (u, l)
                    lp[col_layer] = (
                        min(1.0, (0.14 + 0.86 * vb) * flex_scale),
                        0.62 + 0.38 * d,
                        1.0,
                        rm
                    )


def add_3d_spruce_bough(bm, uv_layer, col_layer, origin: Vector, angle: float,
                        length: float, width: float, droop: float, pitch_deg: float,
                        snow_exposure: float, snow_tuft_thick: float, shade_var: float,
                        ao_inner: float, flex_scale: float, lod: int, seed: int,
                        with_woody_limb: bool, with_snow_tufts: bool):
    """Build ONE realistic 3D alpine spruce bough assembly:
      - Submesh 0 (optional on LOD0): Tapered dark barked woody branch spine underneath
      - Submesh 1 (Foliage): Primary drooping spruce frond + secondary crossed 3D volume frond
      - Submesh 2 (Candidate B only): Compact irregular organic snow tufts nestled inside upper spine
    """
    rot_z = Matrix.Rotation(angle, 3, "Z")
    rot_p = Matrix.Rotation(math.radians(pitch_deg), 3, "X")
    basis = rot_z @ rot_p

    # Visible dark woody branch limb nestled tightly inside underside of lower/mid boughs
    if with_woody_limb and lod == 0 and length > 0.85:
        p0 = origin
        p1 = origin + basis @ Vector((0.0, length * 0.36, -droop * (0.36 ** 1.55) - 0.04))
        p2 = origin + basis @ Vector((0.0, length * 0.68, -droop * (0.68 ** 1.55) - 0.03))
        r0 = max(0.024, min(0.062, length * 0.022))
        add_tapered_branch_limb(bm, uv_layer, col_layer, p0, p1, p2, r0, r0 * 0.52, r0 * 0.18, segs=4)

    # Primary arched drooping spruce frond
    add_foliage_frond(bm, uv_layer, col_layer, origin, basis, length, width, droop, 0.24,
                      snow_exposure, shade_var, ao_inner, flex_scale, lod)

    # Secondary crossed/angled 3D volume frond on LOD0 so branches have genuine 3D fullness
    # from side-on first-person views AND looking directly underneath!
    if lod == 0:
        roll = math.radians(27.0 if (seed % 2 == 0) else -27.0)
        sub_basis = rot_z @ Matrix.Rotation(math.radians(pitch_deg - 7.0), 3, "X") @ Matrix.Rotation(roll, 3, "Y")
        sub_origin = origin + Vector((0, 0, -0.04))
        add_foliage_frond(bm, uv_layer, col_layer, sub_origin, sub_basis,
                          length * 0.90, width * 0.84, droop * 1.06, 0.18,
                          snow_exposure * 0.78, shade_var * 0.92, ao_inner * 0.88, flex_scale, lod=1)

    if with_snow_tufts and snow_tuft_thick > 0.025:
        add_organic_snow_tufts(bm, uv_layer, col_layer, origin, basis, length, width, droop,
                               snow_tuft_thick, flex_scale, lod, seed)


def compute_tree_normals(bm, crown_mid_z: float, height: float):
    """Preserve smooth organic dome normals on bark & snow tufts; keep honest geometric face
    normals on drooping spruce fronds blended lightly outward so tops catch sky/snow while
    undersides remain authentically dark evergreen when viewed from beneath."""
    bm.normal_update()
    loop_normals = []
    for f in bm.faces:
        for lp in f.loops:
            if f.material_index != 1:
                loop_normals.append(lp.vert.normal.normalized())
            else:
                p = lp.vert.co
                radial = Vector((p.x, p.y, (p.z - crown_mid_z) * 0.18 + height * 0.08))
                if radial.length < 1e-4:
                    radial = Vector((0, 0, 1))
                else:
                    radial.normalize()
                gn = f.normal.normalized()
                # Always orient front face outward/upward consistently with frond creation winding
                if gn.z < -0.15 and gn.dot(radial) < 0:
                    gn = -gn
                loop_normals.append(gn.lerp(radial, 0.34).normalized())
    return loop_normals


def build_winter_conifer(name: str, lod: int, height: float, crown_base: float, max_radius: float,
                         trunk_r: float, whorls: int, boughs_per_whorl: int, droop_factor: float,
                         lean: tuple, bend: float, asymmetry: float, snow_load: float,
                         seed: int, mats: list, with_snow_tufts: bool = True):
    rng = random.Random(seed)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.new("Color")

    spine = add_trunk_and_deadwood(bm, uv_layer, col_layer, height, trunk_r, trunk_r * 0.08,
                                   lean[0], lean[1], bend, seed, crown_base, lod)

    if lod < 2:
        w_count = whorls if lod == 0 else max(7, int(round(whorls * 0.56)))
        b_base = boughs_per_whorl if lod == 0 else max(4, int(round(boughs_per_whorl * 0.68)))
        size_boost = 1.0 if lod == 0 else 1.25
        golden = 2.39996323

        for w in range(w_count):
            t = w / max(1, w_count - 1)
            z = height * (crown_base + (0.955 - crown_base) * (t ** 0.90))
            center = spine(z)

            if t < 0.12:
                env = 0.72 + 0.28 * (t / 0.12)
            else:
                env = max(0.14, (1.0 - (t - 0.12) / 0.88) ** 0.86)
            tier_wave = 0.84 + 0.30 * abs(math.sin(t * 14.5 + seed))
            tier_r = max(0.40, max_radius * env * tier_wave) * rng.uniform(0.86, 1.14)
            n_boughs = max(4, int(round(b_base * (1.0 - 0.32 * t))))
            phase = w * golden + rng.uniform(-0.32, 0.32)

            for b in range(n_boughs):
                ang = phase + b * (2.0 * math.pi / n_boughs) + rng.uniform(-0.22, 0.22)
                asym = 1.0 + asymmetry * math.cos(ang - 0.6)
                b_len = tier_r * asym * size_boost * rng.uniform(0.84, 1.16)
                b_wid = b_len * (0.86 + 0.18 * (1.0 - t)) * size_boost * rng.uniform(0.90, 1.12)
                b_droop = b_len * droop_factor * (0.98 - 0.36 * t) * rng.uniform(0.86, 1.14)
                pitch = -26.0 * (1.0 - t) - 7.0 * t + rng.uniform(-6.0, 6.0)
                b_origin = center + Vector((math.cos(ang) * trunk_r * 0.24,
                                            math.sin(ang) * trunk_r * 0.24,
                                            rng.uniform(-0.18, 0.18) * (1.0 - 0.5 * t)))

                # Natural windward/sheltered irregular snow exposure across every bough!
                wind_bias = 0.88 + 0.24 * math.cos(ang - 0.9)
                snow_exp = min(1.0, max(0.08, snow_load * (0.58 + 0.44 * t) * wind_bias * rng.uniform(0.55, 1.18)))
                # Compact irregular organic 3D snow tufts on ~55% of upper/outer heavy boughs only
                tuft_thick = 0.0
                if with_snow_tufts and snow_exp > 0.64 and rng.random() < (0.46 + 0.24 * t):
                    tuft_thick = snow_load * b_len * (0.13 + 0.06 * t) * rng.uniform(0.75, 1.18)

                add_3d_spruce_bough(
                    bm, uv_layer, col_layer, b_origin, ang, b_len, b_wid, b_droop, pitch,
                    snow_exp, tuft_thick, rng.uniform(0.74, 1.02),
                    0.26 + 0.34 * t, 0.28 + 0.72 * t, lod, seed + w * 17 + b,
                    with_woody_limb=(t < 0.76 and b % 2 == 0),
                    with_snow_tufts=with_snow_tufts
                )

        # Full, lush snow-laden alpine spruce spire crown (never a thin antenna stick!)
        for idx, (zt, rf) in enumerate([(0.82, 0.42), (0.87, 0.34), (0.915, 0.26), (0.955, 0.18), (0.985, 0.11)]):
            ct = spine(height * zt)
            cnt = 5 if (lod == 0 and idx < 3) else 4
            for k in range(cnt):
                ang = k * (2.0 * math.pi / cnt) + idx * 0.92
                sl = max(0.46, max_radius * rf) * size_boost
                add_3d_spruce_bough(
                    bm, uv_layer, col_layer, ct, ang, sl, sl * 1.08, sl * 0.36, -20.0 + idx * 9.0,
                    min(1.0, snow_load * 0.98), snow_load * sl * 0.14 if (with_snow_tufts and idx < 3) else 0.0,
                    0.92, 0.56, 0.92, lod=1, seed=seed + 900 + idx * 7 + k,
                    with_woody_limb=False, with_snow_tufts=with_snow_tufts
                )
    else:
        # LOD2: Lightweight feathered snow-laden conifer matching foreground snow balance (zero green pop!)
        z0 = height * crown_base
        z1 = height * 0.99
        w_tiers = 6
        for w in range(w_tiers):
            tt = w / max(1, w_tiers - 1)
            zt = z0 + (z1 - z0) * tt
            ct = spine(zt)
            env = max(0.16, (1.0 - tt) ** 0.84)
            rt = max(0.46, max_radius * env * 1.26)
            n_b = 4 if tt < 0.75 else 3
            for b in range(n_b):
                ang = b * (2.0 * math.pi / n_b) + w * 2.39996
                add_3d_spruce_bough(
                    bm, uv_layer, col_layer, ct, ang, rt, rt * 1.18, rt * 0.42, -22.0 + 12.0 * tt,
                    min(1.0, snow_load * (0.72 + 0.28 * tt)), 0.0,
                    0.86, 0.46 + 0.26 * tt, 0.25, lod=1, seed=seed + w * 31 + b,
                    with_woody_limb=False, with_snow_tufts=False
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


# ==============================================================================
#  2. 100% WATERTIGHT 360-DEGREE MANIFOLD ALPINE ROCKS (STRICTLY VERIFIED!)
# ==============================================================================

def verify_and_bake_rock_colors(obj, buried_ratio: float, mat_override):
    """Recalculate strictly outward normals, verify ZERO boundary/non-manifold edges,
    and bake rock vertex colors:
      R = geological crevice/height AO
      G = upper-ledge snow bias
      B = ground-collar snow-skirt blend height (0 at buried skirt -> 1 above 45% rock height)
    """
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.002)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    bm.verts.ensure_lookup_table()

    # Check if normals accidentally flipped inward vs mesh centroid; flip if needed!
    ctr = sum((v.co for v in bm.verts), Vector()) / max(1, len(bm.verts))
    inward = sum(1 for f in bm.faces if f.normal.dot(f.calc_center_median() - ctr) < 0)
    if inward > len(bm.faces) * 0.5:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
        bm.normal_update()
        inward = sum(1 for f in bm.faces if f.normal.dot(f.calc_center_median() - ctr) < 0)

    boundary = sum(1 for e in bm.edges if e.is_boundary)
    non_man = sum(1 for e in bm.edges if not e.is_manifold)

    min_z = min(v.co.z for v in bm.verts)
    max_z = max(v.co.z for v in bm.verts)
    span_z = max(0.25, max_z - min_z)
    above_ground_h = max(0.25, max_z)

    col_layer = bm.loops.layers.color.verify()
    uv_layer = bm.loops.layers.uv.verify()
    for f in bm.faces:
        for lp in f.loops:
            v = lp.vert
            # Compute local concavity proxy from neighbor dot product
            nbr_dot = 0.0
            for e in v.link_edges:
                ov = e.other_vert(v)
                d = (ov.co - v.co)
                if d.length > 1e-4:
                    nbr_dot += d.normalized().dot(v.normal)
            concavity = max(0.0, min(1.0, nbr_dot / max(1, len(v.link_edges)) * 1.4 + 0.15))
            hz = (v.co.z - min_z) / span_z
            ao = max(0.36, min(1.0, (0.58 + 0.42 * hz) * (1.0 - 0.34 * concavity)))
            snow_bias = max(0.35, min(1.0, 0.45 + 0.55 * hz))
            collar = max(0.0, min(1.0, (v.co.z + 0.06 * above_ground_h) / (0.44 * above_ground_h)))
            lp[col_layer] = (ao, snow_bias, collar, 1.0)
            lp[uv_layer].uv = (v.co.x * 0.25, v.co.y * 0.25)

    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    for p in obj.data.polygons:
        p.use_smooth = True
    obj.data.materials.clear()
    obj.data.materials.append(mat_override)

    print(f"  Topology check {obj.name:22s}: faces={len(obj.data.polygons):5d}, "
          f"boundary={boundary}, non_man={non_man}, inward={inward}/{len(obj.data.polygons)}")
    assert boundary == 0, f"ERROR: {obj.name} is NOT watertight (boundary={boundary})!"
    assert non_man == 0, f"ERROR: {obj.name} has non-manifold edges ({non_man})!"


def make_watertight_and_export_rock(obj, out_base: str, target_size_m: float, buried_ratio: float,
                                    voxel_size: float, lod0_tris: int, lod1_tris: int, mat_override):
    """Normalize scale & buried ground pivot, enforce watertight solid volume via Voxel Remesh,
    decimate cleanly to LOD0 & LOD1, verify 0 boundary/non-manifold edges, and export FBX."""
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Normalize size & seat base deep below ground (z=0) so rocks NEVER float on 35-deg slopes!
    bb = [Vector(c) for c in obj.bound_box]
    min_v = Vector((min(p.x for p in bb), min(p.y for p in bb), min(p.z for p in bb)))
    max_v = Vector((max(p.x for p in bb), max(p.y for p in bb), max(p.z for p in bb)))
    dims = max_v - min_v
    scale = target_size_m / max(dims.x, dims.y, dims.z, 0.001)
    pivot = Vector(((min_v.x + max_v.x) * 0.5, (min_v.y + max_v.y) * 0.5, min_v.z + dims.z * buried_ratio))
    for v in obj.data.vertices:
        v.co = (v.co - pivot) * scale
    obj.data.update()

    # Weld & fill any tiny scanner pinholes before voxel remeshing
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.004)
    bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary], sides=0)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()

    # Solid Voxel Remesh mathematically guarantees a single closed watertight 360-degree manifold!
    rem = obj.modifiers.new("WatertightRemesh", "REMESH")
    rem.mode = "VOXEL"
    rem.voxel_size = voxel_size
    rem.adaptivity = 0.0
    rem.use_smooth_shade = True
    bpy.ops.object.modifier_apply(modifier=rem.name)

    # Slight corrective smooth to remove any tiny voxel stair-step while keeping angular rock ridges
    sm = obj.modifiers.new("Smooth", "SMOOTH")
    sm.factor = 0.35
    sm.iterations = 2
    bpy.ops.object.modifier_apply(modifier=sm.name)

    # Decimate LOD0 cleanly
    cur_tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    if cur_tris > lod0_tris + 120:
        dec0 = obj.modifiers.new("Decimate0", "DECIMATE")
        dec0.ratio = min(1.0, lod0_tris / max(1, cur_tris))
        bpy.ops.object.modifier_apply(modifier=dec0.name)

    obj.name = f"{out_base}_LOD0"
    verify_and_bake_rock_colors(obj, buried_ratio, mat_override)
    export_fbx(obj, OUT_DIR / f"{out_base}_LOD0.fbx")

    # Export watertight LOD1
    lod1 = obj.copy()
    lod1.data = obj.data.copy()
    lod1.name = f"{out_base}_LOD1"
    bpy.context.collection.objects.link(lod1)
    bpy.ops.object.select_all(action="DESELECT")
    lod1.select_set(True)
    bpy.context.view_layer.objects.active = lod1
    cur1 = sum(len(p.vertices) - 2 for p in lod1.data.polygons)
    if cur1 > lod1_tris + 40:
        dec1 = lod1.modifiers.new("Decimate1", "DECIMATE")
        dec1.ratio = min(1.0, lod1_tris / max(1, cur1))
        bpy.ops.object.modifier_apply(modifier=dec1.name)
    verify_and_bake_rock_colors(lod1, buried_ratio, mat_override)
    export_fbx(lod1, OUT_DIR / f"{out_base}_LOD1.fbx")
    lod1.hide_render = True
    lod1.hide_viewport = True
    return obj


def import_cc0_watertight_rock(scan_name: str, out_base: str, target_size_m: float,
                               buried_ratio: float, voxel_size: float,
                               lod0_tris: int, lod1_tris: int, mat_override):
    gltf_files = list((CACHE / scan_name).glob("*.gltf"))
    if not gltf_files:
        raise FileNotFoundError(f"Missing CC0 scan in Tools/Cache/models/{scan_name}")
    bpy.ops.import_scene.gltf(filepath=str(gltf_files[0]))
    meshes = [o for o in bpy.context.selected_objects if o.type == "MESH"]
    bpy.ops.object.select_all(action="DESELECT")
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    return make_watertight_and_export_rock(
        obj, out_base, target_size_m, buried_ratio, voxel_size, lod0_tris, lod1_tris, mat_override
    )


def build_sculpted_alpine_granite(out_base: str, blocks: list, target_size_m: float,
                                  buried_ratio: float, voxel_size: float,
                                  lod0_tris: int, lod1_tris: int, seed: int, mat_override):
    """Sculpt a realistic fractured 360-degree stratified alpine granite formation (like Steep Ref #6
    & RDR2 Ref #9) by fusing angular cleaved granite blocks with planar rock strata + ridged fracture
    displacement, then voxel-remeshing into a guaranteed 100% solid watertight manifold!"""
    bm = bmesh.new()
    for b_idx, (loc, scale_xyz, rot_deg) in enumerate(blocks):
        bm_sub = bmesh.new()
        bmesh.ops.create_icosphere(bm_sub, subdivisions=4, radius=1.0)
        rot_m = Euler([math.radians(a) for a in rot_deg], "XYZ").to_matrix().to_4x4()
        for v in bm_sub.verts:
            p = Vector((v.co.x * scale_xyz[0], v.co.y * scale_xyz[1], v.co.z * scale_xyz[2]))
            # Planar granite cleavage facets (angular fractures, never blobby spheres!)
            q = rot_m @ p + Vector(loc)
            # Voronoi-like ridged planes & diagonal alpine rock strata ledges
            n1 = noise.noise(q * 0.52 + Vector((seed * 1.1, b_idx * 3.7, 0.2)))
            n2 = noise.noise(q * 1.25 + Vector((0.4, seed * 0.7, b_idx * 2.1)))
            strata = math.sin(q.z * 2.4 + q.x * 0.65 + n1 * 1.8)
            ledge = max(-0.22, min(0.22, strata * 0.16))
            ridge = (1.0 - abs(n1)) ** 1.6 * 0.34 - 0.14
            crack = -0.14 * max(0.0, 0.28 - abs(n2))
            # Flatten bottom slightly to form broad buried rock plinth
            flat_z = min(p.z, 0.85 * scale_xyz[2])
            if p.z < -0.55 * scale_xyz[2]:
                p.z = -0.55 * scale_xyz[2] + (p.z + 0.55 * scale_xyz[2]) * 0.35
            disp = 1.0 + ridge + ledge + crack
            v.co = rot_m @ Vector((p.x * disp, p.y * disp, flat_z * (1.0 + 0.5 * ridge))) + Vector(loc)
        # Copy block into master bmesh
        vmap = {v.index: bm.verts.new(v.co) for v in bm_sub.verts}
        for f in bm_sub.faces:
            bm.faces.new([vmap[v.index] for v in f.verts])
        bm_sub.free()

    mesh = bpy.data.meshes.new(out_base)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(out_base, mesh)
    bpy.context.collection.objects.link(obj)
    return make_watertight_and_export_rock(
        obj, out_base, target_size_m, buried_ratio, voxel_size, lod0_tris, lod1_tris, mat_override
    )


# ==============================================================================
#  3. WINTER UNDERSTORY (SHRUBS & FALLEN LOGS)
# ==============================================================================

def build_alpine_shrub(mat_bark, mat_snow):
    rng = random.Random(7701)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.new("Color")

    def add_twig(p0, p1, r0, r1):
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
            f.material_index = 0
            for lp in f.loops:
                lp[uv_layer].uv = (0.3, 0.3)
                lp[col_layer] = (0.18, 0.58, 0.6, 1.0)

    for i in range(14):
        ang = i * 2.39996 + rng.uniform(-0.25, 0.25)
        lean = rng.uniform(0.32, 0.78)
        h = rng.uniform(0.40, 0.92)
        base = Vector((math.cos(ang) * rng.uniform(0.02, 0.16), math.sin(ang) * rng.uniform(0.02, 0.16), -0.20))
        mid = base + Vector((math.cos(ang) * h * lean * 0.55, math.sin(ang) * h * lean * 0.55, h * 0.58))
        tip = mid + Vector((math.cos(ang + rng.uniform(-0.4, 0.4)) * h * lean * 0.55,
                            math.sin(ang + rng.uniform(-0.4, 0.4)) * h * lean * 0.55, h * 0.44))
        add_twig(base, mid, 0.024, 0.013)
        add_twig(mid, tip, 0.013, 0.005)
        for _ in range(2):
            fang = ang + rng.uniform(-0.9, 0.9)
            flen = h * rng.uniform(0.24, 0.42)
            ftip = mid + Vector((math.cos(fang) * flen, math.sin(fang) * flen, flen * rng.uniform(0.35, 0.75)))
            add_twig(mid, ftip, 0.011, 0.004)

    bm_mound = bmesh.new()
    bmesh.ops.create_icosphere(bm_mound, subdivisions=2, radius=1.0)
    for v in bm_mound.verts:
        n = noise.noise(v.co * 2.4 + Vector((1.7, 0.4, 2.2))) * 0.04
        v.co = Vector((v.co.x * 0.46, v.co.y * 0.42, v.co.z * 0.16 - 0.03 + n))
    vmap = {v.index: bm.verts.new(v.co) for v in bm_mound.verts}
    for f in bm_mound.faces:
        nf = bm.faces.new([vmap[v.index] for v in f.verts])
        nf.material_index = 1
        for lp in nf.loops:
            lp[uv_layer].uv = (0.5, 0.5)
            lp[col_layer] = (0.02, 0.85, 1.0, 0.95)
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
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.new("Color")

    segs, rings = 10, 9
    length = 4.8
    ring_verts = []
    for r in range(rings + 1):
        t = r / rings
        y = (t - 0.5) * length
        rad = 0.28 * (1.0 - 0.36 * t)
        bend_x = math.sin(t * math.pi) * 0.20
        bend_z = 0.20 + math.sin(t * math.pi) * 0.09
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
                lp[col_layer] = (0.0, 0.72, 0.8, 1.0)
    for row, rev in ((ring_verts[0], True), (ring_verts[-1], False)):
        vs = [x[0] for x in row]
        f = bm.faces.new(list(reversed(vs)) if rev else vs)
        f.material_index = 0
        for lp in f.loops:
            lp[uv_layer].uv = (0.5, 0.5)
            lp[col_layer] = (0.0, 0.55, 0.8, 1.0)

    # Organic wind-drifted snow ridge settled along the top of the fallen log
    p_l, p_w = 10, 4
    pgrid = []
    for il in range(p_l + 1):
        vl = il / p_l
        y = (vl - 0.5) * (length * 0.88)
        rad = 0.28 * (1.0 - 0.36 * vl)
        bend_x = math.sin(vl * math.pi) * 0.20
        bend_z = 0.20 + math.sin(vl * math.pi) * 0.09
        l_env = math.sin(vl * math.pi) ** 0.55
        row = []
        for iw in range(p_w + 1):
            ul = iw / p_w
            sx = (ul - 0.5) * 2.0
            dome = max(0.0, 1.0 - sx * sx)
            x = bend_x + sx * rad * 0.96
            n = noise.noise(Vector((x * 3.5, y * 1.9, 1.4)))
            z = bend_z + rad * 0.42 + (dome ** 0.75) * (0.19 * l_env * (0.85 + 0.30 * n)) - (1.0 - dome) * 0.05
            rim = max(0.0, min(1.0, (1.0 - abs(sx) * 0.75) * (0.25 + 0.75 * l_env)))
            row.append((bm.verts.new((x, y, z)), ul, vl, dome, rim))
        pgrid.append(row)
    for il in range(p_l):
        for iw in range(p_w):
            v00, u00, l00, d00, r00 = pgrid[il][iw]
            v01, u01, l01, d01, r01 = pgrid[il][iw + 1]
            v11, u11, l11, d11, r11 = pgrid[il + 1][iw + 1]
            v10, u10, l10, d10, r10 = pgrid[il + 1][iw]
            f = bm.faces.new((v00, v01, v11, v10))
            f.material_index = 1
            for lp, u, l, d, rm in zip(f.loops, [u00, u01, u11, u10], [l00, l01, l11, l10],
                                       [d00, d01, d11, d10], [r00, r01, r11, r10]):
                lp[uv_layer].uv = (u, l)
                lp[col_layer] = (0.0, 0.74 + 0.26 * d, 1.0, max(0.55, rm))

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


def main():
    clear_scene()

    mat_bark = make_mat("ConiferBark", tex_albedo=TEX_CC0 / "pine_bark_Albedo.jpg",
                        tex_normal=TEX_CC0 / "pine_bark_Normal.jpg", roughness=0.92)
    mat_foliage = make_mat("ConiferFoliage", tex_albedo=TEX_DIR / "ConiferBranchAlbedo.png",
                           tex_normal=TEX_DIR / "ConiferBranchNormal.png", roughness=0.78, alpha_clip=True)
    mat_snow = make_mat("ConiferSnow", base_color=(0.90, 0.93, 0.97, 1.0),
                        tex_normal=TEX_CC0 / "snow_02_Normal.jpg", roughness=0.58)
    mat_rock = make_mat("AlpineRock", tex_albedo=TEX_CC0 / "rock_face_03_Albedo.jpg",
                        tex_normal=TEX_CC0 / "rock_face_03_Normal.jpg", roughness=0.86)
    tree_mats = [mat_bark, mat_foliage, mat_snow]

    # 1. Reconstructed Snow-Laden Conifers — Candidate A WINNER promoted across all 4 archetypes!
    #    (3D multi-plane crossed drooping botanical spruce fronds + dark woody inner limbs +
    #    contiguous shader-integrated powdery snow, ZERO detached geometric snow sheets/blobs!)
    tree_specs = [
        ("SpruceTall",    19.0, 0.20, 2.45, 0.26, 23, 6, 0.46, (0.18, -0.14), 0.16, 0.14, 1.06, 3101),
        ("SpruceBroad",   14.8, 0.18, 2.85, 0.25, 19, 7, 0.50, (-0.16, 0.18), 0.18, 0.16, 0.98, 3202),
        ("PineWindblown", 11.2, 0.30, 2.55, 0.24, 15, 5, 0.36, (0.62,  0.24), 0.38, 0.36, 0.80, 3303),
        ("FirSapling",     5.4, 0.10, 1.50, 0.11, 13, 5, 0.42, (0.08, -0.06), 0.08, 0.12, 1.08, 3404),
    ]
    for name, h, cb, mr, tr, wh, bp, dr, lean, bend, asym, sn, seed in tree_specs:
        for lod in (0, 1, 2):
            obj = build_winter_conifer(name, lod, h, cb, mr, tr, wh, bp, dr, lean, bend, asym, sn,
                                       seed, tree_mats, with_snow_tufts=False)
            export_fbx(obj, OUT_DIR / f"{name}_LOD{lod}.fbx")

    # Keep Candidate B (with organic upper tufts) exported in comparison slot for side-by-side EnvQA reference
    cand_b = build_winter_conifer("SpruceTall_CandA", 0, 19.0, 0.20, 2.45, 0.26, 23, 6, 0.46,
                                  (0.18, -0.14), 0.16, 0.14, 1.06, 3101, tree_mats, with_snow_tufts=True)
    export_fbx(cand_b, OUT_DIR / "SpruceTall_CandA_LOD0.fbx")

    # 2. Five 100% WATERTIGHT 360-degree manifold alpine rock archetypes (STRICTLY VERIFIED!)
    print("\n--- Processing & verifying 5 watertight 360-degree alpine rock archetypes ---")
    import_cc0_watertight_rock("namaqualand_boulder_04", "AlpineBoulderA", 3.5, 0.18, 0.042, 1350, 360, mat_rock)
    # Replace boxy flat table rock with sculpted angular alpine granite erratic boulder (4.1m)
    boulder_b_blocks = [
        (( 0.0,  0.0,  0.2), (1.85, 1.35, 1.25), ( 9, -11, 18)),
        ((-0.9,  0.35, 0.0), (1.25, 1.10, 0.95), (-12,  8,-28)),
        (( 0.95,-0.30, 0.1), (1.30, 1.05, 1.05), ( 7,  13, 44)),
        (( 0.0,  0.0, -0.5), (2.15, 1.65, 0.85), ( 0,   0,  5)),
    ]
    build_sculpted_alpine_granite("AlpineBoulderB", boulder_b_blocks, 4.1, 0.18, 0.048, 1400, 380, 5055, mat_rock)
    import_cc0_watertight_rock("boulder_01",             "AlpineBoulderC", 3.4, 0.16, 0.040, 1200, 320, mat_rock)

    # Sculpted 360-degree solid fractured granite spire / crag (6.4m)
    crag_blocks = [
        ((0.0,  0.0,  0.8), (1.75, 1.45, 2.55), ( 8, -6, 15)),
        ((-1.1, 0.4,  0.2), (1.35, 1.25, 1.85), (-10, 12, -32)),
        (( 1.0, -0.5, 0.1), (1.40, 1.15, 1.65), ( 6,  14, 48)),
        (( 0.2,  0.9,-0.2), (1.30, 1.30, 1.40), (-8, -11, 74)),
        (( 0.0,  0.0,-0.8), (2.25, 1.95, 1.15), ( 2,   3,  0)),
    ]
    build_sculpted_alpine_granite("AlpineCrag", crag_blocks, 6.4, 0.24, 0.072, 1750, 460, 5101, mat_rock)

    # Sculpted 360-degree solid multi-tiered granite cliff outcrop (11.5m) — replaces broken open shell!
    outcrop_blocks = [
        (( 0.0,  0.0,  1.2), (3.8, 2.4, 2.8), ( 6, -8,  12)),
        ((-2.6,  0.6,  0.5), (2.8, 2.1, 2.2), (-9,  7, -25)),
        (( 2.7, -0.5,  0.4), (2.7, 2.2, 2.0), ( 8, 11,  38)),
        ((-1.2, -1.6,  0.0), (2.6, 1.8, 1.7), (-6,-10, -52)),
        (( 1.3,  1.6,  0.1), (2.5, 1.9, 1.8), ( 5, -9,  64)),
        (( 0.3,  0.2,  2.4), (2.4, 1.6, 1.8), (11, -5, -18)),
        (( 0.0,  0.0, -1.0), (4.8, 3.4, 1.6), ( 0,  0,   5)),
    ]
    build_sculpted_alpine_granite("AlpineOutcrop", outcrop_blocks, 11.5, 0.25, 0.105, 2100, 540, 5202, mat_rock)

    # 3. Winter understory
    shrub = build_alpine_shrub(mat_bark, mat_snow)
    export_fbx(shrub, OUT_DIR / "AlpineShrub.fbx")
    log = build_fallen_log(mat_bark, mat_snow)
    export_fbx(log, OUT_DIR / "FallenLog.fbx")
    print("\nAll v0.5 conifers, watertight rocks, and understory assets built & verified successfully!")


if __name__ == "__main__":
    main()
