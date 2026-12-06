r"""Generate sculpted GLB models for all 5 book formats in Blender 5.x for Library Display.

Run headless:
    D:\Misc\Blender\blender.exe --background --python tools/blender/build_books.py

Coordinate mapping (Blender Z-up -> glTF/Godot Y-up via export_yup=True):
    Blender +X  ->  Godot +X  (thickness: -t/2 back cover .. +t/2 front cover)
    Blender +Z  ->  Godot +Y  (height: 0 bottom .. h top)
    Blender -Y  ->  Godot +Z  (spine faces -Y; bulge extends to -Y)
    Blender +Y  ->  Godot -Z  (depth toward fore-edge: 0 .. +w)

Each GLB contains object "Body" (and "Front" in hinge-local space for hinged formats).
BookMeshFactory.cs loads these templates and applies 3-zone (9-slice) vertex fitting so
bevels, board thicknesses, overhangs, and bezels stay crisp across every book's exact
(Thickness, Height, Width) dimensions.
"""

from __future__ import annotations

import math
import os
import bpy
import bmesh
from mathutils import Vector

# Material slot names (matched in BookMeshFactory.cs -> BookRole)
MAT_SPINE = "BookSpine"
MAT_CLOTH = "BookCloth"
MAT_PAGES = "BookPages"
MAT_ENDPAPER = "BookEndpaper"
MAT_ENDPAPER_LIT = "BookEndpaperLit"
MAT_COVER = "BookCover"
MAT_BACK_COVER = "BookBackCover"
MAT_DEVICE = "BookDevice"
MAT_SCREEN = "BookScreen"
MAT_PLASTIC = "BookPlastic"

# Canonical reference dimensions (metres) — mirrored in BookMeshFactory.cs
HC_T, HC_H, HC_W = 0.032, 0.220, 0.145
HC_BOARD, HC_OVERHANG, HC_SPINE_DEPTH, HC_BULGE = 0.0026, 0.0030, 0.0020, 0.0025

PB_T, PB_H, PB_W = 0.022, 0.205, 0.135
PB_COVER, PB_BULGE = 0.0005, 0.0009

MM_T, MM_H, MM_W = 0.026, 0.175, 0.108
MM_COVER, MM_BULGE = 0.0004, 0.0012

EB_T, EB_H, EB_W = 0.011, 0.175, 0.125
EB_BEZEL, EB_CHIN = 0.009, 0.020

AB_T, AB_H, AB_W = 0.016, 0.142, 0.142
AB_LID = 0.0014

MAT_PREVIEW = {
    MAT_SPINE: ((0.55, 0.16, 0.16, 1.0), 0.78, 0.0),
    MAT_CLOTH: ((0.48, 0.14, 0.14, 1.0), 0.82, 0.0),
    MAT_PAGES: ((0.92, 0.88, 0.78, 1.0), 0.92, 0.0),
    MAT_ENDPAPER: ((0.80, 0.74, 0.62, 1.0), 0.90, 0.0),
    MAT_ENDPAPER_LIT: ((0.90, 0.86, 0.77, 1.0), 0.90, 0.0),
    MAT_COVER: ((0.60, 0.18, 0.18, 1.0), 0.70, 0.0),
    MAT_BACK_COVER: ((0.52, 0.16, 0.16, 1.0), 0.75, 0.0),
    MAT_DEVICE: ((0.16, 0.17, 0.19, 1.0), 0.38, 0.1),
    MAT_SCREEN: ((0.79, 0.78, 0.75, 1.0), 0.60, 0.0),
    MAT_PLASTIC: ((0.78, 0.82, 0.86, 1.0), 0.18, 0.0),
}


def reset_scene() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_material(name: str) -> bpy.types.Material:
    mat = bpy.data.materials.new(name=name)
    mat.use_nodes = True
    color, roughness, metallic = MAT_PREVIEW[name]
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf is not None:
        bsdf.inputs["Base Color"].default_value = color
        bsdf.inputs["Roughness"].default_value = roughness
        bsdf.inputs["Metallic"].default_value = metallic
    return mat


