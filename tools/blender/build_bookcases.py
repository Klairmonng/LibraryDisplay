r"""Generate 5 high-detail bookcase GLB models in Blender 5.x for Library Display.

Run headless:
    D:\Misc\Blender\blender.exe --background --python tools/blender/build_bookcases.py

Coordinate mapping (Blender Z-up -> glTF/Godot Y-up via export_yup=True):
    Blender +X  ->  Godot +X  (left/right, centred at 0)
    Blender +Z  ->  Godot +Y  (height above floor, floor = 0)
    Blender -Y  ->  Godot +Z  (front of bookcase, shelf front edge = 0)
    Blender +Y  ->  Godot -Z  (depth into bookcase, +0.290 = back)

Exact BookcaseUnitSpec.Default dimensions (metres):
    InnerWidth      = 0.900   (X in [-0.450, +0.450])
    OuterWidth      = 0.950   (X in [-0.475, +0.475])
    Depth           = 0.280   (Y in [0.000, +0.280])
    OuterDepth      = 0.290   (Y in [0.000, +0.290])
    Plinth          = 0.070
    ShelfBoard      = 0.020
    ShelfClear      = 0.300
    TopBoard        = 0.025
    TotalHeight     = 1.695
    SpineInset      = 0.012   (book spines at Y >= +0.012; front trim stays Y <= +0.007)
"""

from __future__ import annotations

import math
import os
import sys
import bpy
import bmesh
from mathutils import Matrix, Vector

INNER_W = 0.900
HALF_INNER = INNER_W / 2.0
SIDE_T = 0.025
OUTER_W = INNER_W + 2.0 * SIDE_T
HALF_OUTER = OUTER_W / 2.0
DEPTH = 0.280
BACK_T = 0.010
OUTER_DEPTH = DEPTH + BACK_T
PLINTH_H = 0.070
BOARD_T = 0.020
CLEAR_H = 0.300
TOP_T = 0.025
SHELF_COUNT = 5
TOTAL_H = PLINTH_H + SHELF_COUNT * (CLEAR_H + BOARD_T) + TOP_T  # 1.695
SHELF_FLOORS = [PLINTH_H + BOARD_T + (SHELF_COUNT - 1 - s) * (CLEAR_H + BOARD_T) for s in range(SHELF_COUNT)]
UV_SCALE = 1.6

MAIN = 0
DARK = 1
ACCENT = 2

STYLE_PALETTES = {
    "classic_oak": (
        (0.451, 0.286, 0.176, 1.0), 0.68, 0.0,
        (0.243, 0.157, 0.102, 1.0), 0.82, 0.0,
        (0.353, 0.224, 0.133, 1.0), 0.72, 0.0,
    ),
    "dark_study": (
        (0.294, 0.149, 0.106, 1.0), 0.62, 0.0,
        (0.161, 0.078, 0.055, 1.0), 0.78, 0.0,
        (0.722, 0.569, 0.243, 1.0), 0.32, 0.75,
    ),
    "gothic": (
        (0.212, 0.169, 0.161, 1.0), 0.74, 0.0,
        (0.118, 0.094, 0.094, 1.0), 0.86, 0.0,
        (0.349, 0.294, 0.243, 1.0), 0.45, 0.58,
    ),
    "scifi": (
        (0.204, 0.235, 0.278, 1.0), 0.40, 0.68,
        (0.122, 0.145, 0.180, 1.0), 0.52, 0.50,
        (0.365, 0.494, 0.596, 1.0), 0.26, 0.80,
    ),
    "modern": (
        (0.847, 0.784, 0.690, 1.0), 0.70, 0.0,
        (0.706, 0.624, 0.518, 1.0), 0.78, 0.0,
        (0.937, 0.914, 0.867, 1.0), 0.65, 0.0,
    ),
    "sign_plaque": (
        (0.243, 0.157, 0.102, 1.0), 0.75, 0.0,
        (0.847, 0.788, 0.675, 1.0), 0.85, 0.0,
        (0.243, 0.157, 0.102, 1.0), 0.75, 0.0,
    ),
}


def reset_scene() -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)


def make_material(name: str, color: tuple[float, float, float, float], roughness: float, metallic: float) -> bpy.types.Material:
    mat = bpy.data.materials.new(name=name)
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = color
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    return mat


def add_box(
    bm: bmesh.types.BMesh,
    x0: float, x1: float,
    y0: float, y1: float,
    z0: float, z1: float,
    mat_idx: int,
    bevel: float = 0.0,
    bevel_segments: int = 2,
    smooth: bool = False,
) -> list[bmesh.types.BMFace]:
    """Add an axis-aligned box with optional edge bevel (clean specular edge highlights)."""
    sx, sy, sz = x1 - x0, y1 - y0, z1 - z0
    if sx <= 1e-6 or sy <= 1e-6 or sz <= 1e-6:
        return []
    cx, cy, cz = (x0 + x1) * 0.5, (y0 + y1) * 0.5, (z0 + z1) * 0.5
    mat = Matrix.Translation((cx, cy, cz)) @ Matrix.Diagonal((sx, sy, sz, 1.0))
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = res["verts"]
    vert_set = set(verts)
    edges = [e for e in bm.edges if e.verts[0] in vert_set and e.verts[1] in vert_set]
    faces = [f for f in bm.faces if all(v in vert_set for v in f.verts)]
    for f in faces:
        f.material_index = mat_idx
        f.smooth = smooth

    if bevel > 0.0:
        max_b = min(sx, sy, sz) * 0.42
        b_amt = min(bevel, max_b)
        if b_amt > 1e-5:
            bev = bmesh.ops.bevel(
                bm,
                geom=edges,
                offset=b_amt,
                offset_type="OFFSET",
                segments=bevel_segments,
                profile=0.5,
                affect="EDGES",
                clamp_overlap=True,
            )
            for f in bev["faces"]:
                f.material_index = mat_idx
                f.smooth = smooth or bevel_segments >= 2
            faces = list(set(faces) | set(bev["faces"]))
    return faces


