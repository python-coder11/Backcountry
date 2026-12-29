#!/usr/bin/env python3
"""Blender 5.3 headless generator for Backcountry v0.7 Alpine Resort Architecture.

Builds a cohesive Pacific-Northwest / Alpine Timber-and-Stone modular kit with:
  - Submesh 0: AlpineBuilding shader (vertex-color RGB tint + Alpha material class:
      A=1.0 warm glowing interior windows, A=0.70 stone masonry, A=0.40 weathered timber, A=0.12 standing-seam metal/steel)
  - Submesh 1: ConiferSnow shader (sculpted thick snow roof blankets & eave drifts)
  - Deep (-1.8 m .. -2.2 m) stone/concrete foundation skirts guaranteeing ZERO floating corners on mountain slopes!

Outputs under Assets/Backcountry/Art/Models/Architecture/:
  1. AlpineLodge.fbx       (24m x 16m grand timber & stone mountain lodge)
  2. AlpineChalet.fbx      (12.5m x 10.5m 2-story village chalet with balcony & chimney)
  3. BackcountryCabin.fbx  (6.8m x 5.8m rustic alpine hut / ski patrol cabin)
  4. LiftTerminal.fbx      (14.5m x 9.5m gondola / express chairlift station + canopy + bullwheel)
  5. LiftTower.fbx         (16m galvanized alpine chairlift pylon + crossarm + sheave assemblies)
  6. TrailMapKiosk.fbx     (4.2m covered timber trail-map shelter)
  7. MaintenanceBarn.fbx   (16m x 11m snowcat / mountain ops timber & steel garage)
"""
import math
from pathlib import Path

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = Path(__file__).resolve().parents[1]
OUT_DIR = ROOT / "Assets/Backcountry/Art/Models/Architecture"
OUT_DIR.mkdir(parents=True, exist_ok=True)

# Consistent Pacific-Northwest / Alpine Timber-and-Stone Palette (RGB, Alpha=MaterialClass)
COL_STONE      = (0.44, 0.45, 0.49, 0.70)
COL_STONE_DARK = (0.31, 0.33, 0.37, 0.70)
COL_TIMBER     = (0.38, 0.25, 0.16, 0.40)
COL_TIMBER_DK  = (0.21, 0.14, 0.09, 0.40)
COL_TIMBER_LT  = (0.56, 0.40, 0.26, 0.40)
COL_PLASTER    = (0.76, 0.72, 0.65, 0.42)
COL_ROOF_METAL = (0.16, 0.18, 0.22, 0.12)
COL_STEEL      = (0.52, 0.56, 0.61, 0.12)
COL_STEEL_DARK = (0.24, 0.27, 0.31, 0.12)
COL_WINDOW     = (1.00, 0.74, 0.36, 1.00)
COL_SIGN_MAP   = (0.22, 0.44, 0.58, 0.96)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_mesh_obj(name):
    mesh = bpy.data.meshes.new(name)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    for mname in ("Mat_Building", "Mat_SnowRoof"):
        mat = bpy.data.materials.get(mname) or bpy.data.materials.new(mname)
        obj.data.materials.append(mat)
    return obj


def add_box(bm, uv_l, col_l, cx, cy, cz, sx, sy, sz, color, mat_idx=0, uv_scale=0.35):
    """Axis-aligned box centered at (cx, cy, cz) with full size (sx, sy, sz) in Blender Z-up."""
    hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
    pts = [
        Vector((cx - hx, cy - hy, cz - hz)),
        Vector((cx + hx, cy - hy, cz - hz)),
        Vector((cx + hx, cy + hy, cz - hz)),
        Vector((cx - hx, cy + hy, cz - hz)),
        Vector((cx - hx, cy - hy, cz + hz)),
        Vector((cx + hx, cy - hy, cz + hz)),
        Vector((cx + hx, cy + hy, cz + hz)),
        Vector((cx - hx, cy + hy, cz + hz)),
    ]
    vs = [bm.verts.new(p) for p in pts]
    faces_idx = [
        (0, 3, 2, 1),  # bottom
        (4, 5, 6, 7),  # top
        (0, 1, 5, 4),  # front (-Y)
        (2, 3, 7, 6),  # back (+Y)
        (1, 2, 6, 5),  # right (+X)
        (3, 0, 4, 7),  # left (-X)
    ]
    for fi in faces_idx:
        f = bm.faces.new([vs[i] for i in fi])
        f.material_index = mat_idx
        f.smooth = False
        n = f.normal
        for lp in f.loops:
            p = lp.vert.co
            if abs(n.z) > 0.6:
                lp[uv_l].uv = (p.x * uv_scale, p.y * uv_scale)
            elif abs(n.x) > 0.6:
                lp[uv_l].uv = (p.y * uv_scale, p.z * uv_scale)
            else:
                lp[uv_l].uv = (p.x * uv_scale, p.z * uv_scale)
            lp[col_l] = color