def create_mesh_object(name: str, bm: bmesh.types.BMesh, material_names: list[str]) -> bpy.types.Object:
    # Every primitive already carries exact outward CCW winding (add_bevelled_box recalculates per closed box).
    # Do not run global recalc_face_normals across multi-part shells, which flips open/joined quads.
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()

    for mat_name in material_names:
        mesh.materials.append(make_material(mat_name))

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    tri_mod = obj.modifiers.new(name="Triangulate", type="TRIANGULATE")
    tri_mod.quad_method = "BEAUTY"
    bpy.ops.object.modifier_apply(modifier=tri_mod.name)
    return obj


def add_quad_uv(
    bm: bmesh.types.BMesh,
    uv_layer,
    coords: list[tuple[float, float, float]],
    uvs: list[tuple[float, float]],
    mat_idx: int,
    smooth: bool = False,
) -> bmesh.types.BMFace:
    verts = [bm.verts.new(c) for c in coords]
    face = bm.faces.new(verts)
    face.material_index = mat_idx
    face.smooth = smooth
    for loop, uv in zip(face.loops, uvs):
        loop[uv_layer].uv = uv
    return face


def box_world_uv(face: bmesh.types.BMFace, uv_layer, scale: float = 1.0) -> None:
    n = face.normal
    ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
    for loop in face.loops:
        co = loop.vert.co
        if ax >= ay and ax >= az:
            u, v = co.y * scale, co.z * scale
        elif ay >= ax and ay >= az:
            u, v = co.x * scale, co.z * scale
        else:
            u, v = co.x * scale, co.y * scale
        loop[uv_layer].uv = (u, v)


def add_bevelled_box(
    bm: bmesh.types.BMesh,
    uv_layer,
    pmin: tuple[float, float, float],
    pmax: tuple[float, float, float],
    default_mat: int,
    bevel_offset: float = 0.0,
    bevel_segments: int = 2,
    bevel_edge_filter=None,
    face_classifier=None,
    smooth_bevel: bool = True,
) -> list[bmesh.types.BMFace]:
    """Creates a box in an isolated temp bmesh, bevels chosen edges, classifies faces/UVs, and merges."""
    x0, y0, z0 = pmin
    x1, y1, z1 = pmax
    tmp = bmesh.new()
    verts = [
        tmp.verts.new((x0, y0, z0)),
        tmp.verts.new((x1, y0, z0)),
        tmp.verts.new((x1, y1, z0)),
        tmp.verts.new((x0, y1, z0)),
        tmp.verts.new((x0, y0, z1)),
        tmp.verts.new((x1, y0, z1)),
        tmp.verts.new((x1, y1, z1)),
        tmp.verts.new((x0, y1, z1)),
    ]
    quads = [
        (0, 3, 2, 1),  # -Z
        (4, 5, 6, 7),  # +Z
        (0, 1, 5, 4),  # -Y
        (2, 3, 7, 6),  # +Y
        (0, 4, 7, 3),  # -X
        (1, 2, 6, 5),  # +X
    ]
    for q in quads:
        tmp.faces.new([verts[i] for i in q])
    bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)

    if bevel_offset > 0.0:
        edges = list(tmp.edges) if bevel_edge_filter is None else [e for e in tmp.edges if bevel_edge_filter(e)]
        if edges:
            bmesh.ops.bevel(
                tmp,
                geom=edges,
                offset=bevel_offset,
                offset_type="OFFSET",
                segments=bevel_segments,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
            bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)

    created_faces: list[bmesh.types.BMFace] = []
    vert_map = {v: bm.verts.new(v.co) for v in tmp.verts}
    for tf in tmp.faces:
        tf.normal_update()
        normal = tf.normal.copy()
        center = tf.calc_center_median()
        res = face_classifier(normal, center) if face_classifier is not None else (default_mat, None, False)
        if res is None:
            continue
        mat_idx, uv_fn, is_smooth = res
        f = bm.faces.new([vert_map[v] for v in tf.verts])
        f.material_index = mat_idx
        f.smooth = is_smooth if is_smooth is not None else (smooth_bevel and max(abs(normal.x), abs(normal.y), abs(normal.z)) < 0.99)
        if uv_fn is not None:
            for loop in f.loops:
                loop[uv_layer].uv = uv_fn(loop.vert.co)
        else:
            f.normal_update()
            box_world_uv(f, uv_layer, scale=1.0)
        created_faces.append(f)

    tmp.free()
    return created_faces