def add_extruded_profile_x(
    bm: bmesh.types.BMesh,
    profile_yz: list[tuple[float, float]],
    x0: float,
    x1: float,
    mat_idx: int,
    smooth: bool = True,
    cap_ends: bool = True,
) -> None:
    """Sweep a closed 2D (y, z) polygon along X from x0 to x1 (great for mouldings & bullnose edges)."""
    n = len(profile_yz)
    if n < 3 or x1 <= x0:
        return
    ring0 = [bm.verts.new((x0, y, z)) for (y, z) in profile_yz]
    ring1 = [bm.verts.new((x1, y, z)) for (y, z) in profile_yz]
    for i in range(n):
        j = (i + 1) % n
        f = bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
        f.material_index = mat_idx
        f.smooth = smooth
    if cap_ends:
        f0 = bm.faces.new(list(reversed(ring0)))
        f0.material_index = mat_idx
        f0.smooth = False
        f1 = bm.faces.new(ring1)
        f1.material_index = mat_idx
        f1.smooth = False


def add_extruded_profile_y(
    bm: bmesh.types.BMesh,
    profile_xz: list[tuple[float, float]],
    y0: float,
    y1: float,
    mat_idx: int,
    smooth: bool = True,
) -> None:
    """Extrude a closed 2D (x, z) polygon along Y from y0 to y1 (great for arches & spandrels)."""
    n = len(profile_xz)
    if n < 3 or y1 <= y0:
        return
    ring0 = [bm.verts.new((x, y0, z)) for (x, z) in profile_xz]
    ring1 = [bm.verts.new((x, y1, z)) for (x, z) in profile_xz]
    for i in range(n):
        j = (i + 1) % n
        f = bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
        f.material_index = mat_idx
        f.smooth = smooth
    f0 = bm.faces.new(ring0)
    f0.material_index = mat_idx
    f0.smooth = False
    f1 = bm.faces.new(list(reversed(ring1)))
    f1.material_index = mat_idx
    f1.smooth = False


def add_cylinder(
    bm: bmesh.types.BMesh,
    center: tuple[float, float, float],
    r_bottom: float,
    r_top: float,
    height: float,
    segments: int,
    mat_idx: int,
    smooth: bool = True,
    rotation: Matrix | None = None,
) -> None:
    mat = Matrix.Translation(center)
    if rotation is not None:
        mat = mat @ rotation
    res = bmesh.ops.create_cone(
        bm,
        cap_ends=True,
        cap_tris=False,
        segments=segments,
        radius1=r_bottom,
        radius2=r_top,
        depth=height,
        matrix=mat,
    )
    vert_set = set(res["verts"])
    for f in bm.faces:
        if all(v in vert_set for v in f.verts):
            f.material_index = mat_idx
            f.smooth = smooth and abs(f.normal.z) < 0.85


def add_uv_sphere(
    bm: bmesh.types.BMesh,
    center: tuple[float, float, float],
    radius: float,
    mat_idx: int,
    u_segs: int = 12,
    v_segs: int = 8,
) -> None:
    res = bmesh.ops.create_uvsphere(
        bm,
        u_segments=u_segs,
        v_segments=v_segs,
        radius=radius,
        matrix=Matrix.Translation(center),
    )
    vert_set = set(res["verts"])
    for f in bm.faces:
        if all(v in vert_set for v in f.verts):
            f.material_index = mat_idx
            f.smooth = True


def add_bullnose_shelf(
    bm: bmesh.types.BMesh,
    floor_z: float,
    mat_idx: int,
    lip_depth: float = 0.008,
    back_y: float = DEPTH,
) -> None:
    """Shelf board with a true curved bullnose front edge."""
    add_box(bm, -HALF_INNER, HALF_INNER, 0.0, back_y, floor_z - BOARD_T, floor_z, mat_idx, bevel=0.0015, bevel_segments=1)
    # Rounded front bullnose profile swept along X
    r = (BOARD_T - 0.003) * 0.5
    cz = floor_z - BOARD_T * 0.5
    segs = 8
    prof = [(0.001, cz - r)]
    for i in range(segs + 1):
        a = -math.pi * 0.5 + math.pi * (i / segs)
        y = -lip_depth * math.cos(a)
        z = cz + r * math.sin(a)
        prof.append((y, z))
    prof.append((0.001, cz + r))
    add_extruded_profile_x(bm, prof, -HALF_INNER, HALF_INNER, mat_idx, smooth=True)


def add_base_back_panel(bm: bmesh.types.BMesh, z_bottom: float = PLINTH_H, z_top: float = TOTAL_H - TOP_T, mat_idx: int = DARK) -> None:
    add_box(bm, -HALF_INNER, HALF_INNER, DEPTH, OUTER_DEPTH, z_bottom, z_top, mat_idx)


# ── Style 1: Classic Oak ───────────────────────────────────────────────────────────────────────────────────