def add_cylinder(bm, uv_l, col_l, p0: Vector, p1: Vector, r0: float, r1: float, segs: int, color, mat_idx=0):
    d = p1 - p0
    length = d.length
    if length < 1e-4:
        return
    dn = d / length
    ref = Vector((0, 0, 1)) if abs(dn.z) < 0.92 else Vector((1, 0, 0))
    side = dn.cross(ref).normalized()
    up = dn.cross(side).normalized()
    ring0, ring1 = [], []
    for s in range(segs):
        a = s * 2.0 * math.pi / segs
        off = side * math.cos(a) + up * math.sin(a)
        ring0.append(bm.verts.new(p0 + off * r0))
        ring1.append(bm.verts.new(p1 + off * r1))
    for s in range(segs):
        ns = (s + 1) % segs
        f = bm.faces.new((ring0[s], ring0[ns], ring1[ns], ring1[s]))
        f.material_index = mat_idx
        f.smooth = True
        for lp in f.loops:
            lp[uv_l].uv = (s / segs, length * 0.4)
            lp[col_l] = color
    # Cap ends
    f0 = bm.faces.new(list(reversed(ring0)))
    f1 = bm.faces.new(ring1)
    for fc in (f0, f1):
        fc.material_index = mat_idx
        for lp in fc.loops:
            lp[uv_l].uv = (0.5, 0.5)
            lp[col_l] = color


def add_gable_prism(bm, uv_l, col_l, cx, cy, z_base, width_x, length_y, ridge_h, color, mat_idx=0, ridge_along_y=True):
    """Triangular prism for gable end wall fills."""
    hx, hy = width_x * 0.5, length_y * 0.5
    if ridge_along_y:
        pts = [
            Vector((cx - hx, cy - hy, z_base)),
            Vector((cx + hx, cy - hy, z_base)),
            Vector((cx,      cy - hy, z_base + ridge_h)),
            Vector((cx - hx, cy + hy, z_base)),
            Vector((cx + hx, cy + hy, z_base)),
            Vector((cx,      cy + hy, z_base + ridge_h)),
        ]
    else:
        pts = [
            Vector((cx - hx, cy - hy, z_base)),
            Vector((cx - hx, cy + hy, z_base)),
            Vector((cx - hx, cy,      z_base + ridge_h)),
            Vector((cx + hx, cy - hy, z_base)),
            Vector((cx + hx, cy + hy, z_base)),
            Vector((cx + hx, cy,      z_base + ridge_h)),
        ]
    vs = [bm.verts.new(p) for p in pts]
    faces = [
        (0, 1, 2),       # front gable
        (3, 5, 4),       # back gable
        (0, 3, 4, 1),    # bottom
        (1, 4, 5, 2),    # right slope
        (2, 5, 3, 0),    # left slope
    ]
    for fi in faces:
        f = bm.faces.new([vs[i] for i in fi])
        f.material_index = mat_idx
        for lp in f.loops:
            p = lp.vert.co
            lp[uv_l].uv = (p.x * 0.35 + p.y * 0.35, p.z * 0.35)
            lp[col_l] = color