def spine_y_profile(x: float, t: float, bulge: float, groove_depth: float = 0.0) -> float:
    """Blender Y of the curved spine surface (negative Y extends forward toward viewer/+Z in Godot)."""
    r = 2.0 * x / t
    y = -bulge * (1.0 - r * r)
    if groove_depth > 0.0:
        # Subtle French-joint hinge groove near x = +/- 0.84*(t/2)
        dist = abs(abs(r) - 0.84)
        if dist < 0.09:
            groove = math.cos((dist / 0.09) * (math.pi * 0.5))
            y += groove_depth * groove * groove
    return y


def add_curved_spine(
    bm: bmesh.types.BMesh,
    uv_layer,
    h: float,
    t: float,
    spine_depth: float,
    bulge: float,
    segments: int,
    mat_spine: int,
    mat_cloth: int,
    groove_depth: float = 0.0,
) -> None:
    """Builds a smooth curved spine facing -Y (Godot +Z) with sealed head/tail caps and side walls."""
    xs = [(-t / 2.0) + (t * i / segments) for i in range(segments + 1)]
    ys = [spine_y_profile(x, t, bulge, groove_depth) for x in xs]

    # Shared vertices along the curved spine so smooth shading interpolates seamlessly across segments.
    v_bot = [bm.verts.new((xs[i], ys[i], 0.0)) for i in range(segments + 1)]
    v_top = [bm.verts.new((xs[i], ys[i], h)) for i in range(segments + 1)]

    # Outer spine strips (smooth shading across curve, facing -Y / Godot +Z)
    for i in range(segments):
        u0, u1 = i / segments, (i + 1) / segments
        face = bm.faces.new([v_bot[i], v_bot[i + 1], v_top[i + 1], v_top[i]])
        face.material_index = mat_spine
        face.smooth = True
        for loop, uv_coord in zip(face.loops, [(u0, 0.0), (u1, 0.0), (u1, 1.0), (u0, 1.0)]):
            loop[uv_layer].uv = uv_coord

    # Sealed head/tail caps (separate vertices so sharp 90-degree edges stay crisp)
    for i in range(segments):
        x0, x1 = xs[i], xs[i + 1]
        y0, y1 = ys[i], ys[i + 1]
        # Top cap (+Z)
        add_quad_uv(
            bm, uv_layer,
            [(x0, y0, h), (x1, y1, h), (x1, spine_depth, h), (x0, spine_depth, h)],
            [(x0, y0), (x1, y1), (x1, spine_depth), (x0, spine_depth)],
            mat_cloth,
            smooth=False,
        )
        # Bottom cap (-Z)
        add_quad_uv(
            bm, uv_layer,
            [(x0, spine_depth, 0.0), (x1, spine_depth, 0.0), (x1, y1, 0.0), (x0, y0, 0.0)],
            [(x0, spine_depth), (x1, spine_depth), (x1, y1), (x0, y0)],
            mat_cloth,
            smooth=False,
        )

    # Sealed left (-X) and right (+X) spine side walls across y in [0, spine_depth]
    add_quad_uv(
        bm, uv_layer,
        [(-t / 2.0, spine_depth, 0.0), (-t / 2.0, 0.0, 0.0), (-t / 2.0, 0.0, h), (-t / 2.0, spine_depth, h)],
        [(spine_depth, 0.0), (0.0, 0.0), (0.0, h), (spine_depth, h)],
        mat_cloth,
    )
    add_quad_uv(
        bm, uv_layer,
        [(t / 2.0, 0.0, 0.0), (t / 2.0, spine_depth, 0.0), (t / 2.0, spine_depth, h), (t / 2.0, 0.0, h)],
        [(0.0, 0.0), (spine_depth, 0.0), (spine_depth, h), (0.0, h)],
        mat_cloth,
    )