def build_classic_oak(bm: bmesh.types.BMesh) -> None:
    # Beveled side panels
    for x0, x1 in [(-HALF_OUTER, -HALF_INNER), (HALF_INNER, HALF_OUTER)]:
        add_box(bm, x0, x1, 0.0, OUTER_DEPTH, 0.0, TOTAL_H - TOP_T, MAIN, bevel=0.0025, bevel_segments=2)
        # Subtle routed front stile edge highlight
        add_box(bm, x0 + 0.004, x1 - 0.004, -0.004, 0.001, PLINTH_H, TOTAL_H - TOP_T - 0.008, ACCENT, bevel=0.0015, bevel_segments=2)

    # Top carcass board (flush within [-HALF_OUTER, HALF_OUTER] so multi-unit joins cleanly)
    add_box(bm, -HALF_OUTER, HALF_OUTER, -0.002, OUTER_DEPTH, TOTAL_H - TOP_T, TOTAL_H, MAIN, bevel=0.002, bevel_segments=2)

    # Swept ogee / cyma crown moulding profile across the front top
    crown_z0 = TOTAL_H - TOP_T - 0.012
    crown_z1 = TOTAL_H
    ogee = [
        (0.002, crown_z0),
        (-0.005, crown_z0),
        (-0.007, crown_z0 + 0.004),
        (-0.009, crown_z0 + 0.009),
        (-0.014, crown_z0 + 0.015),
        (-0.020, crown_z0 + 0.023),
        (-0.022, crown_z0 + 0.030),
        (-0.022, crown_z1),
        (0.002, crown_z1),
    ]
    add_extruded_profile_x(bm, ogee, -HALF_OUTER, HALF_OUTER, MAIN, smooth=True)
    # Dark shadow fillet directly under ogee
    add_box(bm, -HALF_OUTER, HALF_OUTER, -0.006, 0.001, crown_z0 - 0.005, crown_z0, DARK, bevel=0.001, bevel_segments=1)

    # Recessed plinth with bevelled cove base moulding
    add_box(bm, -HALF_INNER, HALF_INNER, 0.018, DEPTH, 0.0, PLINTH_H, DARK, bevel=0.002, bevel_segments=1)
    base_prof = [
        (0.020, 0.0),
        (0.004, 0.0),
        (0.004, 0.012),
        (0.008, 0.018),
        (0.015, 0.024),
        (0.020, 0.024),
    ]
    add_extruded_profile_x(bm, base_prof, -HALF_INNER, HALF_INNER, MAIN, smooth=True)

    # Bullnose shelves
    for floor_z in SHELF_FLOORS:
        add_bullnose_shelf(bm, floor_z, MAIN, lip_depth=0.008)

    # Beadboard vertical plank back panel (subtle tongue-and-groove joints)
    add_base_back_panel(bm, PLINTH_H, TOTAL_H - TOP_T, DARK)
    planks = 9
    plank_w = INNER_W / planks
    for i in range(planks):
        px0 = -HALF_INNER + i * plank_w + 0.0015
        px1 = -HALF_INNER + (i + 1) * plank_w - 0.0015
        add_box(bm, px0, px1, DEPTH - 0.004, DEPTH + 0.001, PLINTH_H, TOTAL_H - TOP_T, DARK, bevel=0.0012, bevel_segments=1)


# ── Style 2: Dark Study (Mahogany & Brass) ─────────────────────────────────────────────────────────────────


