#!/usr/bin/env python3
"""Blender 5.3 headless sculpted alpine granite rock & cliff-buttress pipeline for Backcountry.

Rebuilds ALL 7 watertight 360-degree mountain granite archetypes with true planar cleavage,
interlocking tilted geological strata slabs, stepped horizontal snow ledges, deep tectonic
fractures, crisp beveled rock split normals (zero smooth potato blobs!), and 4-channel
geological vertex colors (R=CreviceAO, G=LedgeSnowBias, B=CollarHeight, A=ConvexEdgeWear):

  1. AlpineBoulderA      (3.8 m)  — Cleaved angular granite erratic block
  2. AlpineBoulderB      (4.6 m)  — Stratified tilted granite slab with 3 stepped ledges
  3. AlpineBoulderC      (3.5 m)  — Frost-shattered angular talus wedge cluster
  4. AlpineCrag          (8.5 m)  — Jagged upward-thrusting alpine granite fin / tooth
  5. AlpineOutcrop       (15.5 m) — Multi-tiered stratified cliff outcrop bastion
  6. AlpineCliffButtress (26.0 m) — Monumental jutting mountain cliff-wall buttress (deep rear root!)
  7. AlpineRidgeSpire    (22.0 m) — Razor-crested jagged alpine ridgeline arête spire

Run:
  ~/.local/bin/blender --background --python Tools/build_alpine_rocks.py
"""
import math
import random
from pathlib import Path

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector, noise

ROOT = Path(__file__).resolve().parents[1]
TEX_DIR = ROOT / "Assets/Backcountry/Art/Textures"
OUT_DIR = ROOT / "Assets/Backcountry/Art/Models"
QA_OUT = ROOT / "Captures/rocks_blender_qa.png"
OUT_DIR.mkdir(parents=True, exist_ok=True)
QA_OUT.parent.mkdir(parents=True, exist_ok=True)


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_preview_rock_mat():
    mat = bpy.data.materials.new(name="AlpineRock")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.86
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    # Mix granite albedo with crisp snow caps on flat upward shelves for accurate QA render
    vcol = nt.nodes.new("ShaderNodeVertexColor")
    vcol.layer_name = "Color"
    sep_vc = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(vcol.outputs["Color"], sep_vc.inputs["Color"])

    geom = nt.nodes.new("ShaderNodeNewGeometry")
    sep_n = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Normal"], sep_n.inputs["Vector"])

    # Granite base modulated by baked crevice AO (R) and ridge edge-wear (A)
    albedo_path = TEX_DIR / "AlpineGraniteAlbedo.png"
    normal_path = TEX_DIR / "AlpineGraniteNormal.png"
    rock_col_out = None
    if albedo_path.exists():
        tex_coord = nt.nodes.new("ShaderNodeTexCoord")
        mapping = nt.nodes.new("ShaderNodeMapping")
        mapping.inputs["Scale"].default_value = (0.14, 0.14, 0.14)
        nt.links.new(tex_coord.outputs["Object"], mapping.inputs["Vector"])
        img = bpy.data.images.load(str(albedo_path), check_existing=True)
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = img
        tex.projection = "BOX"
        tex.projection_blend = 0.20
        nt.links.new(mapping.outputs["Vector"], tex.inputs["Vector"])
        rock_col_out = tex.outputs["Color"]

        if normal_path.exists():
            n_img = bpy.data.images.load(str(normal_path), check_existing=True)
            n_img.colorspace_settings.name = "Non-Color"
            n_tex = nt.nodes.new("ShaderNodeTexImage")
            n_tex.image = n_img
            n_tex.projection = "BOX"
            n_tex.projection_blend = 0.20
            nt.links.new(mapping.outputs["Vector"], n_tex.inputs["Vector"])
            nmap = nt.nodes.new("ShaderNodeNormalMap")
            nmap.inputs["Strength"].default_value = 0.85
            nt.links.new(n_tex.outputs["Color"], nmap.inputs["Color"])
            nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    # Multiply rock color by baked crevice AO (R)
    ao_mix = nt.nodes.new("ShaderNodeMix")
    ao_mix.data_type = "RGBA"
    ao_mix.blend_type = "MULTIPLY"
    ao_mix.inputs["Factor"].default_value = 0.85
    if rock_col_out is not None:
        nt.links.new(rock_col_out, ao_mix.inputs["A"])
    else:
        ao_mix.inputs["A"].default_value = (0.18, 0.21, 0.26, 1.0)
    nt.links.new(sep_vc.outputs["Red"], ao_mix.inputs["B"])

    # Snow mask strictly on upward horizontal ledges (normal.z > 0.62)
    snow_ramp = nt.nodes.new("ShaderNodeMapRange")
    snow_ramp.inputs["From Min"].default_value = 0.58
    snow_ramp.inputs["From Max"].default_value = 0.80
    nt.links.new(sep_n.outputs["Z"], snow_ramp.inputs["Value"])

    final_mix = nt.nodes.new("ShaderNodeMix")
    final_mix.data_type = "RGBA"
    final_mix.inputs["B"].default_value = (0.86, 0.90, 0.95, 1.0)
    nt.links.new(snow_ramp.outputs["Result"], final_mix.inputs["Factor"])
    nt.links.new(ao_mix.outputs["Result"], final_mix.inputs["A"])
    nt.links.new(final_mix.outputs["Result"], bsdf.inputs["Base Color"])
    return mat