def add_headband(
    bm: bmesh.types.BMesh,
    uv_layer,
    x0: float,
    x1: float,
    y_back: float,
    z_base: float,
    thickness_y: float,
    height_z: float,
    mat_idx: int,
) -> None:
    """Small rounded woven silk headband/tailband tucked at top/bottom of hardcover spine."""
    add_bevelled_box(
        bm, uv_layer,
        (x0, y_back, z_base),
        (x1, y_back + thickness_y, z_base + height_z),
        default_mat=mat_idx,
        bevel_offset=min(thickness_y, height_z) * 0.28,
        bevel_segments=2,
    )


def build_hardcover() -> list[bpy.types.Object]:
    t, h, w = HC_T, HC_H, HC_W
    board, ov, sd, bulge = HC_BOARD, HC_OVERHANG, HC_SPINE_DEPTH, HC_BULGE

    # ── Body ──────────────────────────────────────────────────────────────────────────────────────
    body_mats = [MAT_SPINE, MAT_CLOTH, MAT_PAGES, MAT_ENDPAPER_LIT, MAT_BACK_COVER]
    s_spine, s_cloth, s_pages, s_end_lit, s_back = 0, 1, 2, 3, 4
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Back board: outer edges bevelled (0.55 mm), outer -X = BackCover, inner +X = EndpaperLit
    def back_board_edge(e):
        # Bevel the outer perimeter edges (not the spine-joining y == sd edges)
        return not (abs(e.verts[0].co.y - sd) < 1e-5 and abs(e.verts[1].co.y - sd) < 1e-5)

    def back_board_face(n: Vector, c: Vector):
        if n.y < -0.95 and abs(c.y - sd) < 1e-4:
            return None  # internal face abutting spine
        if n.x < -0.95:
            return (s_back, lambda co: ((w - co.y) / (w - sd), co.z / h), False)
        if n.x > 0.95:
            return (s_end_lit, None, False)
        return (s_cloth, None, max(abs(n.x), abs(n.y), abs(n.z)) < 0.95)

    add_bevelled_box(
        bm, uv,
        (-t / 2.0, sd, 0.0),
        ((-t / 2.0) + board, w, h),
        default_mat=s_cloth,
        bevel_offset=0.00055,
        bevel_segments=2,
        bevel_edge_filter=back_board_edge,
        face_classifier=back_board_face,
    )

    # Inset page block with subtle rounded fore-edge corners
    def page_edge(e):
        return abs(e.verts[0].co.y - (w - ov)) < 1e-5 and abs(e.verts[1].co.y - (w - ov)) < 1e-5

    def page_face(n: Vector, c: Vector):
        if n.y < -0.95 and abs(c.y - sd) < 1e-4:
            return None
        if n.x < -0.95 and abs(c.x - ((-t / 2.0) + board)) < 1e-4:
            return None
        return (s_pages, None, False)

    add_bevelled_box(
        bm, uv,
        ((-t / 2.0) + board, sd, ov),
        ((t / 2.0) - board, w - ov, h - ov),
        default_mat=s_pages,
        bevel_offset=0.0006,
        bevel_segments=1,
        bevel_edge_filter=page_edge,
        face_classifier=page_face,
    )

    # Rounded spine with subtle French-joint hinge grooves
    add_curved_spine(bm, uv, h, t, sd, bulge, segments=16, mat_spine=s_spine, mat_cloth=s_cloth, groove_depth=0.00028)

    # Inner spine backing (watertight overhang recess + hinge backstrip)
    add_quad_uv(
        bm, uv,
        [((-t / 2.0) + board, sd, 0.0), ((-t / 2.0) + board, sd, h), ((t / 2.0) - board, sd, h), ((t / 2.0) - board, sd, 0.0)],
        [(0.0, 0.0), (0.0, h), (t - 2 * board, h), (t - 2 * board, 0.0)],
        s_end_lit,
    )
    add_quad_uv(
        bm, uv,
        [((t / 2.0) - board, sd, 0.0), ((t / 2.0) - board, sd, h), (t / 2.0, sd, h), (t / 2.0, sd, 0.0)],
        [(0.0, 0.0), (0.0, h), (board, h), (board, 0.0)],
        s_cloth,
    )

    # Woven headbands & tailbands tucked neatly into top/bottom spine recess
    hb_margin = 0.0004
    add_headband(bm, uv, (-t / 2.0) + board + hb_margin, (t / 2.0) - board - hb_margin, sd, h - ov, 0.0022, ov * 0.72, s_end_lit)
    add_headband(bm, uv, (-t / 2.0) + board + hb_margin, (t / 2.0) - board - hb_margin, sd, ov * 0.28, 0.0022, ov * 0.72, s_end_lit)

    body_obj = create_mesh_object("Body", bm, body_mats)

    # ── Front (hinge-local space: origin at (t/2 - board, sd, 0)) ─────────────────────────────────
    front_mats = [MAT_COVER, MAT_CLOTH, MAT_ENDPAPER]
    f_cover, f_cloth, f_end = 0, 1, 2
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    front_w = w - sd

    def front_edge(e):
        return not (abs(e.verts[0].co.y) < 1e-5 and abs(e.verts[1].co.y) < 1e-5)

    def front_face(n: Vector, c: Vector):
        if n.x > 0.95:
            return (f_cover, lambda co: (co.y / front_w, co.z / h), False)
        if n.x < -0.95:
            return (f_end, None, False)
        return (f_cloth, None, max(abs(n.x), abs(n.y), abs(n.z)) < 0.95)

    add_bevelled_box(
        bm_f, uv_f,
        (0.0, 0.0, 0.0),
        (board, front_w, h),
        default_mat=f_cloth,
        bevel_offset=0.00055,
        bevel_segments=2,
        bevel_edge_filter=front_edge,
        face_classifier=front_face,
    )
    front_obj = create_mesh_object("Front", bm_f, front_mats)
    return [body_obj, front_obj]