def build_dark_study(bm: bmesh.types.BMesh) -> None:
    # Side panels
    for x0, x1 in [(-HALF_OUTER, -HALF_INNER), (HALF_INNER, HALF_OUTER)]:
        add_box(bm, x0, x1, 0.0, OUTER_DEPTH, 0.0, TOTAL_H - TOP_T, MAIN, bevel=0.002, bevel_segments=2)

        # Classic fluted pilaster: plinth base, fluted shaft, brass neck ring, capital
        add_box(bm, x0, x1, -0.015, 0.002, 0.0, PLINTH_H + 0.016, DARK, bevel=0.0025, bevel_segments=2)
        add_box(bm, x0 + 0.001, x1 - 0.001, -0.017, -0.008, PLINTH_H + 0.014, PLINTH_H + 0.021, ACCENT, bevel=0.0015, bevel_segments=2)

        # Pilaster body (split into 3 vertical raised reeds for true classical fluting)
        shaft_z0 = PLINTH_H + 0.021
        shaft_z1 = TOTAL_H - TOP_T - 0.030
        add_box(bm, x0 + 0.001, x1 - 0.001, -0.011, 0.002, shaft_z0, shaft_z1, MAIN, bevel=0.0015, bevel_segments=1)
        reed_w = (SIDE_T - 0.006) / 3.0
        for r_i in range(3):
            rx = x0 + 0.003 + (r_i + 0.5) * reed_w
            add_cylinder(bm, (rx, -0.0115, (shaft_z0 + shaft_z1) * 0.5), reed_w * 0.36, reed_w * 0.36, shaft_z1 - shaft_z0 - 0.012, 10, DARK, smooth=True)

        # Brass necking collar + stepped pilaster capital
        add_box(bm, x0 + 0.0005, x1 - 0.0005, -0.016, -0.006, shaft_z1, shaft_z1 + 0.006, ACCENT, bevel=0.0015, bevel_segments=2)
        add_box(bm, x0, x1, -0.016, 0.002, shaft_z1 + 0.006, TOTAL_H - TOP_T - 0.004, DARK, bevel=0.0025, bevel_segments=2)

    # Flush stepped study cornice (kept within [-HALF_OUTER, HALF_OUTER] for clean multi-unit joins)
    add_box(bm, -HALF_OUTER, HALF_OUTER, -0.002, OUTER_DEPTH, TOTAL_H - TOP_T, TOTAL_H, MAIN, bevel=0.002, bevel_segments=2)
    cornice_prof = [
        (0.004, TOTAL_H - TOP_T - 0.010),
        (-0.008, TOTAL_H - TOP_T - 0.010),
        (-0.008, TOTAL_H - TOP_T),
        (-0.014, TOTAL_H - TOP_T + 0.003),
        (-0.016, TOTAL_H - 0.013),
        (-0.022, TOTAL_H - 0.009),
        (-0.022, TOTAL_H),
        (0.004, TOTAL_H),
    ]
    add_extruded_profile_x(bm, cornice_prof, -HALF_OUTER, HALF_OUTER, MAIN, smooth=False)

    # Dentil blocks & brass inlay strip along front frieze (all Y <= +0.006, clear of book spines)
    add_box(bm, -HALF_INNER, HALF_INNER, -0.0105, -0.0065, TOTAL_H - TOP_T - 0.009, TOTAL_H - TOP_T - 0.004, ACCENT, bevel=0.001, bevel_segments=2)
    dentil_count = 15
    step = (INNER_W - 0.04) / dentil_count
    for i in range(dentil_count):
        dx = -HALF_INNER + 0.02 + (i + 0.5) * step
        add_box(bm, dx - 0.012, dx + 0.012, -0.014, -0.007, TOTAL_H - TOP_T + 0.002, TOTAL_H - TOP_T + 0.011, DARK, bevel=0.001, bevel_segments=1)

    # Plinth with bevelled base shoe & brass inlay rail
    add_box(bm, -HALF_INNER, HALF_INNER, 0.006, DEPTH, 0.0, PLINTH_H, DARK, bevel=0.002, bevel_segments=1)
    add_box(bm, -HALF_INNER, HALF_INNER, -0.006, 0.007, 0.0, 0.016, DARK, bevel=0.0025, bevel_segments=2)
    add_box(bm, -HALF_INNER, HALF_INNER, -0.002, 0.007, PLINTH_H - 0.007, PLINTH_H - 0.0015, ACCENT, bevel=0.001, bevel_segments=2)

    # Shelves with sculpted double-stepped bevelled front edges
    for floor_z in SHELF_FLOORS:
        add_box(bm, -HALF_INNER, HALF_INNER, 0.0, DEPTH, floor_z - BOARD_T, floor_z, MAIN, bevel=0.0018, bevel_segments=2)
        add_box(bm, -HALF_INNER, HALF_INNER, -0.008, 0.001, floor_z - BOARD_T + 0.002, floor_z - 0.002, MAIN, bevel=0.0025, bevel_segments=2)
        # Subtle brass pin accents at shelf ends
        for sx in (-HALF_INNER + 0.016, HALF_INNER - 0.016):
            add_uv_sphere(bm, (sx, -0.008, floor_z - BOARD_T * 0.5), 0.0032, ACCENT, 10, 6)

    # Coffered picture-frame back panels (one framed recess per shelf bay)
    add_base_back_panel(bm, PLINTH_H, TOTAL_H - TOP_T, DARK)
    for floor_z in SHELF_FLOORS:
        z0 = floor_z + 0.022
        z1 = floor_z + CLEAR_H - 0.022
        m = 0.040
        t = 0.012
        # Raised moulding frame on back panel
        add_box(bm, -HALF_INNER + m, HALF_INNER - m, DEPTH - 0.006, DEPTH + 0.001, z0, z0 + t, MAIN, bevel=0.002, bevel_segments=1)
        add_box(bm, -HALF_INNER + m, HALF_INNER - m, DEPTH - 0.006, DEPTH + 0.001, z1 - t, z1, MAIN, bevel=0.002, bevel_segments=1)
        add_box(bm, -HALF_INNER + m, -HALF_INNER + m + t, DEPTH - 0.006, DEPTH + 0.001, z0 + t, z1 - t, MAIN, bevel=0.002, bevel_segments=1)
        add_box(bm, HALF_INNER - m - t, HALF_INNER - m, DEPTH - 0.006, DEPTH + 0.001, z0 + t, z1 - t, MAIN, bevel=0.002, bevel_segments=1)


# ── Style 3: Gothic Fantasy ────────────────────────────────────────────────────────────────────────────────