def create_cleaved_granite_slab(scale_xyz, loc, rot_deg, dip_vec, num_cuts, seed):
    """Create one sharp, angular, planar-cleaved alpine granite slab using exact bmesh bisect planes.
    Produces crisp flat fracture faces, stepped top/side shelves, and razor dihedral ridges — NEVER a smooth sphere!"""
    rng = random.Random(seed)
    bm = bmesh.new()
    # Start from a crisp solid rectangular prism (already has true rock planes!)
    bmesh.ops.create_cube(bm, size=2.0)
    for v in bm.verts:
        v.co.x *= scale_xyz[0]
        v.co.y *= scale_xyz[1]
        v.co.z *= scale_xyz[2]

    # Taper top slightly like a real fractured mountain rock block (broader grounded base, angular crest!)
    for v in bm.verts:
        tz = max(0.0, min(1.0, (v.co.z / max(0.01, scale_xyz[2]) + 1.0) * 0.5))
        taper = 1.08 - 0.34 * (tz ** 1.3)
        v.co.x *= taper
        v.co.y *= taper

    # Slice with sharp geological cleavage planes:
    #   - Steep oblique shear planes (chiseled dihedral cliff faces!)
    #   - Tilted bedding / strata top planes (flat snow-catching alpine ledges!)
    #   - Cross-joint corner fractures (eliminates boxy 90-deg cube corners!)
    avg_r = (scale_xyz[0] + scale_xyz[1] + scale_xyz[2]) / 3.0
    for c in range(num_cuts):
        kind = c % 3
        if kind == 0:
            # Steep diagonal rock shear plane (conservatively slices outer 10..28% so blocks stay proud & overlapping!)
            ang = rng.uniform(0, math.tau)
            elev = rng.uniform(0.02, 0.55)
            n = Vector((math.cos(ang), math.sin(ang), elev)).normalized()
            dist_frac = rng.uniform(0.72, 0.90)
        elif kind == 1:
            # Tilted tectonic bedding / shelf plane (flat snow-catching alpine ledges on upper half!)
            n = (dip_vec + Vector((rng.uniform(-0.32, 0.32), rng.uniform(-0.32, 0.32), rng.uniform(0.55, 1.0)))).normalized()
            dist_frac = rng.uniform(0.70, 0.90)
        else:
            # Steep vertical-ish cross-joint fracture cutting cube corners into natural rock dihedral facets!
            ang = rng.uniform(0, math.tau)
            elev = rng.uniform(-0.04, 0.26)
            n = Vector((math.cos(ang), math.sin(ang), elev)).normalized()
            dist_frac = rng.uniform(0.74, 0.91)

        # Compute max vertex extent along n so cut slices cleanly off the outer 14..42%
        max_proj = max(v.co.dot(n) for v in bm.verts)
        min_proj = min(v.co.dot(n) for v in bm.verts)
        if max_proj - min_proj < 0.25 * avg_r:
            continue
        cut_d = min_proj + (max_proj - min_proj) * dist_frac
        plane_co = n * cut_d

        geom = list(bm.verts) + list(bm.edges) + list(bm.faces)
        res = bmesh.ops.bisect_plane(
            bm, geom=geom, dist=1e-4,
            plane_co=plane_co, plane_no=n,
            clear_outer=True, clear_inner=False
        )
        # Cap the freshly cleaved rock plane cleanly so volume stays 100% solid watertight!
        cut_edges = [e for e in res["geom_cut"] if isinstance(e, bmesh.types.BMEdge)]
        if cut_edges:
            bmesh.ops.edgenet_fill(bm, edges=cut_edges)

    # Transform slab into formation assembly space
    rot_m = Euler([math.radians(a) for a in rot_deg], "XYZ").to_matrix().to_4x4()
    trans_m = Matrix.Translation(Vector(loc)) @ rot_m
    bmesh.ops.transform(bm, matrix=trans_m, verts=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return bm


def chisel_fractured_surface(obj, dip_vec: Vector, strata_freq: float, strata_amp: float,
                             fracture_amp: float, chip_amp: float, seed: int):
    """Apply sharp angular geological rock chiseling directly onto the high-res voxel-fused mesh:
      - Asymmetric sawtooth strata ledges (crisp horizontal benches + steep undercut faces)
      - Sharp Voronoi-like ridged cleavage planes (flat planes + crisp crests, ZERO blobby sine hills!)
      - Deep V-shaped tectonic fracture cracks cutting across the rock mass
      - Crisp chipped angular stone micro-relief
    """
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.normal_update()

    # Pre-build deterministic 3D fracture-cell feature points for sharp cellular planar bevels!
    rng = random.Random(seed + 991)
    bb = [Vector(c) for c in obj.bound_box]
    min_v = Vector((min(p.x for p in bb), min(p.y for p in bb), min(p.z for p in bb)))
    max_v = Vector((max(p.x for p in bb), max(p.y for p in bb), max(p.z for p in bb)))
    dims = max_v - min_v
    span = max(dims.x, dims.y, dims.z, 1.0)

    # Generate 28 fracture cleavage planes in formation space for secondary rock facet chiseling
    crack_planes = []
    for k in range(22):
        # Mix vertical joints and tilted bedding cracks
        if k < 10:
            ang = rng.uniform(0, math.tau)
            pn = Vector((math.cos(ang), math.sin(ang), rng.uniform(-0.22, 0.25))).normalized()
        else:
            pn = (dip_vec + Vector((rng.uniform(-0.45, 0.45), rng.uniform(-0.45, 0.45), rng.uniform(0.6, 1.1)))).normalized()
        pt = Vector((
            rng.uniform(min_v.x, max_v.x),
            rng.uniform(min_v.y, max_v.y),
            rng.uniform(min_v.z + dims.z * 0.15, max_v.z),
        ))
        width = rng.uniform(0.032, 0.075) * span
        depth = rng.uniform(0.016, 0.042) * span
        crack_planes.append((pt, pn, width, depth))

    off1 = Vector((seed * 1.37, seed * 2.19, seed * 0.73))
    off2 = Vector((seed * 3.11, seed * 0.67, seed * 1.93))
    dip_n = dip_vec.normalized()

    for v in bm.verts:
        p = v.co
        n = v.normal
        # Normalized coordinates for scale-consistent sculpting
        q = p / max(1.0, span * 0.38)

        # 1. Stepped asymmetric geological strata ledges (flat top shelf, steep undercut bottom!)
        bed = p.dot(dip_n) * strata_freq
        warp = noise.noise(q * 0.85 + off1) * 0.36
        ph = (bed + warp) % 1.0
        # Smooth-cornered sawtooth rock ledge step: steep bottom face (0..0.24), terraced back (0.24..1.0)
        if ph < 0.24:
            u_s = ph / 0.24
            ledge = -1.0 + (u_s * u_s * (3.0 - 2.0 * u_s)) * 2.0
        else:
            u_s = (ph - 0.24) / 0.76
            ledge = 1.0 - u_s * 1.45
        # Only push ledges laterally (horizontal rock strata jutting out of walls, not bubbling flat tops!)
        horiz_mask = max(0.0, 1.0 - abs(n.z) * 0.85)
        horiz_dir = Vector((n.x, n.y, n.z * 0.14))
        if horiz_dir.length > 1e-4:
            horiz_dir.normalize()

        # 2. Sharp ridged multifractal granite planes (angular crests, crisp concavities)
        r1 = 1.0 - abs(noise.noise(q * 1.45 + off1))
        r2 = 1.0 - abs(noise.noise(q * 3.15 + off2))
        ridge = ((r1 ** 1.6) * 0.68 + (r2 ** 1.4) * 0.32 - 0.44) * fracture_amp

        # 3. Sharp V-shaped tectonic fracture crevices cutting across slabs
        crack_disp = 0.0
        for pt, pn, cw, cd in crack_planes:
            dist = abs((p - pt).dot(pn))
            if dist < cw:
                t = 1.0 - dist / cw
                crack_disp -= cd * (t * t) * 0.38

        # 4. Crisp chipped high-frequency stone roughness
        chip = (noise.noise(q * 6.5 + off2 * 1.7) * 0.6 + (1.0 - abs(noise.noise(q * 11.0 + off1))) * 0.4 - 0.25) * chip_amp

        # Taper displacement smoothly near bottom buried base so skirt stays solidly grounded
        above_skirt = max(0.0, min(1.0, (p.z - min_v.z) / max(0.2, dims.z * 0.22)))
        total_n_disp = (ridge + chip + crack_disp) * above_skirt
        v.co = p + n * total_n_disp + horiz_dir * (ledge * strata_amp * horiz_mask * above_skirt)

    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()


def keep_largest_connected_island(obj):
    """Delete any small detached rock islands after voxel remesh so ZERO floating chunks can ever exist!"""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bm.verts.ensure_lookup_table()
    visited = set()
    components = []
    for v in bm.verts:
        if v.index in visited:
            continue
        comp = []
        stack = [v]
        visited.add(v.index)
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.link_edges:
                ov = e.other_vert(cur)
                if ov.index not in visited:
                    visited.add(ov.index)
                    stack.append(ov)
        components.append(comp)
    if len(components) > 1:
        components.sort(key=len, reverse=True)
        to_del = [v for comp in components[1:] for v in comp]
        print(f"    Removed {len(components) - 1} detached island(s) ({len(to_del)} verts) from {obj.name}")
        bmesh.ops.delete(bm, geom=to_del, context="VERTS")
        bm.to_mesh(obj.data)
        obj.data.update()
    bm.free()


def bake_sharp_normals_and_geological_vcolors(obj, sharp_deg: float, mat_override):
    """Recalculate outward manifold topology, compute crisp angle-split beveled rock normals
    (razor-sharp ridges >= sharp_deg, smooth curved faces < sharp_deg — zero clay look!),
    and bake 4-channel geological vertex colors:
      R = Deep Geometric Crevice AO (0.24 crevices .. 1.0 crests)
      G = Horizontal Ledge Snow-Shelf Mask (flat upward shelves catch thick snow!)
      B = Ground-Collar Snow-Drift Skirt Height (0 buried root .. 1 above base)
      A = Sharp Convex Ridge Edge-Wear Mask (highlights weathered granite edges!)
    """
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.002)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.edges.ensure_lookup_table()
    bm.faces.ensure_lookup_table()
    bm.verts.ensure_lookup_table()

    # Verify outward winding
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
    span_z = max(0.3, max_z - min_z)
    above_ground_h = max(0.3, max_z)

    # Precompute per-vertex true geometric concavity (crevice AO) and convexity (sharp ridge edge-wear!)
    vert_ao = {}
    vert_edge = {}
    for v in bm.verts:
        vn = v.normal
        # Signed curvature across linked edges + dihedral face-angle max
        dot_sum = 0.0
        n_links = 0
        max_convex_angle = 0.0
        max_concave_angle = 0.0
        for e in v.link_edges:
            ov = e.other_vert(v)
            d = ov.co - v.co
            if d.length > 1e-4:
                # Positive = neighbors lie IN FRONT of normal (concave crevice!); negative = convex ridge!
                dot_sum += d.normalized().dot(vn)
                n_links += 1
            if len(e.link_faces) == 2:
                f0, f1 = e.link_faces[0], e.link_faces[1]
                ang = f0.normal.angle(f1.normal, 0.0)
                mid_diff = (f1.calc_center_median() - f0.calc_center_median())
                is_concave = mid_diff.dot(f0.normal) > 0.0
                if is_concave:
                    max_concave_angle = max(max_concave_angle, ang)
                else:
                    max_convex_angle = max(max_convex_angle, ang)

        curv = dot_sum / max(1, n_links)  # >0 concave crevice, <0 convex edge
        concavity = max(0.0, min(1.0, curv * 2.6 + (max_concave_angle / math.pi) * 0.85))
        convexity = max(0.0, min(1.0, (-curv) * 2.5 + max(0.0, max_convex_angle - 0.35) * 1.15))

        hz = (v.co.z - min_z) / span_z
        # Deep crisp crevice AO in chimneys, overhangs, and fracture cracks; bright crests!
        ao = max(0.24, min(1.0, (0.64 + 0.36 * hz) * (1.0 - 0.62 * concavity)))
        vert_ao[v.index] = ao
        vert_edge[v.index] = convexity

    # Compute crisp angle-threshold split loop normals (smooth < sharp_deg, razor faceted >= sharp_deg!)
    sharp_cos = math.cos(math.radians(sharp_deg))
    loop_normals = []
    col_layer = bm.loops.layers.color.verify()
    uv_layer = bm.loops.layers.uv.verify()

    for f in bm.faces:
        fn = f.normal.normalized()
        an = Vector((abs(fn.x), abs(fn.y), abs(fn.z)))
        for lp in f.loops:
            v = lp.vert
            # Average face normals of adjacent faces within sharp_deg of this face!
            acc_n = Vector((0.0, 0.0, 0.0))
            for af in v.link_faces:
                afn = af.normal.normalized()
                if fn.dot(afn) >= sharp_cos:
                    acc_n += afn * max(1e-5, af.calc_area())
            sn = acc_n.normalized() if acc_n.length > 1e-5 else fn
            loop_normals.append(sn)

            hz = (v.co.z - min_z) / span_z
            ao = vert_ao[v.index]
            edge_wear = vert_edge[v.index]
            # Ledge snow bias: strong on upward horizontal strata steps (sn.z > 0.45), low on sheer cliffs!
            up_shelf = max(0.0, min(1.0, (sn.z - 0.35) / 0.45))
            snow_bias = max(0.10, min(1.0, up_shelf * 0.72 + hz * 0.28))
            collar = max(0.0, min(1.0, (v.co.z + 0.05 * above_ground_h) / (0.38 * above_ground_h)))
            lp[col_layer] = (ao, snow_bias, collar, edge_wear)

            # Triplanar-aligned fallback UVs (shader uses world triplanar, UVs stay clean for baking/inspection)
            if an.z >= an.x and an.z >= an.y:
                lp[uv_layer].uv = (v.co.x * 0.16, v.co.y * 0.16)
            elif an.x >= an.y:
                lp[uv_layer].uv = (v.co.y * 0.16, v.co.z * 0.16)
            else:
                lp[uv_layer].uv = (v.co.x * 0.16, v.co.z * 0.16)

    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()

    # Apply crisp custom split normals so Unity imports sharp granite facets verbatim!
    for p in obj.data.polygons:
        p.use_smooth = True
    obj.data.normals_split_custom_set(loop_normals)
    obj.data.materials.clear()
    obj.data.materials.append(mat_override)

    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    print(f"  Topology check {obj.name:28s}: tris={tris:5d}, boundary={boundary}, non_man={non_man}, inward={inward}")
    assert boundary == 0, f"ERROR: {obj.name} is NOT watertight (boundary={boundary})!"
    assert non_man == 0, f"ERROR: {obj.name} has non-manifold edges ({non_man})!"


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
        mesh_smooth_type="OFF",
        use_mesh_modifiers=True,
        use_tspace=True,
        colors_type="SRGB",
        path_mode="AUTO",
    )