def build_softcover(t: float, h: float, w: float, cover: float, bulge: float, groove_depth: float, corner_bevel: float) -> list[bpy.types.Object]:
    body_mats = [MAT_SPINE, MAT_CLOTH, MAT_PAGES, MAT_BACK_COVER]
    s_spine, s_cloth, s_pages, s_back = 0, 1, 2, 3
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Flush page block + back cover with subtly rounded fore-edge corners
    def body_edge(e):
        # Round only vertical fore-edge edges (y == w) so spine/back/front remain flush
        return (
            abs(e.verts[0].co.y - w) < 1e-5
            and abs(e.verts[1].co.y - w) < 1e-5
            and abs(e.verts[0].co.x - e.verts[1].co.x) < 1e-5
        )

    def body_face(n: Vector, c: Vector):
        if n.y < -0.95 and abs(c.y - cover) < 1e-4:
            return None
        if n.x < -0.95:
            return (s_back, lambda co: ((w - co.y) / (w - cover), co.z / h), False)
        return (s_pages, None, False)

    add_bevelled_box(
        bm, uv,
        (-t / 2.0, cover, 0.0),
        ((t / 2.0) - cover, w, h),
        default_mat=s_pages,
        bevel_offset=corner_bevel,
        bevel_segments=2,
        bevel_edge_filter=body_edge,
        face_classifier=body_face,
    )

    add_curved_spine(bm, uv, h, t, cover, bulge, segments=10, mat_spine=s_spine, mat_cloth=s_cloth, groove_depth=groove_depth)

    # Seal hinge backstrip behind front cover
    add_quad_uv(
        bm, uv,
        [((t / 2.0) - cover, cover, 0.0), ((t / 2.0) - cover, cover, h), (t / 2.0, cover, h), (t / 2.0, cover, 0.0)],
        [(0.0, 0.0), (0.0, h), (cover, h), (cover, 0.0)],
        s_cloth,
    )

    body_obj = create_mesh_object("Body", bm, body_mats)

    # ── Front cover (hinge-local at (t/2 - cover, cover, 0)) ──────────────────────────────────────
    front_mats = [MAT_COVER, MAT_CLOTH, MAT_ENDPAPER]
    f_cover, f_cloth, f_end = 0, 1, 2
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    front_w = w - cover

    def front_face(n: Vector, c: Vector):
        if n.x > 0.95:
            return (f_cover, lambda co: (co.y / front_w, co.z / h), False)
        if n.x < -0.95:
            return (f_end, None, False)
        return (f_cloth, None, False)

    add_bevelled_box(
        bm_f, uv_f,
        (0.0, 0.0, 0.0),
        (cover, front_w, h),
        default_mat=f_cloth,
        bevel_offset=0.0,
        face_classifier=front_face,
    )
    front_obj = create_mesh_object("Front", bm_f, front_mats)
    return [body_obj, front_obj]