def add_gothic_arch_valance(bm: bmesh.types.BMesh, ceiling_z: float) -> None:
    """True curved pointed gothic arch spandrel across the front of a shelf cavity (Y in [-0.004, +0.006])."""
    y0, y1 = -0.004, 0.006
    # Top lintel bar + left & right curved ogive spandrels leaving high clear arch opening
    add_box(bm, -HALF_INNER, HALF_INNER, y0, y1, ceiling_z - 0.009, ceiling_z, DARK, bevel=0.0012, bevel_segments=1)

    drop_corner = 0.068  # how far the arch springs down at the side walls
    arch_span = 0.145    # horizontal reach of each curved haunch from the side wall
    segs = 10
    for side in (-1.0, 1.0):
        outer_x = side * HALF_INNER
        pts: list[tuple[float, float]] = [(outer_x, ceiling_z - 0.008)]
        # Walk along curved ogive arc from top-inner back to corner-bottom
        for i in range(segs + 1):
            t = i / segs  # 0 at top inner edge, 1 at side wall spring point
            # Smooth pointed gothic curve (cubic ease-in drop)
            x = outer_x - side * arch_span * (1.0 - t)
            z = (ceiling_z - 0.008) - drop_corner * (t ** 2.2)
            pts.append((x, z))
        if side < 0:
            pts.reverse()
        add_extruded_profile_y(bm, pts, y0, y1, DARK, smooth=True)

        # Bronze inner arch rim bead following the exact curve
        for i in range(segs):
            t0, t1 = i / segs, (i + 1) / segs
            x_a = outer_x - side * arch_span * (1.0 - t0)
            z_a = (ceiling_z - 0.008) - drop_corner * (t0 ** 2.2)
            x_b = outer_x - side * arch_span * (1.0 - t1)
            z_b = (ceiling_z - 0.008) - drop_corner * (t1 ** 2.2)
            mx, mz = (x_a + x_b) * 0.5, (z_a + z_b) * 0.5
            seg_len = math.hypot(x_b - x_a, z_b - z_a)
            angle = math.atan2(z_b - z_a, x_b - x_a)
            rot = Matrix.Rotation(angle - math.pi * 0.5, 4, "Y")
            add_cylinder(bm, (mx, y0 - 0.001, mz), 0.0028, 0.0028, seg_len + 0.002, 6, ACCENT, smooth=True, rotation=rot)

    # Central gothic keystone pendant (tiny, forward of book spines)
    keystone = [
        (-0.020, ceiling_z - 0.007),
        (0.020, ceiling_z - 0.007),
        (0.012, ceiling_z - 0.017),
        (0.000, ceiling_z - 0.024),
        (-0.012, ceiling_z - 0.017),
    ]
    add_extruded_profile_y(bm, keystone, y0 - 0.002, y1, ACCENT, smooth=False)


def build_gothic(bm: bmesh.types.BMesh) -> None:
    # Side panels + chamfered buttress columns
    for x0, x1 in [(-HALF_OUTER, -HALF_INNER), (HALF_INNER, HALF_OUTER)]:
        add_box(bm, x0, x1, 0.0, OUTER_DEPTH, 0.0, TOTAL_H - TOP_T, MAIN, bevel=0.002, bevel_segments=2)
        cx = (x0 + x1) * 0.5
        # Lower heavy buttress plinth
        add_box(bm, x0 + 0.001, x1 - 0.001, -0.019, 0.002, 0.0, PLINTH_H + 0.115, DARK, bevel=0.003, bevel_segments=2)
        # Bronze gothic collar band
        add_box(bm, x0, x1, -0.021, 0.001, PLINTH_H + 0.112, PLINTH_H + 0.123, ACCENT, bevel=0.002, bevel_segments=2)
        # Upper octagonal engaged gothic column
        col_z0 = PLINTH_H + 0.123
        col_z1 = TOTAL_H - TOP_T - 0.006
        add_cylinder(bm, (cx, -0.010, (col_z0 + col_z1) * 0.5), 0.0095, 0.0095, col_z1 - col_z0, 8, MAIN, smooth=False)
        # Bronze mid-shaft ring collars at each shelf level
        for floor_z in SHELF_FLOORS[:-1]:
            add_cylinder(bm, (cx, -0.010, floor_z - BOARD_T * 0.5), 0.0115, 0.0115, 0.010, 8, ACCENT, smooth=False)

    # Flush stepped cathedral cornice (flat top at TOTAL_H for GenreSign)
    add_box(bm, -HALF_OUTER, HALF_OUTER, -0.002, OUTER_DEPTH, TOTAL_H - TOP_T, TOTAL_H, MAIN, bevel=0.002, bevel_segments=2)
    cornice = [
        (0.004, TOTAL_H - TOP_T - 0.008),
        (-0.011, TOTAL_H - TOP_T - 0.008),
        (-0.011, TOTAL_H - TOP_T),
        (-0.015, TOTAL_H - TOP_T + 0.008),
        (-0.019, TOTAL_H - 0.009),
        (-0.019, TOTAL_H),
        (0.004, TOTAL_H),
    ]
    add_extruded_profile_x(bm, cornice, -HALF_OUTER, HALF_OUTER, DARK, smooth=False)
    add_box(bm, -HALF_OUTER, HALF_OUTER, -0.014, -0.009, TOTAL_H - TOP_T - 0.006, TOTAL_H - TOP_T, ACCENT, bevel=0.0015, bevel_segments=1)

    # Turned octagonal gothic spire finials at corners (inside [-HALF_OUTER, HALF_OUTER])
    for side in (-1.0, 1.0):
        fx = side * (HALF_OUTER - 0.0125)
        fy = -0.004
        add_box(bm, fx - 0.0115, fx + 0.0115, fy - 0.0115, fy + 0.0115, TOTAL_H, TOTAL_H + 0.014, DARK, bevel=0.002, bevel_segments=2)
        add_cylinder(bm, (fx, fy, TOTAL_H + 0.032), 0.0095, 0.006, 0.036, 8, MAIN, smooth=False)
        add_cylinder(bm, (fx, fy, TOTAL_H + 0.052), 0.010, 0.010, 0.006, 8, ACCENT, smooth=False)
        add_cylinder(bm, (fx, fy, TOTAL_H + 0.070), 0.0065, 0.001, 0.030, 8, ACCENT, smooth=False)
        add_uv_sphere(bm, (fx, fy, TOTAL_H + 0.086), 0.005, ACCENT, 10, 8)

    # Heavy chamfered plinth with bronze rail
    add_box(bm, -HALF_INNER, HALF_INNER, 0.010, DEPTH, 0.0, PLINTH_H, DARK, bevel=0.0025, bevel_segments=2)
    add_box(bm, -HALF_INNER, HALF_INNER, 0.004, 0.011, PLINTH_H - 0.007, PLINTH_H - 0.001, ACCENT, bevel=0.0015, bevel_segments=1)

    # Shelves + curved gothic pointed arch valances
    for floor_z in SHELF_FLOORS:
        add_box(bm, -HALF_INNER, HALF_INNER, 0.0, DEPTH, floor_z - BOARD_T, floor_z, MAIN, bevel=0.002, bevel_segments=2)
        add_box(bm, -HALF_INNER, HALF_INNER, -0.006, 0.001, floor_z - BOARD_T + 0.003, floor_z - 0.003, DARK, bevel=0.0015, bevel_segments=1)
        add_box(bm, -HALF_INNER, HALF_INNER, -0.0085, -0.005, floor_z - BOARD_T + 0.006, floor_z - 0.006, ACCENT, bevel=0.001, bevel_segments=1)
        add_gothic_arch_valance(bm, floor_z + CLEAR_H)

    # Gothic vertical wainscoting ribs on back panel
    add_base_back_panel(bm, PLINTH_H, TOTAL_H - TOP_T, DARK)
    ribs = 7
    for i in range(1, ribs):
        rx = -HALF_INNER + i * (INNER_W / ribs)
        add_box(bm, rx - 0.006, rx + 0.006, DEPTH - 0.005, DEPTH + 0.001, PLINTH_H, TOTAL_H - TOP_T, MAIN, bevel=0.0015, bevel_segments=1)