def build_rock_archetype(out_base: str, slabs: list, dip_vec: Vector, target_size_m: float,
                         buried_ratio: float, voxel_size: float,
                         strata_freq: float, strata_amp: float, fracture_amp: float, chip_amp: float,
                         lod0_tris: int, lod1_tris: int, sharp_deg: float, seed: int, mat_override):
    """Assemble interlocking planar-cleaved granite slabs, voxel-fuse into a 100% solid watertight
    manifold, chisel crisp stratified fractures (ZERO smooth clay blurring!), decimate cleanly to
    LOD0 & LOD1, bake angle-split rock normals + 4-channel geological vertex colors, and export FBX."""
    master = bmesh.new()
    for idx, (loc, scale_xyz, rot_deg, num_cuts) in enumerate(slabs):
        sub = create_cleaved_granite_slab(scale_xyz, loc, rot_deg, dip_vec, num_cuts, seed + idx * 137)
        vmap = {v.index: master.verts.new(v.co) for v in sub.verts}
        for f in sub.faces:
            try:
                master.faces.new([vmap[v.index] for v in f.verts])
            except ValueError:
                pass
        sub.free()

    mesh = bpy.data.meshes.new(out_base)
    master.to_mesh(mesh)
    master.free()
    obj = bpy.data.objects.new(out_base, mesh)
    bpy.context.collection.objects.link(obj)

    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Normalize overall scale & bury bottom skirt cleanly below z=0
    bb = [Vector(c) for c in obj.bound_box]
    min_v = Vector((min(p.x for p in bb), min(p.y for p in bb), min(p.z for p in bb)))
    max_v = Vector((max(p.x for p in bb), max(p.y for p in bb), max(p.z for p in bb)))
    dims = max_v - min_v
    scale = target_size_m / max(dims.x, dims.y, dims.z, 0.001)
    pivot = Vector(((min_v.x + max_v.x) * 0.5, (min_v.y + max_v.y) * 0.5, min_v.z + dims.z * buried_ratio))
    for v in obj.data.vertices:
        v.co = (v.co - pivot) * scale
    obj.data.update()

    # Solid Voxel Remesh fuses interlocking cleaved slabs into 100% solid watertight volume
    rem = obj.modifiers.new("WatertightRemesh", "REMESH")
    rem.mode = "VOXEL"
    rem.voxel_size = voxel_size
    rem.adaptivity = 0.0
    rem.use_smooth_shade = False
    bpy.ops.object.modifier_apply(modifier=rem.name)

    # Guarantee ONE cohesive rock body (zero floating detached fragments ever!)
    keep_largest_connected_island(obj)

    # Chisel sharp strata shelves, V-crevice tectonic cracks, and angular granite ridges directly on high-res mesh!
    chisel_fractured_surface(obj, dip_vec, strata_freq, strata_amp, fracture_amp, chip_amp, seed)

    # Mild spike cleanup removes single-voxel jaggies while keeping crisp angular stone facets!
    sm = obj.modifiers.new("DeSpike", "SMOOTH")
    sm.factor = 0.24
    sm.iterations = 1
    bpy.ops.object.modifier_apply(modifier=sm.name)

    # Re-verify single connected volume & re-seat exact ground pivot after sculpting!
    keep_largest_connected_island(obj)
    bb2 = [Vector(c) for c in obj.bound_box]
    min_z2 = min(p.z for p in bb2)
    max_z2 = max(p.z for p in bb2)
    z_shift = -(min_z2 + (max_z2 - min_z2) * buried_ratio)
    for v in obj.data.vertices:
        v.co.z += z_shift
    obj.data.update()

    # Decimate LOD0 cleanly (preserves sharp cliff silhouette!)
    cur_tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    if cur_tris > lod0_tris + 80:
        dec0 = obj.modifiers.new("Decimate0", "DECIMATE")
        dec0.ratio = min(1.0, lod0_tris / max(1, cur_tris))
        bpy.ops.object.modifier_apply(modifier=dec0.name)

    obj.name = f"{out_base}_LOD0"
    bake_sharp_normals_and_geological_vcolors(obj, sharp_deg, mat_override)
    export_fbx(obj, OUT_DIR / f"{out_base}_LOD0.fbx")

    # Export crisp watertight LOD1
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
    bake_sharp_normals_and_geological_vcolors(lod1, sharp_deg + 4.0, mat_override)
    export_fbx(lod1, OUT_DIR / f"{out_base}_LOD1.fbx")
    lod1.hide_render = True
    lod1.hide_viewport = True
    return obj