def build_paperback() -> list[bpy.types.Object]:
    return build_softcover(PB_T, PB_H, PB_W, PB_COVER, PB_BULGE, groove_depth=0.00022, corner_bevel=0.0007)


def build_mass_market() -> list[bpy.types.Object]:
    return build_softcover(MM_T, MM_H, MM_W, MM_COVER, MM_BULGE, groove_depth=0.00035, corner_bevel=0.0010)


def build_ebook() -> list[bpy.types.Object]:
    t, h, w = EB_T, EB_H, EB_W
    bezel, chin = EB_BEZEL, EB_CHIN

    body_mats = [MAT_SPINE, MAT_DEVICE, MAT_SCREEN]
    s_spine, s_device, s_screen = 0, 1, 2
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Sculpted slate chassis with ergonomic rear chamfer + rounded outer corners
    def chassis_edge(e):
        # Keep the front face around the screen clean; chamfer rear edges and outer Y/Z corners
        on_back = abs(e.verts[0].co.x - (-t / 2.0)) < 1e-5 and abs(e.verts[1].co.x - (-t / 2.0)) < 1e-5
        on_outer_corners = abs(e.verts[0].co.x - e.verts[1].co.x) > t * 0.5
        return on_back or on_outer_corners

    def chassis_face(n: Vector, c: Vector):
        if n.y < -0.95 and abs(c.y) < 1e-4:
            return (s_spine, lambda co: ((co.x + t / 2.0) / t, co.z / h), False)
        return (s_device, None, max(abs(n.x), abs(n.y), abs(n.z)) < 0.95)

    add_bevelled_box(
        bm, uv,
        (-t / 2.0, 0.0, 0.0),
        (t / 2.0, w, h),
        default_mat=s_device,
        bevel_offset=0.0020,
        bevel_segments=3,
        bevel_edge_filter=chassis_edge,
        face_classifier=chassis_face,
    )

    # Raised thin bezel lip framing the e-ink screen on +X
    lip_x0 = t / 2.0
    lip_x1 = (t / 2.0) + 0.00035
    lip_w = 0.0022
    # Bottom, top, spine-side, fore-edge bezel strips around screen rect [bezel..w-bezel, chin..h-bezel]
    for bmin, bmax in [
        ((lip_x0, bezel - lip_w, chin - lip_w), (lip_x1, w - bezel + lip_w, chin)),
        ((lip_x0, bezel - lip_w, h - bezel), (lip_x1, w - bezel + lip_w, h - bezel + lip_w)),
        ((lip_x0, bezel - lip_w, chin), (lip_x1, bezel, h - bezel)),
        ((lip_x0, w - bezel, chin), (lip_x1, w - bezel + lip_w, h - bezel)),
    ]:
        add_bevelled_box(bm, uv, bmin, bmax, default_mat=s_device, bevel_offset=0.00012, bevel_segments=1)

    # Small tactile power button on bottom edge
    add_bevelled_box(
        bm, uv,
        (-0.0014, w * 0.62, -0.0004),
        (0.0014, w * 0.62 + 0.007, 0.0003),
        default_mat=s_device,
        bevel_offset=0.0002,
        bevel_segments=1,
    )

    # Flush e-ink screen quad inside bezel (+X), matching BookNode.PageRect()
    sx = (t / 2.0) + 0.00015
    add_quad_uv(
        bm, uv,
        [(sx, bezel, chin), (sx, w - bezel, chin), (sx, w - bezel, h - bezel), (sx, bezel, h - bezel)],
        [(0.0, 0.0), (1.0, 0.0), (1.0, 1.0), (0.0, 1.0)],
        s_screen,
    )

    return [create_mesh_object("Body", bm, body_mats)]