# ── Style 4: Sci-Fi Industrial ─────────────────────────────────────────────────────────────────────────────


def build_scifi(bm: bmesh.types.BMesh) -> None:
    # Chamfered dark gunmetal structural side frames + vertical accent channels
    for x0, x1 in [(-HALF_OUTER, -HALF_INNER), (HALF_INNER, HALF_OUTER)]:
        # Front & rear chamfered vertical posts
        add_box(bm, x0, x1, 0.0, 0.056, 0.0, TOTAL_H - TOP_T, MAIN, bevel=0.0035, bevel_segments=2)
        add_box(bm, x0, x1, OUTER_DEPTH - 0.048, OUTER_DEPTH, 0.0, TOTAL_H - TOP_T, MAIN, bevel=0.003, bevel_segments=2)
        # Recessed darker structural side web
        add_box(bm, x0 + 0.004, x1 - 0.004, 0.052, OUTER_DEPTH - 0.044, PLINTH_H, TOTAL_H - TOP_T, DARK)
        # Front vertical steel-cyan accent rail + horizontal machined bolt ribs
        add_box(bm, x0 + 0.007, x1 - 0.007, -0.004, 0.002, PLINTH_H + 0.015, TOTAL_H - TOP_T - 0.015, ACCENT, bevel=0.0015, bevel_segments=1)
        for floor_z in SHELF_FLOORS:
            add_box(bm, x0, x1, -0.007, 0.062, floor_z - BOARD_T - 0.004, floor_z + 0.004, ACCENT, bevel=0.002, bevel_segments=1)
            # Machined side tie-strut linking front & back posts
            add_box(bm, x0 + 0.001, x1 - 0.001, 0.054, OUTER_DEPTH - 0.046, floor_z - BOARD_T, floor_z, MAIN, bevel=0.002, bevel_segments=1)

    # Precision-bevelled flat industrial top cap (flush at TOTAL_H for GenreSign)
    add_box(bm, -HALF_OUTER, HALF_OUTER, -0.004, OUTER_DEPTH, TOTAL_H - TOP_T, TOTAL_H, MAIN, bevel=0.0035, bevel_segments=2)
    add_box(bm, -HALF_OUTER + 0.012, HALF_OUTER - 0.012, -0.007, -0.002, TOTAL_H - 0.016, TOTAL_H - 0.006, ACCENT, bevel=0.0015, bevel_segments=1)

    # Industrial plinth bulkhead with twin chamfered steel-cyan rails
    add_box(bm, -HALF_INNER, HALF_INNER, 0.008, DEPTH, 0.0, PLINTH_H, DARK, bevel=0.0025, bevel_segments=1)
    add_box(bm, -HALF_INNER, HALF_INNER, 0.002, 0.010, 0.014, 0.022, ACCENT, bevel=0.0015, bevel_segments=1)
    add_box(bm, -HALF_INNER, HALF_INNER, 0.002, 0.010, PLINTH_H - 0.015, PLINTH_H - 0.007, ACCENT, bevel=0.0015, bevel_segments=1)

    # Chamfered metallic shelf decks + subtle corner tech gussets (forward of book spines)
    for floor_z in SHELF_FLOORS:
        add_box(bm, -HALF_INNER, HALF_INNER, 0.0, DEPTH, floor_z - BOARD_T, floor_z, MAIN, bevel=0.002, bevel_segments=2)
        # Bevelled steel-cyan front lip channel
        lip = [
            (0.001, floor_z - BOARD_T + 0.002),
            (-0.004, floor_z - BOARD_T + 0.004),
            (-0.006, floor_z - BOARD_T * 0.5),
            (-0.004, floor_z - 0.004),
            (0.001, floor_z - 0.002),
        ]
        add_extruded_profile_x(bm, lip, -HALF_INNER, HALF_INNER, ACCENT, smooth=False)
        # Small angled corner gusset brackets at top corners of each bay (Y in [-0.002, +0.006])
        ceil_z = floor_z + CLEAR_H
        for side in (-1.0, 1.0):
            ox = side * HALF_INNER
            gusset = [(ox, ceil_z), (ox - side * 0.036, ceil_z), (ox, ceil_z - 0.036)]
            if side < 0:
                gusset.reverse()
            add_extruded_profile_y(bm, gusset, -0.002, 0.006, ACCENT, smooth=False)

    # Recessed industrial bulkhead back panel with chamfered vertical ribs & horizontal brace bars
    add_base_back_panel(bm, PLINTH_H, TOTAL_H - TOP_T, DARK)
    for frac in (-0.32, 0.0, 0.32):
        rx = frac * INNER_W
        add_box(bm, rx - 0.012, rx + 0.012, DEPTH - 0.007, DEPTH + 0.001, PLINTH_H, TOTAL_H - TOP_T, ACCENT, bevel=0.0025, bevel_segments=1)
    for floor_z in SHELF_FLOORS:
        mid_z = floor_z + CLEAR_H * 0.5
        add_box(bm, -HALF_INNER, HALF_INNER, DEPTH - 0.004, DEPTH + 0.001, mid_z - 0.008, mid_z + 0.008, MAIN, bevel=0.0015, bevel_segments=1)