def render_qa_showcase(hero_objs):
    """Render a sunlit alpine studio QA lineup of all 7 sculpted granite formations."""
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1920
    scene.render.resolution_y = 1080
    scene.render.filepath = str(QA_OUT)

    # Clear alpine morning lighting matching Backcountry (27 deg elevation sun + cool blue sky)
    world = bpy.data.worlds.new("AlpineQA")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.36, 0.54, 0.78, 1.0)
        bg.inputs[1].default_value = 0.85

    sun_data = bpy.data.lights.new("Sun", type="SUN")
    sun_data.energy = 4.5
    sun_data.color = (1.0, 0.94, 0.86)
    sun = bpy.data.objects.new("Sun", sun_data)
    sun.rotation_euler = Euler((math.radians(63.0), math.radians(15.0), math.radians(-130.0)), "XYZ")
    bpy.context.collection.objects.link(sun)

    # Snow ground plane
    bpy.ops.mesh.primitive_plane_add(size=180.0, location=(0, 0, 0))
    ground = bpy.context.active_object
    gmat = bpy.data.materials.new("SnowPlane")
    gmat.use_nodes = True
    gmat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.85, 0.89, 0.94, 1.0)
    gmat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.75
    ground.data.materials.append(gmat)

    # Position all 7 archetypes cleanly in two staggered rows so every single rock silhouette is crystal clear!
    placements = [
        # Front row (smaller boulders & crags)
        (-13.0, -7.5, 0.0, 15.0),   # BoulderA
        ( -6.5, -7.5, 0.0, -20.0),  # BoulderB
        (  0.5, -7.5, 0.0, 35.0),   # BoulderC
        (  9.0, -5.5, 0.0, -15.0),  # Crag
        # Back row (monumental outcrop, cliff buttress, ridge spire)
        (-21.0,  9.5, 0.0, 12.0),   # Outcrop
        (  0.0, 13.5, 0.0, -8.0),   # CliffButtress
        ( 22.0, 11.5, 0.0, 22.0),   # RidgeSpire
    ]
    for obj, (x, y, z, yaw) in zip(hero_objs, placements):
        obj.location = (x, y, z)
        obj.rotation_euler = Euler((0, 0, math.radians(yaw)), "XYZ")

    cam_data = bpy.data.cameras.new("QACam")
    cam_data.lens = 36.0
    cam = bpy.data.objects.new("QACam", cam_data)
    cam.location = (0.0, -34.0, 11.5)
    direction = Vector((0.0, 4.0, 4.2)) - cam.location
    cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    bpy.ops.render.render(write_still=True)
    print(f"Rendered 7-archetype Blender rock QA sheet -> {QA_OUT}")