def build_audiobook() -> list[bpy.types.Object]:
    t, h, w = AB_T, AB_H, AB_W
    lid = AB_LID

    body_mats = [MAT_SPINE, MAT_PLASTIC, MAT_DEVICE, MAT_BACK_COVER]
    s_spine, s_plastic, s_device, s_back = 0, 1, 2, 3
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    # Outer jewel-case tray behind spine bar
    def tray_edge(e):
        return not (abs(e.verts[0].co.y - lid) < 1e-5 and abs(e.verts[1].co.y - lid) < 1e-5)

    def tray_face(n: Vector, c: Vector):
        if n.y < -0.95 and abs(c.y - lid) < 1e-4:
            return None
        if n.x < -0.95:
            return (s_back, lambda co: ((w - co.y) / (w - lid), co.z / h), False)
        if n.x > 0.95:
            return (s_device, None, False)
        return (s_plastic, None, max(abs(n.x), abs(n.y), abs(n.z)) < 0.95)

    add_bevelled_box(
        bm, uv,
        (-t / 2.0, lid, 0.0),
        ((t / 2.0) - lid, w, h),
        default_mat=s_plastic,
        bevel_offset=0.0005,
        bevel_segments=2,
        bevel_edge_filter=tray_edge,
        face_classifier=tray_face,
    )

    # Full-width spine bar with chamfered top/bottom edges (no spine edge mismatch strip)
    def spine_bar_face(n: Vector, c: Vector):
        if n.y > 0.95 and abs(c.y - lid) < 1e-4 and c.x < (t / 2.0) - lid:
            return None
        if n.y < -0.95:
            return (s_spine, lambda co: ((co.x + t / 2.0) / t, co.z / h), False)
        return (s_plastic, None, max(abs(n.x), abs(n.y), abs(n.z)) < 0.95)

    add_bevelled_box(
        bm, uv,
        (-t / 2.0, 0.0, 0.0),
        (t / 2.0, lid, h),
        default_mat=s_plastic,
        bevel_offset=0.00035,
        bevel_segments=1,
        face_classifier=spine_bar_face,
    )

    # Subtle twin hinge knuckles along the front-spine edge
    for kz in (0.014, h - 0.022):
        add_bevelled_box(
            bm, uv,
            ((t / 2.0) - lid - 0.0005, 0.0002, kz),
            ((t / 2.0) + 0.0004, lid + 0.0012, kz + 0.008),
            default_mat=s_plastic,
            bevel_offset=0.0002,
            bevel_segments=1,
        )

    # Sculpted circular disc hub ring on the inner tray (+X face)
    hub_x0 = (t / 2.0) - lid
    hub_x1 = hub_x0 + 0.0010
    cy, cz = (w + lid) * 0.5, h * 0.5
    r_outer, r_inner = 0.011, 0.0075
    hub_segs = 16
    for i in range(hub_segs):
        a0 = 2.0 * math.pi * i / hub_segs
        a1 = 2.0 * math.pi * (i + 1) / hub_segs
        oy0, oz0 = cy + r_outer * math.cos(a0), cz + r_outer * math.sin(a0)
        oy1, oz1 = cy + r_outer * math.cos(a1), cz + r_outer * math.sin(a1)
        iy0, iz0 = cy + r_inner * math.cos(a0), cz + r_inner * math.sin(a0)
        iy1, iz1 = cy + r_inner * math.cos(a1), cz + r_inner * math.sin(a1)
        add_quad_uv(bm, uv, [(hub_x1, iy0, iz0), (hub_x1, oy0, oz0), (hub_x1, oy1, oz1), (hub_x1, iy1, iz1)], [(0, 0), (1, 0), (1, 1), (0, 1)], s_device)
        add_quad_uv(bm, uv, [(hub_x0, oy0, oz0), (hub_x0, oy1, oz1), (hub_x1, oy1, oz1), (hub_x1, oy0, oz0)], [(0, 0), (1, 0), (1, 1), (0, 1)], s_device, smooth=True)

    body_obj = create_mesh_object("Body", bm, body_mats)

    # ── Front hinged lid (hinge-local at (t/2 - lid, lid, 0)) ─────────────────────────────────────
    front_mats = [MAT_COVER, MAT_PLASTIC]
    f_cover, f_plastic = 0, 1
    bm_f = bmesh.new()
    uv_f = bm_f.loops.layers.uv.new("UVMap")
    lid_w = w - lid

    def lid_edge(e):
        return not (abs(e.verts[0].co.y) < 1e-5 and abs(e.verts[1].co.y) < 1e-5)

    def lid_face(n: Vector, c: Vector):
        if n.x > 0.95:
            return (f_cover, lambda co: (co.y / lid_w, co.z / h), False)
        return (f_plastic, None, max(abs(n.x), abs(n.y), abs(n.z)) < 0.95)

    add_bevelled_box(
        bm_f, uv_f,
        (0.0, 0.0, 0.0),
        (lid, lid_w, h),
        default_mat=f_plastic,
        bevel_offset=0.00045,
        bevel_segments=2,
        bevel_edge_filter=lid_edge,
        face_classifier=lid_face,
    )
    front_obj = create_mesh_object("Front", bm_f, front_mats)
    return [body_obj, front_obj]


def build_and_export(name: str, builder_fn, out_dir: str) -> None:
    reset_scene()
    objs = builder_fn()
    for obj in objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]

    total_tris = sum(len(o.data.polygons) for o in objs)
    out_path = os.path.join(out_dir, f"{name}.glb")
    bpy.ops.export_scene.gltf(
        filepath=out_path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_normals=True,
        export_tangents=True,
        export_texcoords=True,
        export_materials="EXPORT",
    )
    size_kb = os.path.getsize(out_path) / 1024.0
    parts = ", ".join(f"{o.name}({len(o.data.polygons)}t)" for o in objs)
    print(f"EXPORTED {name}.glb: {total_tris} tris [{parts}], {size_kb:.1f} KB")


def main() -> None:
    repo_root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    out_dir = os.path.join(repo_root, "game", "assets", "models", "books")
    os.makedirs(out_dir, exist_ok=True)

    builders = [
        ("hardcover", build_hardcover),
        ("paperback", build_paperback),
        ("mass_market", build_mass_market),
        ("ebook", build_ebook),
        ("audiobook", build_audiobook),
    ]
    for name, fn in builders:
        build_and_export(name, fn, out_dir)


if __name__ == "__main__":
    main()