def add_pitched_roof_with_snow(bm, uv_l, col_l, cx, cy, z_eave, span_x, length_y, ridge_h,
                               overhang=0.85, thickness=0.28, snow_thick=0.42, ridge_along_y=True):
    """Add dark standing-seam metal roof planes + thick sculptural pillowed winter snow blanket (Submesh 1)."""
    if ridge_along_y:
        half_s = span_x * 0.5 + overhang
        half_l = length_y * 0.5 + overhang
        slope_len = math.sqrt(half_s * half_s + ridge_h * ridge_h)
        slope_ang = math.atan2(ridge_h, half_s)
        for side in (-1.0, 1.0):
            # Roof metal slab (Submesh 0) + Sculpted Snow Blanket (Submesh 1)
            for layer in range(2):
                is_snow = (layer == 1)
                mat_i = 1 if is_snow else 0
                col = (0.0, 0.92, 1.0, 1.0) if is_snow else COL_ROOF_METAL
                sub_x = 5 if is_snow else 1
                sub_y = 6 if is_snow else 1
                t_off = thickness if is_snow else 0.0
                slab_t = snow_thick if is_snow else thickness

                # Build top & bottom surface grids along the pitched roof plane
                top_g, bot_g = [], []
                for iy in range(sub_y + 1):
                    vy = iy / sub_y
                    y = cy + (vy - 0.5) * (2.0 * half_l)
                    row_t, row_b = [], []
                    for ix in range(sub_x + 1):
                        ux = ix / sub_x  # 0 at ridge, 1 at eave
                        # Natural snow pillow profile: slightly thicker mid-slope, rounded at ridge & eave
                        drift = 1.0
                        if is_snow:
                            edge_round = math.sin(max(0.08, min(0.92, ux)) * math.pi) ** 0.45
                            along_wave = 0.88 + 0.24 * math.sin(vy * math.pi * 3.0 + side * 1.4) * math.sin(ux * math.pi)
                            drift = max(0.32, edge_round * along_wave)
                        rx = side * ux * half_s
                        rz = z_eave + ridge_h * (1.0 - ux)
                        # Normal perpendicular to roof plane
                        nx = side * math.sin(slope_ang)
                        nz = math.cos(slope_ang)
                        p_bot = Vector((cx + rx + nx * t_off, y, rz + nz * t_off))
                        p_top = p_bot + Vector((nx, 0.0, nz)) * (slab_t * drift)
                        row_b.append(bm.verts.new(p_bot))
                        row_t.append(bm.verts.new(p_top))
                    bot_g.append(row_b)
                    top_g.append(row_t)

                def emit_quad(a, b, c, d, flip=False):
                    verts = (a, d, c, b) if flip else (a, b, c, d)
                    f = bm.faces.new(verts)
                    f.material_index = mat_i
                    f.smooth = is_snow
                    for lp in f.loops:
                        p = lp.vert.co
                        lp[uv_l].uv = (p.x * 0.28, p.y * 0.28)
                        lp[col_l] = col

                flip_top = (side < 0.0)
                for iy in range(sub_y):
                    for ix in range(sub_x):
                        emit_quad(top_g[iy][ix], top_g[iy][ix + 1], top_g[iy + 1][ix + 1], top_g[iy + 1][ix], flip=flip_top)
                        emit_quad(bot_g[iy][ix], bot_g[iy][ix + 1], bot_g[iy + 1][ix + 1], bot_g[iy + 1][ix], flip=not flip_top)
                # Perimeter thickness walls
                for ix in range(sub_x):
                    emit_quad(bot_g[0][ix], bot_g[0][ix + 1], top_g[0][ix + 1], top_g[0][ix], flip=flip_top)
                    emit_quad(bot_g[sub_y][ix], bot_g[sub_y][ix + 1], top_g[sub_y][ix + 1], top_g[sub_y][ix], flip=not flip_top)
                for iy in range(sub_y):
                    emit_quad(bot_g[iy][sub_x], bot_g[iy + 1][sub_x], top_g[iy + 1][sub_x], top_g[iy][sub_x], flip=flip_top)
                    emit_quad(bot_g[iy][0], bot_g[iy + 1][0], top_g[iy + 1][0], top_g[iy][0], flip=not flip_top)
    else:
        # Rotate geometry 90 deg for cross-gable wing!
        sub_bm = bmesh.new()
        sub_uv = sub_bm.loops.layers.uv.new("UVMap")
        sub_col = sub_bm.loops.layers.color.new("Col")
        add_pitched_roof_with_snow(sub_bm, sub_uv, sub_col, 0.0, 0.0, z_eave, length_y, span_x, ridge_h,
                                   overhang, thickness, snow_thick, ridge_along_y=True)
        rot = Matrix.Translation((cx, cy, 0.0)) @ Matrix.Rotation(math.pi * 0.5, 4, "Z")
        bmesh.ops.transform(sub_bm, matrix=rot, verts=sub_bm.verts)
        # Copy into main bmesh
        vmap = {}
        for v in sub_bm.verts:
            vmap[v] = bm.verts.new(v.co)
        for f in sub_bm.faces:
            nf = bm.faces.new([vmap[v] for v in f.verts])
            nf.material_index = f.material_index
            nf.smooth = f.smooth
            for olp, nlp in zip(f.loops, nf.loops):
                nlp[uv_l].uv = olp[sub_uv].uv
                nlp[col_l] = olp[sub_col]
        sub_bm.free()