# ── Style 5: Modern Minimal (Scandi Birch + Slatted Back + Tapered Legs) ──────────────────────────────────


def build_modern(bm: bmesh.types.BMesh) -> None:
    # Sleek tapered Scandinavian legs beneath the carcass (Z = 0..PLINTH_H)
    leg_h = PLINTH_H
    for lx in (-HALF_OUTER + 0.038, HALF_OUTER - 0.038):
        for ly in (0.042, DEPTH - 0.042):
            add_cylinder(bm, (lx, ly, leg_h * 0.5), 0.011, 0.018, leg_h, 14, DARK, smooth=True)
    # Recessed floating apron rail connecting legs
    add_box(bm, -HALF_INNER + 0.018, HALF_INNER - 0.018, 0.028, DEPTH - 0.028, PLINTH_H - 0.026, PLINTH_H, DARK, bevel=0.002, bevel_segments=2)

    # Smoothly bevelled continuous mitered side panels starting above the floating legs
    for x0, x1 in [(-HALF_OUTER, -HALF_INNER), (HALF_INNER, HALF_OUTER)]:
        add_box(bm, x0, x1, 0.0, OUTER_DEPTH, PLINTH_H - 0.002, TOTAL_H - TOP_T, MAIN, bevel=0.0035, bevel_segments=3)

    # Crisp bevelled minimalist top slab (flush at TOTAL_H)
    add_box(bm, -HALF_OUTER, HALF_OUTER, 0.0, OUTER_DEPTH, TOTAL_H - TOP_T, TOTAL_H, MAIN, bevel=0.0035, bevel_segments=3)
    # Subtle off-white accent reveal strip just inside top front
    add_box(bm, -HALF_INNER, HALF_INNER, -0.0015, 0.003, TOTAL_H - TOP_T - 0.004, TOTAL_H - TOP_T, ACCENT, bevel=0.001, bevel_segments=1)

    # Ultra-clean smoothly bevelled flush shelves
    for floor_z in SHELF_FLOORS:
        add_box(bm, -HALF_INNER, HALF_INNER, 0.0, DEPTH, floor_z - BOARD_T, floor_z, MAIN, bevel=0.003, bevel_segments=3)

    # Scandinavian vertical acoustic wood slats over warm dark backing
    add_base_back_panel(bm, PLINTH_H, TOTAL_H - TOP_T, DARK)
    slats = 19
    pitch = INNER_W / slats
    slat_w = pitch * 0.62
    for i in range(slats):
        sx = -HALF_INNER + (i + 0.5) * pitch
        add_box(bm, sx - slat_w * 0.5, sx + slat_w * 0.5, DEPTH - 0.006, DEPTH + 0.001, PLINTH_H, TOTAL_H - TOP_T, ACCENT, bevel=0.0015, bevel_segments=1)


# ── Genre Sign Plaque ──────────────────────────────────────────────────────────────────────────────────────