def main():
    clear_scene()
    mat_rock = make_preview_rock_mat()
    print("=== Sculpting 7 Sharp-Faceted Watertight Alpine Granite Archetypes ===")

    heroes = []

    # 1. AlpineBoulderA (4.0 m) — Proud cleaved angular granite erratic block (crisp flat shear faces + split ridge!)
    boulder_a_slabs = [
        (( 0.00,  0.00,  0.55), (1.75, 1.38, 1.55), (  8, -11,  14), 10),
        ((-0.72,  0.24,  0.22), (1.28, 1.10, 1.22), ( -8,   9, -28),  9),
        (( 0.68, -0.22,  0.10), (1.25, 1.08, 1.10), (  6,  12,  42),  9),
        (( 0.00,  0.00, -0.45), (1.98, 1.58, 0.95), (  0,   0,   6),  6),
    ]
    heroes.append(build_rock_archetype(
        "AlpineBoulderA", boulder_a_slabs, Vector((0.28, -0.16, 0.95)), 4.0, 0.22, 0.046,
        strata_freq=1.25, strata_amp=0.042, fracture_amp=0.080, chip_amp=0.026,
        lod0_tris=1900, lod1_tris=540, sharp_deg=36.0, seed=6101, mat_override=mat_rock
    ))

    # 2. AlpineBoulderB (4.8 m) — Proud stratified slanted gneiss slab with crisp bedding steps & overhang!
    boulder_b_slabs = [
        (( 0.00,  0.00,  0.48), (2.25, 1.50, 1.55), ( 12, -16,  10), 10),
        ((-0.82,  0.18,  0.72), (1.62, 1.22, 1.30), ( 10, -14, -14),  9),
        (( 0.88, -0.25,  0.22), (1.52, 1.26, 1.18), (  8, -12,  26),  9),
        (( 0.12,  0.42, -0.15), (1.88, 1.38, 1.05), (  4,  -6,  -8),  8),
        (( 0.00,  0.00, -0.58), (2.40, 1.78, 0.92), (  0,   0,   4),  6),
    ]
    heroes.append(build_rock_archetype(
        "AlpineBoulderB", boulder_b_slabs, Vector((0.36, 0.14, 0.92)), 4.8, 0.22, 0.054,
        strata_freq=1.40, strata_amp=0.065, fracture_amp=0.095, chip_amp=0.032,
        lod0_tris=2050, lod1_tris=580, sharp_deg=35.0, seed=6202, mat_override=mat_rock
    ))

    # 3. AlpineBoulderC (3.8 m) — Frost-shattered angular talus wedge cluster (3 tight overlapping granite splinters!)
    boulder_c_slabs = [
        ((-0.38,  0.08,  0.52), (1.35, 1.05, 1.42), ( 14, -10,  22), 10),
        (( 0.56, -0.16,  0.30), (1.18, 0.98, 1.15), (-12,  14, -32),  9),
        (( 0.10,  0.48,  0.18), (1.12, 1.00, 1.02), (  8,  12,  58),  9),
        (( 0.04,  0.04, -0.35), (1.78, 1.48, 0.88), (  0,   0,  10),  6),
    ]
    heroes.append(build_rock_archetype(
        "AlpineBoulderC", boulder_c_slabs, Vector((-0.24, 0.22, 0.94)), 3.8, 0.21, 0.044,
        strata_freq=1.50, strata_amp=0.042, fracture_amp=0.080, chip_amp=0.025,
        lod0_tris=1800, lod1_tris=500, sharp_deg=35.0, seed=6303, mat_override=mat_rock
    ))

    # 4. AlpineCrag (9.0 m) — Dramatic proud jagged alpine granite fin / jutting tooth with stepped shoulders!
    crag_slabs = [
        (( 0.00,  0.00,  2.10), (1.85, 1.50, 3.85), (  8, -10,  12), 11),  # Tall razor central fin
        ((-1.05,  0.28,  0.85), (1.65, 1.38, 2.75), (  6, -12, -20), 10),  # Stepped left buttress tooth
        (( 1.15, -0.34,  0.60), (1.68, 1.35, 2.40), ( 10,  -8,  30), 10),  # Stepped right shoulder
        ((-0.20, -0.92,  0.10), (1.75, 1.35, 1.95), ( -6,  -8,  16),  9),  # Jutting front rib
        (( 0.24,  1.00,  0.35), (1.80, 1.45, 2.25), (  8,   8, -14),  9),  # Deep rear mountain root
        (( 0.00,  0.00, -1.10), (2.80, 2.40, 1.75), (  0,   0,   0),  7),  # Solid grounded plinth
    ]
    heroes.append(build_rock_archetype(
        "AlpineCrag", crag_slabs, Vector((0.32, -0.18, 0.93)), 9.0, 0.25, 0.088,
        strata_freq=0.85, strata_amp=0.12, fracture_amp=0.18, chip_amp=0.050,
        lod0_tris=2700, lod1_tris=760, sharp_deg=34.0, seed=6404, mat_override=mat_rock
    ))

    # 5. AlpineOutcrop (16.0 m) — Monumental cohesive multi-tiered stratified granite cliff bastion!
    outcrop_slabs = [
        (( 0.00,  0.00,  2.00), (4.60, 2.95, 3.85), (  8, -10,  10), 11),  # Central tiered bastion
        ((-2.65,  0.42,  1.10), (3.40, 2.50, 3.10), (  6, -11, -16), 10),  # Left stepped wing (deeply overlaps!)
        (( 2.75, -0.35,  0.95), (3.45, 2.55, 2.95), (  9,  -8,  22), 10),  # Right stepped wing
        ((-1.25, -1.40,  0.15), (3.10, 2.25, 2.45), ( -6,  -9, -28),  9),  # Protruding lower nose rib
        (( 1.35,  1.45,  0.45), (3.25, 2.35, 2.65), (  7,   8,  34),  9),  # Rear anchor block
        (( 0.35,  0.12,  3.50), (3.00, 2.05, 2.40), ( 10, -11, -10), 10),  # Upper jagged brow crest
        ((-1.75,  0.30,  2.55), (2.45, 1.85, 2.05), (  6,  -9,  16),  9),  # Secondary snow-ledge crest
        (( 0.00,  0.00, -1.35), (6.10, 4.30, 2.30), (  0,   0,   4),  7),  # Broad deep buried foundation
    ]
    heroes.append(build_rock_archetype(
        "AlpineOutcrop", outcrop_slabs, Vector((0.30, -0.15, 0.94)), 16.0, 0.25, 0.145,
        strata_freq=0.58, strata_amp=0.20, fracture_amp=0.30, chip_amp=0.08,
        lod0_tris=3500, lod1_tris=940, sharp_deg=34.0, seed=6505, mat_override=mat_rock
    ))

    # 6. AlpineCliffButtress (27.0 m) — HUGE cohesive jutting 3D mountain cliff-wall rib & overhanging granite face!
    buttress_slabs = [
        (( 0.00, -0.80,  2.50), (5.40, 4.60, 8.10), (  9,  -8,   6), 11),  # Hero central cliff rib
        ((-4.60, -0.25,  1.45), (4.80, 4.20, 6.80), (  7, -10, -12), 10),  # Left flanking cliff buttress
        (( 4.85, -0.35,  1.15), (4.95, 4.25, 6.50), ( 10,  -6,  16), 10),  # Right flanking cliff buttress
        ((-2.15, -2.55, -0.60), (4.10, 3.60, 4.85), ( 12,  -8, -18), 10),  # Jutting left prow
        (( 2.55, -2.35, -0.95), (3.95, 3.50, 4.55), ( 10,  -7,  20), 10),  # Jutting right prow
        ((-0.95,  0.55,  5.60), (4.60, 3.90, 4.20), (  8, -10,  -8), 10),  # Upper spire brow (fused into central rib!)
        (( 3.45,  0.80,  4.45), (4.30, 3.70, 3.95), (  7,  -8,  14), 10),  # East crown shoulder
        (( 0.00,  2.85,  0.60), (9.80, 5.40, 7.60), (  4,   0,   0),  8),  # Deep rear mountain-embedding wedge
        (( 0.00,  0.65, -4.10), (10.50, 6.40, 4.10), ( 0,   0,   2),  7),  # Deep buried base apron
    ]
    heroes.append(build_rock_archetype(
        "AlpineCliffButtress", buttress_slabs, Vector((0.34, -0.14, 0.93)), 27.0, 0.27, 0.22,
        strata_freq=0.35, strata_amp=0.34, fracture_amp=0.46, chip_amp=0.12,
        lod0_tris=4200, lod1_tris=1150, sharp_deg=34.0, seed=6606, mat_override=mat_rock
    ))

    # 7. AlpineRidgeSpire (24.0 m) — Jagged asymmetric Teton arête & razor peak teeth (never a flat box top!)
    spire_slabs = [
        (( 0.00,  0.00,  5.60), (2.70, 2.25, 8.80), ( 22, -26,   8), 13),  # Dramatic tilted razor summit horn!
        ((-3.40,  0.30,  3.20), (3.10, 2.50, 6.40), ( 18, -22, -14), 12),  # Secondary west jagged peak tooth
        (( 3.80, -0.25,  2.10), (3.20, 2.55, 5.40), ( 20, -18,  18), 12),  # East stepped ridge tooth
        ((-6.40,  0.55,  0.65), (3.20, 2.65, 4.10), ( 12, -16, -20), 10),  # Descending west ridge shoulder
        (( 6.30, -0.45,  0.20), (3.10, 2.55, 3.70), ( 14, -14,  22), 10),  # Descending east ridge shoulder
        (( 0.25, -1.70,  1.10), (3.60, 2.55, 5.10), ( 18, -12,   6), 11),  # Steep front granite rib
        (( 0.00,  1.95,  0.80), (4.20, 2.95, 5.20), (-10, -12,  -6), 10),  # Deep rear anchor rib
        (( 0.00,  0.00, -2.50), (9.20, 4.80, 3.80), (  0,   0,   0),  7),  # Deep ridge-saddle anchor skirt
    ]
    heroes.append(build_rock_archetype(
        "AlpineRidgeSpire", spire_slabs, Vector((0.46, -0.14, 0.88)), 24.0, 0.26, 0.19,
        strata_freq=0.38, strata_amp=0.26, fracture_amp=0.38, chip_amp=0.10,
        lod0_tris=3600, lod1_tris=980, sharp_deg=34.0, seed=6719, mat_override=mat_rock
    ))

    render_qa_showcase(heroes)
    print("\n=== All 7 sharp-faceted watertight alpine granite archetypes exported & QA rendered! ===")


if __name__ == "__main__":
    main()