def add_window_grid(bm, uv_l, col_l, cx, cy, cz, width, height, normal_axis, depth=0.14):
    """Warm illuminated alpine mullioned window recessed in dark timber frame."""
    if normal_axis == "Y":
        add_box(bm, uv_l, col_l, cx, cy, cz, width + 0.24, depth + 0.06, height + 0.24, COL_TIMBER_DK)
        add_box(bm, uv_l, col_l, cx, cy, cz, width, depth + 0.10, height, COL_WINDOW)
        add_box(bm, uv_l, col_l, cx, cy, cz, 0.09, depth + 0.14, height + 0.06, COL_TIMBER_DK)
        add_box(bm, uv_l, col_l, cx, cy, cz, width + 0.06, depth + 0.14, 0.09, COL_TIMBER_DK)
    else:
        add_box(bm, uv_l, col_l, cx, cy, cz, depth + 0.06, width + 0.24, height + 0.24, COL_TIMBER_DK)
        add_box(bm, uv_l, col_l, cx, cy, cz, depth + 0.10, width, height, COL_WINDOW)
        add_box(bm, uv_l, col_l, cx, cy, cz, depth + 0.14, 0.09, height + 0.06, COL_TIMBER_DK)
        add_box(bm, uv_l, col_l, cx, cy, cz, depth + 0.14, width + 0.06, 0.09, COL_TIMBER_DK)