def build_sign_plaque(bm: bmesh.types.BMesh) -> None:
    """Bevelled genre plaque matching GenreSign.cs dimensions (origin at bottom centre, front toward -Y -> Godot +Z).

    PlaqueWidth = 0.440, PlaqueHeight = 0.095, FrameBorder = 0.008, FeetHeight = 0.028, TotalHeight = 0.139.
    Slot 0 (BookcaseMain) = SignFrame, Slot 1 (BookcaseDark) = SignFace.
    """
    pw = 0.440
    ph = 0.095
    border = 0.008
    feet_h = 0.028
    depth = 0.018
    half_depth = depth * 0.5
    outer_w = pw + 2.0 * border
    outer_h = ph + 2.0 * border
    z_bot = feet_h
    z_top = feet_h + outer_h

    # Sculpted bevelled outer plaque backing & moulded rim (Slot 0 = SignFrame)
    add_box(bm, -outer_w * 0.5, outer_w * 0.5, -half_depth, half_depth, z_bot, z_top, MAIN, bevel=0.0032, bevel_segments=3)
    # Raised bevelled picture-frame perimeter bars framing the recessed face
    rim_y0, rim_y1 = -half_depth - 0.0045, -half_depth + 0.002
    add_box(bm, -outer_w * 0.5, outer_w * 0.5, rim_y0, rim_y1, z_top - border, z_top, MAIN, bevel=0.002, bevel_segments=2)
    add_box(bm, -outer_w * 0.5, outer_w * 0.5, rim_y0, rim_y1, z_bot, z_bot + border, MAIN, bevel=0.002, bevel_segments=2)
    add_box(bm, -outer_w * 0.5, -pw * 0.5, rim_y0, rim_y1, z_bot + border, z_top - border, MAIN, bevel=0.002, bevel_segments=2)
    add_box(bm, pw * 0.5, outer_w * 0.5, rim_y0, rim_y1, z_bot + border, z_top - border, MAIN, bevel=0.002, bevel_segments=2)

    # Recessed bevelled plaque face plate (front surface at Y = -0.0110 -> Godot Z = +0.0110; Slot 1 = SignFace)
    add_box(bm, -pw * 0.5, pw * 0.5, -half_depth - 0.002, -half_depth + 0.002, z_bot + border, z_top - border, DARK, bevel=0.001, bevel_segments=1)

    # Tapered pedestal feet with chamfered base pads (Slot 0 = SignFrame)
    for side in (-1.0, 1.0):
        fx = side * pw * 0.36
        # Base pad sitting cleanly on the bookcase top (Z = 0)
        add_box(bm, fx - 0.018, fx + 0.018, -half_depth * 0.9, half_depth * 0.9, 0.0, 0.007, MAIN, bevel=0.0018, bevel_segments=2)
        # Bevelled riser post
        add_box(bm, fx - 0.013, fx + 0.013, -half_depth * 0.72, half_depth * 0.72, 0.006, feet_h + 0.002, MAIN, bevel=0.0018, bevel_segments=2)


# ── Finalize UVs, Normals, Export ──────────────────────────────────────────────────────────────────────────


def apply_box_uvs(bm: bmesh.types.BMesh) -> None:
    """World-scale box projection so WoodGrain & ClothNoise map cleanly without stretching."""
    uv_layer = bm.loops.layers.uv.verify()
    bm.normal_update()
    for face in bm.faces:
        n = face.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for loop in face.loops:
            co = loop.vert.co
            if ax >= ay and ax >= az:
                u, v = co.y, co.z
            elif ay >= ax and ay >= az:
                u, v = co.x, co.z
            else:
                u, v = co.x, co.y
            loop[uv_layer].uv = (u * UV_SCALE, v * UV_SCALE)


def build_and_export(style_name: str, builder_fn, out_dir: str) -> None:
    reset_scene()
    bm = bmesh.new()
    builder_fn(bm)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    apply_box_uvs(bm)

    mesh = bpy.data.meshes.new(f"Bookcase_{style_name}")
    bm.to_mesh(mesh)
    bm.free()

    c0, r0, m0, c1, r1, m1, c2, r2, m2 = STYLE_PALETTES[style_name]
    mesh.materials.append(make_material("BookcaseMain", c0, r0, m0))
    mesh.materials.append(make_material("BookcaseDark", c1, r1, m1))
    mesh.materials.append(make_material("BookcaseAccent", c2, r2, m2))

    obj = bpy.data.objects.new(f"Bookcase_{style_name}", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    # Triangulate cleanly for deterministic rendering & verify triangle count
    tri_mod = obj.modifiers.new(name="Triangulate", type="TRIANGULATE")
    tri_mod.quad_method = "BEAUTY"
    bpy.ops.object.modifier_apply(modifier=tri_mod.name)

    tri_count = len(obj.data.polygons)
    bb = [Vector(c) for c in obj.bound_box]
    min_v = Vector((min(v.x for v in bb), min(v.y for v in bb), min(v.z for v in bb)))
    max_v = Vector((max(v.x for v in bb), max(v.y for v in bb), max(v.z for v in bb)))

    out_path = os.path.join(out_dir, f"{style_name}.glb")
    bpy.ops.export_scene.gltf(
        filepath=out_path,
        export_format="GLB",
        use_selection=True,
        export_yup=True,
        export_normals=True,
        export_texcoords=True,
        export_materials="EXPORT",
    )
    size_kb = os.path.getsize(out_path) / 1024.0
    print(
        f"EXPORTED {style_name}.glb: {tri_count} tris, {size_kb:.1f} KB, "
        f"Blender bbox X=[{min_v.x:.4f},{max_v.x:.4f}] Y=[{min_v.y:.4f},{max_v.y:.4f}] Z=[{min_v.z:.4f},{max_v.z:.4f}]"
    )


def main() -> None:
    repo_root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    out_dir = os.path.join(repo_root, "game", "assets", "models", "bookcases")
    os.makedirs(out_dir, exist_ok=True)

    builders = [
        ("classic_oak", build_classic_oak),
        ("dark_study", build_dark_study),
        ("gothic", build_gothic),
        ("scifi", build_scifi),
        ("modern", build_modern),
        ("sign_plaque", build_sign_plaque),
    ]
    for name, fn in builders:
        build_and_export(name, fn, out_dir)


if __name__ == "__main__":
    main()