def finalize_and_export(name, bm):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = make_mesh_obj(name)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    out_path = OUT_DIR / f"{name}.fbx"
    bpy.ops.export_scene.fbx(
        filepath=str(out_path),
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
    print(f"Exported {out_path.name:24s}: {len(obj.data.vertices):5d} verts, {tris:5d} tris")


# ==============================================================================
#  1. GRAND ALPINE LODGE (24m x 16m timber-and-stone mountain lodge)
# ==============================================================================

def build_alpine_lodge():
    clear_scene()
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    col = bm.loops.layers.color.new("Col")

    # Grounded stone foundation plinth (-2.2m skirt to +1.8m)
    add_box(bm, uv, col, 0, 0, -0.2, 23.6, 15.2, 4.0, COL_STONE)
    # Main 2-story heavy timber hall
    add_box(bm, uv, col, 0, 0, 4.4, 22.8, 14.4, 5.4, COL_TIMBER)
    # Front timber ski deck porch (+Y front) & stone steps
    add_box(bm, uv, col, 0, 9.2, 0.0, 23.8, 4.6, 3.4, COL_STONE_DARK)
    add_box(bm, uv, col, 0, 9.2, 1.82, 24.0, 4.8, 0.24, COL_TIMBER_DK)
    # Porch heavy timber columns + beam + railing
    for px in (-10.8, -5.4, 0.0, 5.4, 10.8):
        add_box(bm, uv, col, px, 11.1, 4.2, 0.44, 0.44, 4.7, COL_TIMBER_DK)
    add_box(bm, uv, col, 0, 11.1, 6.45, 22.8, 0.48, 0.46, COL_TIMBER_DK)
    add_box(bm, uv, col, -7.8, 11.1, 2.75, 6.2, 0.14, 0.14, COL_TIMBER_LT)
    add_box(bm, uv, col,  7.8, 11.1, 2.75, 6.2, 0.14, 0.14, COL_TIMBER_LT)

    # Corner heavy timber pilasters & belt course
    for sx in (-11.4, 11.4):
        for sy in (-7.2, 7.2):
            add_box(bm, uv, col, sx, sy, 4.4, 0.56, 0.56, 5.6, COL_TIMBER_DK)
    add_box(bm, uv, col, 0, 0, 4.5, 23.2, 14.8, 0.34, COL_TIMBER_DK)

    # Gable wall fills & sweeping pitched snow-covered main roof (ridge along X!)
    add_gable_prism(bm, uv, col, 0, 0, 7.05, 22.8, 14.4, 4.8, COL_PLASTER, ridge_along_y=False)
    add_pitched_roof_with_snow(bm, uv, col, 0, 0.8, 6.85, 23.2, 16.4, 5.0,
                               overhang=1.15, thickness=0.34, snow_thick=0.52, ridge_along_y=False)

    # Dramatic central cross-gable dormer entry projecting over front ski deck
    add_box(bm, uv, col, 0, 8.8, 5.4, 8.6, 5.2, 3.6, COL_TIMBER_LT)
    add_gable_prism(bm, uv, col, 0, 8.8, 7.2, 8.6, 5.2, 3.6, COL_PLASTER, ridge_along_y=True)
    add_pitched_roof_with_snow(bm, uv, col, 0, 9.1, 7.05, 8.8, 5.6, 3.8,
                               overhang=0.85, thickness=0.28, snow_thick=0.44, ridge_along_y=True)

    # Towering alpine stone fireplace chimney with snow cap!
    add_box(bm, uv, col, -7.2, -5.8, 5.8, 2.4, 2.4, 15.6, COL_STONE)
    add_box(bm, uv, col, -7.2, -5.8, 13.7, 2.7, 2.7, 0.36, COL_STONE_DARK)
    add_box(bm, uv, col, -7.2, -5.8, 14.05, 2.4, 2.4, 0.34, (0, 0.92, 1, 1), mat_idx=1)

    # Warm glowing panoramic lodge windows on all 4 facades
    for wx in (-7.6, -3.2, 3.2, 7.6):
        add_window_grid(bm, uv, col, wx,  7.22, 3.25, 2.5, 2.0, "Y")
        add_window_grid(bm, uv, col, wx, -7.22, 3.25, 2.5, 2.0, "Y")
        add_window_grid(bm, uv, col, wx,  7.22, 5.85, 2.3, 1.7, "Y")
        add_window_grid(bm, uv, col, wx, -7.22, 5.85, 2.3, 1.7, "Y")
    # Grand dormer apex cathedral window
    add_window_grid(bm, uv, col, 0.0, 11.42, 5.75, 4.2, 2.4, "Y")
    for wy in (-3.2, 3.2):
        add_window_grid(bm, uv, col,  11.42, wy, 3.3, 2.4, 2.0, "X")
        add_window_grid(bm, uv, col, -11.42, wy, 3.3, 2.4, 2.0, "X")
        add_window_grid(bm, uv, col,  11.42, wy, 5.8, 2.2, 1.7, "X")
        add_window_grid(bm, uv, col, -11.42, wy, 5.8, 2.2, 1.7, "X")

    finalize_and_export("AlpineLodge", bm)


# ==============================================================================
#  2. ALPINE VILLAGE CHALET (12.5m x 10.5m 2-story chalet with balcony)
# ==============================================================================

def build_alpine_chalet():
    clear_scene()
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    col = bm.loops.layers.color.new("Col")

    # Stone base plinth (-2.0m skirt to +1.4m)
    add_box(bm, uv, col, 0, 0, -0.3, 12.0, 10.0, 3.4, COL_STONE)
    # Main ground floor timber + upper alpine plaster/timber
    add_box(bm, uv, col, 0, 0, 2.9, 11.6, 9.6, 3.1, COL_TIMBER)
    add_box(bm, uv, col, 0, 0, 5.5, 11.8, 9.8, 2.4, COL_TIMBER_LT)
    add_box(bm, uv, col, 0, 0, 4.35, 12.1, 10.1, 0.28, COL_TIMBER_DK)

    # Cantilevered front timber balcony (+Y)
    add_box(bm, uv, col, 0, 5.8, 4.3, 8.6, 2.1, 0.24, COL_TIMBER_DK)
    add_box(bm, uv, col, 0, 6.75, 4.95, 8.6, 0.14, 1.05, COL_TIMBER)
    for bx in (-4.1, 0.0, 4.1):
        add_box(bm, uv, col, bx, 6.7, 2.8, 0.30, 0.30, 3.1, COL_TIMBER_DK)

    # Gable walls & steep pitched alpine roof with thick snow eaves
    add_gable_prism(bm, uv, col, 0, 0, 6.7, 11.8, 9.8, 3.5, COL_PLASTER, ridge_along_y=True)
    add_pitched_roof_with_snow(bm, uv, col, 0, 0.35, 6.55, 12.0, 10.6, 3.7,
                               overhang=1.05, thickness=0.28, snow_thick=0.46, ridge_along_y=True)

    # Stone chimney
    add_box(bm, uv, col, 3.6, -2.4, 5.6, 1.5, 1.5, 10.8, COL_STONE)
    add_box(bm, uv, col, 3.6, -2.4, 11.15, 1.7, 1.7, 0.26, (0, 0.92, 1, 1), mat_idx=1)

    # Warm chalet windows
    for wx in (-3.2, 3.2):
        add_window_grid(bm, uv, col, wx,  4.82, 2.9, 1.9, 1.6, "Y")
        add_window_grid(bm, uv, col, wx, -4.82, 2.9, 1.9, 1.6, "Y")
        add_window_grid(bm, uv, col, wx, -4.82, 5.5, 1.8, 1.5, "Y")
    add_window_grid(bm, uv, col, 0.0, 4.92, 5.55, 3.0, 1.9, "Y")
    add_window_grid(bm, uv, col, 0.0, 4.92, 8.05, 1.8, 1.3, "Y")
    for wy in (-2.0, 2.0):
        add_window_grid(bm, uv, col,  5.82, wy, 2.9, 1.7, 1.5, "X")
        add_window_grid(bm, uv, col, -5.82, wy, 2.9, 1.7, 1.5, "X")

    finalize_and_export("AlpineChalet", bm)


# ==============================================================================
#  3. RUSTIC BACKCOUNTRY CABIN / SKI PATROL HUT (6.8m x 5.8m)
# ==============================================================================

def build_backcountry_cabin():
    clear_scene()
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    col = bm.loops.layers.color.new("Col")

    # Stone foundation skirt (-1.8m to +0.7m)
    add_box(bm, uv, col, 0, 0, -0.55, 6.4, 5.6, 2.5, COL_STONE)
    # Dark weathered log cabin body
    add_box(bm, uv, col, 0, 0, 2.0, 6.0, 5.2, 2.7, COL_TIMBER)
    # Entry stoop deck & beams
    add_box(bm, uv, col, 0, 3.3, 0.0, 6.2, 1.8, 1.5, COL_STONE_DARK)
    add_box(bm, uv, col, -2.7, 4.0, 2.0, 0.28, 0.28, 2.7, COL_TIMBER_DK)
    add_box(bm, uv, col,  2.7, 4.0, 2.0, 0.28, 0.28, 2.7, COL_TIMBER_DK)

    # Steep A-frame / alpine snow-shedding roof
    add_gable_prism(bm, uv, col, 0, 0, 3.35, 6.0, 5.2, 3.0, COL_TIMBER_DK, ridge_along_y=True)
    add_pitched_roof_with_snow(bm, uv, col, 0, 0.55, 3.25, 6.2, 6.8, 3.15,
                               overhang=0.75, thickness=0.22, snow_thick=0.44, ridge_along_y=True)

    # Dark steel woodstove flue chimney
    add_cylinder(bm, uv, col, Vector((1.6, -1.2, 4.2)), Vector((1.6, -1.2, 7.1)), 0.16, 0.16, 8, COL_STEEL_DARK)
    add_cylinder(bm, uv, col, Vector((1.6, -1.2, 7.1)), Vector((1.6, -1.2, 7.28)), 0.30, 0.06, 8, COL_STEEL_DARK)

    # Welcoming warm glowing cabin windows
    add_window_grid(bm, uv, col,  1.4,  2.62, 2.1, 1.35, 1.2, "Y")
    add_window_grid(bm, uv, col,  0.0, -2.62, 2.1, 1.5,  1.2, "Y")
    add_window_grid(bm, uv, col,  3.02, 0.0,  2.1, 1.4,  1.2, "X")
    add_window_grid(bm, uv, col, -3.02, 0.0,  2.1, 1.4,  1.2, "X")
    # Heavy timber cabin door
    add_box(bm, uv, col, -1.25, 2.62, 1.85, 1.1, 0.16, 2.15, COL_TIMBER_DK)

    finalize_and_export("BackcountryCabin", bm)


# ==============================================================================
#  4. ALPINE LIFT TERMINAL (Gondola / Express Quad Station)
# ==============================================================================

def build_lift_terminal():
    clear_scene()
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    col = bm.loops.layers.color.new("Col")

    # Grounded concrete/stone station deck (-2.2m skirt to +0.6m)
    add_box(bm, uv, col, 0, 0, -0.8, 10.4, 15.2, 2.8, COL_STONE_DARK)
    # Operator booth & timber-clad drive house at rear (-Y)
    add_box(bm, uv, col, 0, -4.6, 2.5, 7.6, 5.2, 3.9, COL_TIMBER)
    add_window_grid(bm, uv, col, 0.0, -1.98, 2.4, 4.2, 1.6, "Y")
    add_window_grid(bm, uv, col,  3.82, -4.6, 2.4, 2.6, 1.5, "X")
    add_window_grid(bm, uv, col, -3.82, -4.6, 2.4, 2.6, 1.5, "X")

    # Heavy steel portal columns supporting overhead drive canopy
    for sx in (-4.4, 4.4):
        for sy in (-6.6, -1.4, 4.8):
            add_box(bm, uv, col, sx, sy, 3.0, 0.52, 0.52, 5.2, COL_STEEL_DARK)

    # Overhead express lift terminal housing + snow-covered alpine pitched roof!
    add_box(bm, uv, col, 0, 0.4, 5.65, 9.6, 14.2, 1.65, COL_ROOF_METAL)
    add_pitched_roof_with_snow(bm, uv, col, 0, 0.4, 6.42, 9.8, 14.4, 1.85,
                               overhang=0.65, thickness=0.24, snow_thick=0.38, ridge_along_y=True)

    # Exposed horizontal drive bullwheel silhouette under loading canopy
    add_cylinder(bm, uv, col, Vector((0, 2.2, 4.35)), Vector((0, 2.2, 4.72)), 2.35, 2.35, 16, COL_STEEL)
    add_cylinder(bm, uv, col, Vector((0, 2.2, 3.95)), Vector((0, 2.2, 5.20)), 0.45, 0.45, 10, COL_STEEL_DARK)
    # Loading corral safety guide rails
    add_box(bm, uv, col, -4.6, 5.8, 1.15, 0.14, 3.4, 1.0, COL_TIMBER_LT)
    add_box(bm, uv, col,  4.6, 5.8, 1.15, 0.14, 3.4, 1.0, COL_TIMBER_LT)

    finalize_and_export("LiftTerminal", bm)


# ==============================================================================
#  5. ALPINE CHAIRLIFT TOWER / PYLON (16m tall galvanized tower + sheaves)
# ==============================================================================

def build_lift_tower():
    clear_scene()
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    col = bm.loops.layers.color.new("Col")

    # Grounded concrete pedestal (-2.4m skirt to +0.8m)
    add_box(bm, uv, col, 0, 0, -0.8, 1.9, 1.9, 3.2, COL_STONE_DARK)
    # Tapered tubular galvanized steel pylon rising to 15.2 m
    add_cylinder(bm, uv, col, Vector((0, 0, 0.7)), Vector((0, 0, 15.2)), 0.56, 0.34, 10, COL_STEEL)
    # Maintenance ladder spine
    add_box(bm, uv, col, 0.48, 0, 7.8, 0.12, 0.38, 14.0, COL_STEEL_DARK)
    # Heavy horizontal crossarm beam (6.8 m span across X)
    add_box(bm, uv, col, 0, 0, 14.6, 7.2, 0.55, 0.62, COL_STEEL)
    # Diagonal crossarm knee braces
    add_cylinder(bm, uv, col, Vector((-0.3, 0, 12.2)), Vector((-2.6, 0, 14.4)), 0.14, 0.14, 6, COL_STEEL_DARK)
    add_cylinder(bm, uv, col, Vector(( 0.3, 0, 12.2)), Vector(( 2.6, 0, 14.4)), 0.14, 0.14, 6, COL_STEEL_DARK)
    # Maintenance catwalk deck & railings
    add_box(bm, uv, col, 0, -0.58, 15.05, 6.8, 0.72, 0.10, COL_STEEL_DARK)
    add_box(bm, uv, col, 0, -0.92, 15.75, 6.8, 0.08, 0.08, COL_STEEL)
    # Left & Right 6-wheel sheave train beams
    for sx in (-3.35, 3.35):
        add_box(bm, uv, col, sx, 0, 14.1, 0.24, 3.4, 0.34, COL_STEEL_DARK)
        for wy in (-1.3, -0.65, 0.0, 0.65, 1.3):
            add_cylinder(bm, uv, col, Vector((sx - 0.18, wy, 13.85)), Vector((sx + 0.18, wy, 13.85)), 0.24, 0.24, 8, COL_ROOF_METAL)

    finalize_and_export("LiftTower", bm)


# ==============================================================================
#  6. COVERED TIMBER TRAIL MAP KIOSK
# ==============================================================================

def build_trail_kiosk():
    clear_scene()
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    col = bm.loops.layers.color.new("Col")

    # Stone footing plinths (-1.2m skirt)
    add_box(bm, uv, col, -1.65, 0, -0.35, 0.75, 0.75, 1.7, COL_STONE)
    add_box(bm, uv, col,  1.65, 0, -0.35, 0.75, 0.75, 1.7, COL_STONE)
    # Heavy timber posts
    add_box(bm, uv, col, -1.65, 0, 1.65, 0.28, 0.28, 2.9, COL_TIMBER_DK)
    add_box(bm, uv, col,  1.65, 0, 1.65, 0.28, 0.28, 2.9, COL_TIMBER_DK)
    # Backlit alpine ski map cabinet
    add_box(bm, uv, col, 0, 0, 1.72, 3.1, 0.26, 1.65, COL_TIMBER)
    add_box(bm, uv, col, 0, 0, 1.72, 2.75, 0.30, 1.35, COL_SIGN_MAP)
    # Snow-capped pitched cedar shelter roof
    add_pitched_roof_with_snow(bm, uv, col, 0, 0, 2.95, 2.0, 4.2, 0.95,
                               overhang=0.45, thickness=0.14, snow_thick=0.26, ridge_along_y=True)

    finalize_and_export("TrailMapKiosk", bm)


# ==============================================================================
#  7. MAINTENANCE / SNOWCAT BARN
# ==============================================================================

def build_maintenance_barn():
    clear_scene()
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    col = bm.loops.layers.color.new("Col")

    add_box(bm, uv, col, 0, 0, -0.5, 16.0, 11.0, 2.8, COL_STONE_DARK)
    add_box(bm, uv, col, 0, 0, 3.0, 15.6, 10.6, 4.4, COL_TIMBER)
    # Twin snowcat service bay roll-up doors
    add_box(bm, uv, col, -3.6, 5.34, 2.6, 4.4, 0.18, 3.5, COL_STEEL_DARK)
    add_box(bm, uv, col,  3.6, 5.34, 2.6, 4.4, 0.18, 3.5, COL_STEEL_DARK)
    # Warm clerestory workshop windows
    for wx in (-4.8, 0.0, 4.8):
        add_window_grid(bm, uv, col, wx, -5.32, 3.8, 2.6, 1.1, "Y")
    add_gable_prism(bm, uv, col, 0, 0, 5.2, 15.6, 10.6, 2.6, COL_TIMBER_DK, ridge_along_y=False)
    add_pitched_roof_with_snow(bm, uv, col, 0, 0, 5.1, 15.8, 10.8, 2.7,
                               overhang=0.75, thickness=0.24, snow_thick=0.42, ridge_along_y=False)

    finalize_and_export("MaintenanceBarn", bm)


def main():
    build_alpine_lodge()
    build_alpine_chalet()
    build_backcountry_cabin()
    build_lift_terminal()
    build_lift_tower()
    build_trail_kiosk()
    build_maintenance_barn()
    print("All 7 Backcountry v0.7 alpine architecture assets built successfully!")


if __name__ == "__main__":
    main()
