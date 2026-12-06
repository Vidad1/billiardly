"""
Pocket Hex — the room (a seaside shack) in a low-poly style.

Run in Blender (Scripting → Run Script) or via MCP:
    exec(open("/Users/vidadi/Pool/Art/Blender/scripts/build_room.py").read())

Creates the PH_Room scene and exports Assets/Models/Room.fbx:
  • Room           — all the static furnishings (one object, several materials);
  • RouletteWheel  — the roulette wheel (pivot — the rotation axis), 37 sectors: 0 green, reds and blacks;
  • RouletteBall   — the roulette ball;
  • RoomCeiling    — the ceiling with beams (separate: the table top-view camera hides it);
  • RoomLamps      — housings of the pendant lamps, lanterns and the painting lamp (no shadows in Unity);
  • PoolLamp       — the lamp above the pool table (also hidden in the top view).
Blender coordinates: X — along the table, Y — across (Unity Z = −Y), Z — up; floor at Z = −0.78.
"""
import bpy, bmesh, math, random

random.seed(21)
EXPORT = "/Users/vidadi/Pool/Assets/Models/Room.fbx"

FX, FY, FZ, H = 5.1, 4.14, -0.78, 3.0    # room half-sizes, floor level, wall height (was 6.0 × 4.6: door/window walls −15 %, side walls −10 %)
TOP = FZ + H


# ----------------------------------------------------------------------------- materials
def srgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(((x + 0.055) / 1.055) ** 2.4 if x > 0.04045 else x / 12.92 for x in c)


def mat(name, hexc, rough=0.85, metal=0.0, emit=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*srgb(hexc), 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if emit > 0:
        b.inputs["Emission Color"].default_value = (*srgb(hexc), 1)
        b.inputs["Emission Strength"].default_value = emit
    m.diffuse_color = (*srgb(hexc), 1)
    return m


PALETTE = {
    "FloorA": "C7A07A", "FloorB": "B88F68", "FloorC": "BE9670",
    "Wall": "E8D7B9", "WallB": "DCC8A6", "WallSeam": "C9B391", "WallC": "E2CFAE", "WallTrim": "A8734E",
    "Wood": "8C5A3A", "WoodDark": "5E3A28", "Barrel": "9A6440", "Barrel2": "875536",
    "Rug": "D9774A", "RugTrim": "2F5E6E", "Sea": "4F8FC0", "Sky": "BFDDF2",
    "Metal": "5A5560", "Brass": "D9B45A", "RingRed": "D8402F", "RingWhite": "F4EFE4",
    "LampGlow": "FFE2A8", "Rope": "CDB487", "Bottle": "3F8C5A", "Bottle2": "8A4A2E", "Bottle3": "4C7BC9",
    "Crab": "E8643C", "CrabDark": "B8442A", "Plate": "F2EEE6", "Eye": "1E1B22",
    "Felt": "2F6E4F", "RouletteRed": "C9352B", "RouletteBlack": "2A2630", "RouletteGreen": "2F8A55",
    "Mug": "E7DCC6", "Beer": "E9A93A",
    "Mirror": "C9D9E4", "Coat": "3E6A5A", "CoatDark": "2C4C41", "Scarf": "D8402F",
    "Ceiling": "B88A62", "CeilingB": "AD7F58", "Shade": "2F6E4F",
    "Foam": "F7F1E1", "DiceBody": "B3201C", "DicePip": "F4EFE4", "Bottle4": "B9782E", "Bottle5": "2E4A36", "Label": "EFE5CB", "LabelB": "D9B45A", "LabelC": "B8442A", "Cork": "9C7248",
}
M = {}
for k, v in PALETTE.items():
    M[k] = mat(k, v, 0.05 if k == "Mirror" else (0.2 if k.startswith("Bottle") else 0.35 if k.startswith(("Brass", "Plate")) else 0.85),
               1.0 if k == "Mirror" else (0.6 if k == "Brass" else (0.4 if k == "Metal" else 0.0)),
               3.0 if k == "LampGlow" else (0.6 if k == "Sky" else 0.0))

# ----------------------------------------------------------------------------- scene
sc = bpy.data.scenes.get("PH_Room") or bpy.data.scenes.new("PH_Room")
bpy.context.window.scene = sc
for o in list(sc.objects):
    bpy.data.objects.remove(o, do_unlink=True)

PARTS = []
SEPARATE = []  # (name, parts) — objects that move separately from the room in the game


UV_SCALE = 0.5  # UV units per metre: one tile of the wear texture covers 2 m


def box_uvs(bm):
    """UVs by box projection in world space: each face takes the two axes it lies along (same texel size everywhere).
    V goes along the part's longer side in that plane — the texture's wood grain then runs along each plank, beam or leg."""
    uv = bm.loops.layers.uv.new("UVMap")
    lo = [min(v.co[i] for v in bm.verts) for i in range(3)]
    hi = [max(v.co[i] for v in bm.verts) for i in range(3)]
    size = [hi[i] - lo[i] for i in range(3)]
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        a, b = (0, 1) if az >= ax and az >= ay else (1, 2) if ax >= ay else (0, 2)
        u_axis, v_axis = (a, b) if size[b] >= size[a] else (b, a)
        for loop in f.loops:
            co = loop.vert.co
            loop[uv].uv = (co[u_axis] * UV_SCALE, co[v_axis] * UV_SCALE)


def add(bm, material, name="part", parts=PARTS, smooth=False):
    if not bm.loops.layers.uv:
        bm.normal_update()
        box_uvs(bm)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    sc.collection.objects.link(ob)
    me.materials.append(M[material] if isinstance(material, str) else material)
    for p in me.polygons:
        p.use_smooth = smooth
    if parts is not None:
        parts.append(ob)
    return ob


def box(x0, x1, y0, y1, z0, z1, material, name="box", parts=PARTS):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        v.co.x = x0 if v.co.x < 0 else x1
        v.co.y = y0 if v.co.y < 0 else y1
        v.co.z = z0 if v.co.z < 0 else z1
    return add(bm, material, name, parts)


def lathe(profile, seg, cx, cy, material, name="lathe", parts=PARTS, smooth=False, rot=0.0, loop=False):
    """Body of revolution: profile — [(radius, z)] bottom to top.
    loop=True — a closed profile (ring/hoop): the last contour connects to the first, no caps."""
    bm = bmesh.new()
    rings = []
    for r, z in profile:
        if r <= 1e-6:
            rings.append([bm.verts.new((cx, cy, z))])
        else:
            rings.append([bm.verts.new((cx + r * math.cos(rot + 2 * math.pi * i / seg),
                                        cy + r * math.sin(rot + 2 * math.pi * i / seg), z)) for i in range(seg)])
    for a, b in zip(rings, rings[1:]):
        if len(a) == 1 and len(b) == 1:
            continue
        if len(b) == 1:
            for i in range(seg):
                bm.faces.new((a[i], a[(i + 1) % seg], b[0]))
        elif len(a) == 1:
            for i in range(seg):
                bm.faces.new((a[0], b[(i + 1) % seg], b[i]))
        else:
            for i in range(seg):
                bm.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
    if loop:
        a, b = rings[-1], rings[0]
        for i in range(seg):
            bm.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
    else:
        if len(rings[0]) > 1:
            bm.faces.new(list(reversed(rings[0])))
        if len(rings[-1]) > 1:
            bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return add(bm, material, name, parts, smooth)


def ellipsoid(cx, cy, cz, rx, ry, rz, material, name="ell", u=10, v=6, parts=PARTS, smooth=False):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    for vert in bm.verts:
        vert.co.x = cx + vert.co.x * rx
        vert.co.y = cy + vert.co.y * ry
        vert.co.z = cz + vert.co.z * rz
    return add(bm, material, name, parts, smooth)


def rod(p0, p1, r, material, name="rod", seg=6, parts=PARTS):
    """A cylinder between two points."""
    from mathutils import Vector
    a, b = Vector(p0), Vector(p1)
    d = b - a
    length = d.length
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r, radius2=r, depth=length)
    rotq = Vector((0, 0, 1)).rotation_difference(d.normalized())
    for vert in bm.verts:
        vert.co = rotq @ vert.co + (a + b) / 2
    return add(bm, material, name, parts)


# ----------------------------------------------------------------------------- floor and walls
def floor():
    w, y = 0.22, -FY
    row = 0
    while y < FY:
        y1 = min(y + w, FY)
        cut = random.uniform(-FX * 0.6, FX * 0.6)
        for xa, xb in ((-FX, cut), (cut, FX)):
            tone = random.choice(["FloorA", "FloorB", "FloorC"])
            box(xa + 0.004, xb - 0.004, y + 0.004, y1 - 0.004, FZ - 0.06, FZ + random.uniform(-0.003, 0.003), tone, "Floor")
        y += w
        row += 1
    box(-FX, FX, -FY, FY, FZ - 0.1, FZ - 0.05, "WoodDark", "FloorBase")


def wall_x(y_inner, outward, openings=()):
    """A wall along X at y = y_inner (outward = −1 for the back, +1 for the front). openings: (x0, x1, z0, z1)."""
    t = 0.08
    y0, y1 = (y_inner - t, y_inner) if outward < 0 else (y_inner, y_inner + t)
    x, k = -FX, 0
    while x < FX:
        xa, xb = x, min(x + 0.18, FX)  # planks touch: a seam caught lamp shadows and ambient occlusion (dark stripes)
        tone = random.choice(["Wall", "WallB", "WallC"])
        # a plank that crosses an opening is cut exactly at the opening's edges (the window frame then fits the hole)
        pieces = [(xa, xb, [(FZ, TOP)])]
        for ox0, ox1, oz0, oz1 in openings:
            if xb <= ox0 or xa >= ox1:
                continue
            pieces = []
            if xa < ox0:
                pieces.append((xa, ox0, [(FZ, TOP)]))
            pieces.append((max(xa, ox0), min(xb, ox1), [(FZ, oz0), (oz1, TOP)]))
            if xb > ox1:
                pieces.append((ox1, xb, [(FZ, TOP)]))
        for pa, pb, zs in pieces:
            for z0, z1 in zs:
                box(pa, pb, y0, y1, z0, z1, tone, "Wall")
        x += 0.18
        k += 1
    # a backing without gaps, with cutouts for the openings
    by0, by1 = (y0 - 0.04, y0) if outward < 0 else (y1, y1 + 0.04)
    xs = sorted([-FX] + [v for o in openings for v in (o[0], o[1])] + [FX])
    for i in range(0, len(xs) - 1):
        xa, xb = xs[i], xs[i + 1]
        inside = [o for o in openings if abs(o[0] - xa) < 1e-6 and abs(o[1] - xb) < 1e-6]
        if inside:
            o = inside[0]
            box(xa, xb, by0, by1, FZ - 0.1, o[2], "WallSeam", "WallBack")
            box(xa, xb, by0, by1, o[3], TOP, "WallSeam", "WallBack")
        else:
            box(xa, xb, by0, by1, FZ - 0.1, TOP, "WallSeam", "WallBack")
    # baseboard and top beam
    sy = y_inner if outward < 0 else y_inner - 0.04
    box(-FX, FX, sy, sy + 0.04, FZ, FZ + 0.12, "WallTrim", "Trim")
    by = y_inner if outward < 0 else y_inner - 0.12
    box(-FX, FX, by, by + 0.12, TOP - 0.18, TOP, "WallTrim", "Beam")


def wall_y(x_inner, outward):
    t = 0.08
    x0, x1 = (x_inner - t, x_inner) if outward < 0 else (x_inner, x_inner + t)
    y = -FY
    while y < FY:
        box(x0, x1, y, min(y + 0.18, FY), FZ, TOP, random.choice(["Wall", "WallB", "WallC"]), "WallSide")
        y += 0.18
    bx0, bx1 = (x0 - 0.04, x0) if outward < 0 else (x1, x1 + 0.04)
    box(bx0, bx1, -FY, FY, FZ - 0.1, TOP, "WallSeam", "WallBack")
    tx = x_inner if outward < 0 else x_inner - 0.04
    box(tx, tx + 0.04, -FY, FY, FZ, FZ + 0.12, "WallTrim", "Trim")
    bx = x_inner if outward < 0 else x_inner - 0.12
    box(bx, bx + 0.12, -FY, FY, TOP - 0.18, TOP, "WallTrim", "Beam")


def window(x0, x1, z0, z1):
    """A window in the back wall: a lining inside the hole, a frame and a sill on the wall face, mullions, a "view" of the sea.
    Every board stands a few millimetres off the wall planks — no two faces share a plane (they flickered)."""
    y = -FY
    lin = 0.025                    # lining boards inside the hole cover the cut ends of the planks
    box(x0, x1, y - 0.12, y + 0.001, z0, z0 + lin - 0.002, "WallTrim", "Lining")  # 2 mm under the sill's top: no shared plane
    box(x0, x1, y - 0.12, y + 0.001, z1 - lin, z1, "WallTrim", "Lining")
    for sx in (x0, x1 - lin):
        box(sx, sx + lin, y - 0.12, y + 0.001, z0 + lin, z1 - lin, "WallTrim", "Lining")
    f0, f1 = y - 0.01, y + 0.03    # the frame is set 1 cm into the wall: no gap between it and the planks at any angle
    box(x0 - 0.08, x1 + 0.08, f0, f1, z1, z1 + 0.08, "WallTrim", "Frame")
    for sx in (x0 - 0.08, x1):
        box(sx, sx + 0.08, f0, f1, z0, z1, "WallTrim", "Frame")
    box(x0 - 0.1, x1 + 0.1, f0, y + 0.08, z0 - 0.06, z0 + lin, "WallTrim", "Sill")
    mx = (x0 + x1) / 2
    box(mx - 0.025, mx + 0.025, y - 0.05, y - 0.01, z0 + lin, z1 - lin, "WallTrim", "Mullion")
    box(x0 + lin, x1 - lin, y - 0.05, y - 0.01, (z0 + z1) / 2 - 0.02, (z0 + z1) / 2 + 0.02, "WallTrim", "Mullion")
    horizon = z0 + 0.42
    box(x0, x1, y - 0.13, y - 0.12, z0, horizon, "Sea", "WindowSea")
    box(x0, x1, y - 0.13, y - 0.12, horizon, z1, "Sky", "WindowSky")
    box(x0, x1, y - 0.119, y - 0.117, horizon - 0.012, horizon, "RingWhite", "WindowFoam")
    box(x0 + (x1 - x0) * 0.55, x0 + (x1 - x0) * 0.75, y - 0.117, y - 0.115, horizon, horizon + 0.05, "Barrel", "WindowIsland")
    # a potted plant on the windowsill
    zp = z0 + lin  # on the sill
    lathe([(0.0, zp), (0.06, zp), (0.075, zp + 0.1), (0.0, zp + 0.1)], 8, x0 + 0.15, y + 0.045, "RingRed", "Pot")
    for k in range(5):
        a = k * 2 * math.pi / 5
        rod((x0 + 0.15, y + 0.045, zp + 0.1), (x0 + 0.15 + 0.07 * math.cos(a), y + 0.045 + 0.05 * math.sin(a), zp + 0.24), 0.012, "Bottle", "Leaf", 4)


# ----------------------------------------------------------------------------- furniture and decor
def barrel(cx, cy, h=0.85, r=0.3):
    seg = 14
    prof = [(0.0, FZ), (r * 0.86, FZ), (r * 0.95, FZ + h * 0.2), (r, FZ + h * 0.5), (r * 0.95, FZ + h * 0.8), (r * 0.86, FZ + h), (0.0, FZ + h)]
    ob = lathe(prof, seg, cx, cy, "Barrel", "Barrel")
    # rivets: alternating tones in vertical stripes
    ob.data.materials.append(M["Barrel2"])
    for p in ob.data.polygons:
        ang = math.atan2(p.center.y - cy, p.center.x - cx)
        if int((ang + math.pi) / (2 * math.pi) * seg) % 2 == 0 and abs(p.normal.z) < 0.9:
            p.material_index = 1
    for zf in (0.12, 0.5, 0.88):
        z = FZ + h * zf
        rr = r * (0.95 if zf != 0.5 else 1.0) + 0.01
        lathe([(rr - 0.012, z - 0.02), (rr, z - 0.02), (rr, z + 0.02), (rr - 0.012, z + 0.02)], seg, cx, cy, "Metal", "Hoop", loop=True)
    # a lid made of planks
    for k in range(-2, 3):
        w = r * 0.8 * math.sqrt(max(0.0, 1 - (k * 0.32) ** 2))
        box(cx - w, cx + w, cy + k * r * 0.32 - r * 0.15, cy + k * r * 0.32 + r * 0.15, FZ + h, FZ + h + 0.012, "Wood", "Lid")


def crate(cx, cy, s=0.55, h=0.5, z=FZ):
    """A slatted crate. No two faces share a plane (it flickered): the posts stop under the lid,
    the side slats stop short of the end slats, and the end slats stick out past the posts."""
    t = 0.04
    lid = 0.02
    for sx in (-1, 1):
        for sy in (-1, 1):
            box(cx + sx * s / 2 - (t if sx > 0 else 0), cx + sx * s / 2 + (t if sx < 0 else 0),
                cy + sy * s / 2 - (t if sy > 0 else 0), cy + sy * s / 2 + (t if sy < 0 else 0), z, z + h - lid, "WoodDark", "CratePost")
    for k in range(4):
        zz = z + 0.03 + k * (h - 0.06) / 4
        z1 = zz + (h - 0.1) / 4 - 0.02
        for sy in (-1, 1):   # end slats (along X), 1 cm outside the posts
            y = cy + sy * (s / 2 + 0.002)
            box(cx - s / 2 - 0.006, cx + s / 2 + 0.006, y - 0.01, y + 0.01, zz, z1, "Wood", "Slat")
        for sx in (-1, 1):   # side slats (along Y), between the end slats, a little lower
            x = cx + sx * (s / 2 + 0.002)
            box(x - 0.01, x + 0.01, cy - s / 2 + 0.013, cy + s / 2 - 0.013, zz + 0.004, z1 - 0.004, "Wood", "Slat")
    box(cx - s / 2 - 0.004, cx + s / 2 + 0.004, cy - s / 2 - 0.004, cy + s / 2 + 0.004, z + h - lid, z + h, "Wood", "CrateTop")


BOTTLE_KINDS = ("wine", "beer", "liquor", "flask", "tall")


def curved_label(cx, cy, r, z0, z1, face, arc, material, seg=14):
    """A paper label hugging a round bottle: one thin surface 0.8 mm off the glass. Its corners sit on the same angles
    as the bottle's own facets (the bottle is a lathe of seg sides), so it lies parallel to every facet — no gap, no thickness."""
    step = 2 * math.pi / seg
    n = max(1, min(seg, int(round(arc / step))))
    first = int(round(face / step)) - n // 2
    rr = r + 0.0008
    bm = bmesh.new()
    cols = []
    for j in range(n + 1 if n < seg else n):
        a = (first + j) * step
        cols.append((bm.verts.new((cx + rr * math.cos(a), cy + rr * math.sin(a), z0)),
                     bm.verts.new((cx + rr * math.cos(a), cy + rr * math.sin(a), z1))))
    for j in range(n):
        c0, c1 = cols[j], cols[(j + 1) % len(cols)]
        bm.faces.new((c0[0], c1[0], c1[1], c0[1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    # recalc may point a lone strip inward — make every face look away from the bottle's axis
    for f in bm.faces:
        c = f.calc_center_median()
        if (c.x - cx) * f.normal.x + (c.y - cy) * f.normal.y < 0:
            f.normal_flip()
    return add(bm, material, "Label", smooth=True)


def bottle(cx, cy, z, color, kind="wine", s=1.0, face=math.pi, label="Label"):
    """A bottle standing at (cx, cy) on height z; kind — its shape; s — size; face — where the label looks (radians, π = −X)."""
    seg = 14
    if kind == "liquor":
        # a square bottle: four-sided body with chamfers, a short neck, a flat label on the front
        w = 0.042 * s
        lathe([(0.0, z), (w, z), (w * 1.02, z + 0.15 * s), (w * 0.55, z + 0.18 * s), (0.014 * s, z + 0.2 * s), (0.014 * s, z + 0.24 * s),
               (0.0, z + 0.24 * s)], 4, cx, cy, color, "Bottle", smooth=False, rot=math.pi / 4 + face)
        lathe([(0.0, z + 0.24 * s), (0.018 * s, z + 0.24 * s), (0.018 * s, z + 0.265 * s), (0.0, z + 0.265 * s)], 10, cx, cy, "Cork", "Cap")
        dx, dy = math.cos(face), math.sin(face)
        d = w * 0.7071 + 0.0008                    # 0.8 mm in front of the flat face (the square's half-width at 45°)
        px, py = cx + dx * d, cy + dy * d
        tx, ty = -dy, dx
        hw = w * 0.5
        bm = bmesh.new()
        q = [bm.verts.new((px + tx * hw * sx, py + ty * hw * sx, zz)) for sx, zz in ((-1, z + 0.04 * s), (1, z + 0.04 * s), (1, z + 0.12 * s), (-1, z + 0.12 * s))]
        bm.faces.new(q)
        add(bm, label, "Label")
        return
    if kind == "flask":
        # a round-bellied bottle with a long thin neck
        rb = 0.05 * s
        lathe([(0.0, z), (rb * 0.6, z), (rb, z + 0.04 * s), (rb, z + 0.08 * s), (rb * 0.55, z + 0.12 * s), (0.012 * s, z + 0.15 * s),
               (0.012 * s, z + 0.22 * s), (0.016 * s, z + 0.225 * s), (0.016 * s, z + 0.235 * s), (0.0, z + 0.235 * s)], seg, cx, cy, color, "Bottle", smooth=True)
        lathe([(0.0, z + 0.235 * s), (0.011 * s, z + 0.235 * s), (0.011 * s, z + 0.26 * s), (0.0, z + 0.26 * s)], 8, cx, cy, "Cork", "Cork")
        curved_label(cx, cy, rb, z + 0.045 * s, z + 0.075 * s, face, 2.2, label)
        return
    # round bottles: wine (wide, sloping shoulders), beer (short, long neck), tall (slim)
    r, body, neck_r, top = {"wine": (0.037, 0.19, 0.013, 0.31), "beer": (0.031, 0.13, 0.011, 0.23), "tall": (0.028, 0.22, 0.011, 0.34)}[kind]
    r, body, neck_r, top = r * s, body * s, neck_r * s, top * s
    shoulder = body + (0.06 if kind == "wine" else 0.045) * s
    lathe([(0.0, z + 0.008 * s), (r * 0.6, z + 0.004 * s), (r * 0.92, z), (r, z + 0.012 * s), (r, z + body),
           (r * 0.82, z + body + (shoulder - body) * 0.45), (neck_r * 1.25, z + shoulder), (neck_r, z + shoulder + 0.02 * s),
           (neck_r, z + top - 0.012 * s), (neck_r * 1.3, z + top - 0.01 * s), (neck_r * 1.3, z + top), (0.0, z + top)],
          seg, cx, cy, color, "Bottle", smooth=True)
    cap = "Cork" if kind != "beer" else "Metal"
    lathe([(0.0, z + top), (neck_r * 1.05, z + top), (neck_r * 1.05, z + top + 0.012 * s), (0.0, z + top + 0.014 * s)], 8, cx, cy, cap, "Cap")
    curved_label(cx, cy, r, z + body * 0.3, z + body * 0.78, face, 2.2, label)
    if kind != "beer":
        curved_label(cx, cy, neck_r, z + shoulder + 0.03 * s, z + shoulder + 0.05 * s, face, 2 * math.pi, "LabelB")


def separate_mug(name, parts):
    """A mug object and its beer as a second object «<name>_Beer» (the game lowers the beer while someone drinks)."""
    beer = [o for o in parts if o.name.split(".")[0].startswith("Beer")]  # the beer and its foam
    SEPARATE.append((name, [o for o in parts if o not in beer]))
    SEPARATE.append((name + "_Beer", beer))


def mug(cx, cy, z):
    lathe([(0.0, z), (0.04, z), (0.042, z + 0.11), (0.036, z + 0.11), (0.036, z + 0.02), (0.0, z + 0.02)], 10, cx, cy, "Mug", "Mug")
    lathe([(0.0, z + 0.02), (0.035, z + 0.02), (0.035, z + 0.095), (0.0, z + 0.095)], 10, cx, cy, "Beer", "Beer")
    # foam like on a real pint: it climbs the glass at the rim and slopes down to the beer level toward the middle,
    # where the beer itself shows (a concave meniscus, not a ring). Part of the beer object: it sinks with the level.
    lathe([(0.0352, z + 0.0945), (0.014, z + 0.0945), (0.014, z + 0.0951), (0.021, z + 0.0962), (0.027, z + 0.0985),
           (0.0315, z + 0.1015), (0.0345, z + 0.1045), (0.0352, z + 0.1052)], 12, cx, cy, "Foam", "BeerFoam", smooth=True, loop=True)
    box(cx + 0.04, cx + 0.065, cy - 0.008, cy + 0.008, z + 0.03, z + 0.09, "Mug", "Handle")


def stool(cx, cy, h=0.72):
    for k in range(4):
        a = math.pi / 4 + k * math.pi / 2
        rod((cx + 0.15 * math.cos(a), cy + 0.15 * math.sin(a), FZ), (cx + 0.09 * math.cos(a), cy + 0.09 * math.sin(a), FZ + h - 0.04), 0.016, "Metal", "StoolLeg")
    lathe([(0.13, FZ + h * 0.35), (0.14, FZ + h * 0.35), (0.14, FZ + h * 0.35 + 0.02), (0.13, FZ + h * 0.35 + 0.02)], 12, cx, cy, "Metal", "Footrest", loop=True)
    lathe([(0.0, FZ + h - 0.04), (0.16, FZ + h - 0.04), (0.18, FZ + h), (0.15, FZ + h + 0.03), (0.0, FZ + h + 0.035)], 12, cx, cy, "RingRed", "Seat", smooth=True)


def chair(cx, cy, facing):
    """Chair: seat, 4 legs, a slatted back; facing — the angle the sitter faces."""
    ca, sa = math.cos(facing), math.sin(facing)

    def P(lx, ly, z):  # local → world (ly forward)
        return (cx + lx * sa + ly * ca, cy - lx * ca + ly * sa, z)

    seat_z = FZ + 0.46
    for lx in (-0.19, 0.19):
        for ly in (-0.19, 0.19):
            x0, y0, _ = P(lx, ly, 0)
            rod((x0, y0, FZ), (x0, y0, seat_z), 0.02, "WoodDark", "ChairLeg")
    bm = bmesh.new()
    pts = [P(-0.23, -0.23, seat_z), P(0.23, -0.23, seat_z), P(0.23, 0.23, seat_z), P(-0.23, 0.23, seat_z)]
    vs = [bm.verts.new(p) for p in pts] + [bm.verts.new((p[0], p[1], p[2] + 0.04)) for p in pts]
    for f in ((0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)):
        bm.faces.new([vs[i] for i in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    add(bm, "Wood", "ChairSeat")
    for lx in (-0.19, 0.19):
        x0, y0, _ = P(lx, -0.21, 0)
        rod((x0, y0, seat_z), (x0, y0, seat_z + 0.48), 0.02, "WoodDark", "ChairBack")
    for k in range(3):
        z = seat_z + 0.2 + k * 0.12
        a, b = P(-0.2, -0.21, z), P(0.2, -0.21, z)
        rod(a, b, 0.018, "Wood", "ChairSlat", 4)


def crab(cx, cy, z, ang):
    ca, sa = math.cos(ang), math.sin(ang)

    def P(lx, ly, lz):
        return (cx + lx * ca - ly * sa, cy + lx * sa + ly * ca, z + lz)

    bx, by, bz = P(0, 0, 0.022)
    ob = ellipsoid(bx, by, bz, 0.075, 0.055, 0.03, "Crab", "CrabBody", 10, 6)
    ob.rotation_euler.z = 0  # the shape is already rotated via P
    for side in (-1, 1):
        # claws: the arm starts inside the shell, a joint, and the pincer sits on the arm's end (nothing floats)
        x0, y0, z0 = P(0.045, side * 0.03, 0.022)
        x1, y1, z1 = P(0.105, side * 0.062, 0.03)
        rod((x0, y0, z0), (x1, y1, z1), 0.011, "CrabDark", "Arm", 6)
        ellipsoid(x1, y1, z1, 0.013, 0.013, 0.012, "CrabDark", "ClawJoint", 6, 4)
        ex, ey, ez = P(0.128, side * 0.07, 0.032)
        ellipsoid(ex, ey, ez, 0.028, 0.02, 0.016, "Crab", "Claw", 8, 5)
        # legs
        for k in range(3):
            lx = -0.03 + k * 0.03
            a0 = P(lx, side * 0.035, 0.02)  # inside the shell
            a1 = P(lx - 0.02, side * 0.1, 0.03)
            a2 = P(lx - 0.035, side * 0.13, 0.0)
            rod(a0, a1, 0.006, "CrabDark", "Leg", 4)
            rod(a1, a2, 0.005, "CrabDark", "Leg", 4)
        # eyes on stalks
        s0 = P(0.055, side * 0.018, 0.045)
        s1 = P(0.06, side * 0.02, 0.07)
        rod(s0, s1, 0.004, "CrabDark", "Stalk", 4)
        ellipsoid(s1[0], s1[1], s1[2], 0.009, 0.009, 0.009, "Eye", "Eye", 6, 4)


def dining_set(cx, cy):
    top_z = FZ + 0.76
    lathe([(0.0, top_z - 0.05), (0.62, top_z - 0.05), (0.65, top_z - 0.02), (0.62, top_z), (0.0, top_z)], 16, cx, cy, "Wood", "TableTop")
    lathe([(0.28, FZ), (0.3, FZ + 0.03), (0.06, FZ + 0.08), (0.07, top_z - 0.06), (0.15, top_z - 0.05)], 10, cx, cy, "WoodDark", "TableBase")
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        chair(cx + 0.92 * math.cos(a), cy + 0.92 * math.sin(a), a + math.pi)
    # plate with crabs
    lathe([(0.0, top_z), (0.16, top_z), (0.24, top_z + 0.025), (0.22, top_z + 0.03), (0.15, top_z + 0.008), (0.0, top_z + 0.008)], 20, cx, cy, "Plate", "Plate", smooth=True)
    for k, (dx, dy, a) in enumerate([(-0.07, -0.04, 0.4), (0.07, -0.03, 2.6), (0.0, 0.08, -1.6)]):
        n = len(PARTS)
        crab(cx + dx, cy + dy, top_z + 0.01, a)
        SEPARATE.append((f"DiningCrab_{k}", PARTS[n:]))
        del PARTS[n:]
    # mugs (separate objects — people drink from them) and napkins for 4 places; mug k is at chair k
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        n = len(PARTS)
        mug(cx + 0.42 * math.cos(a), cy + 0.42 * math.sin(a), top_z)
        separate_mug(f"DiningMug_{k}", PARTS[n:])
        del PARTS[n:]
        box(cx + 0.45 * math.cos(a) - 0.08, cx + 0.45 * math.cos(a) + 0.08, cy + 0.45 * math.sin(a) - 0.08, cy + 0.45 * math.sin(a) + 0.08,
            top_z, top_z + 0.004, "RingWhite", "Napkin")


BAR_DEPTH = 0.5  # the counter is 0.5 m deep; behind it a walkway to the bottle shelves on the wall


def bar(x_in, y0, y1):
    """Bar counter along the right wall (x_in — the inner edge, the side with the stools); behind it a passage to the wall."""
    h = 1.05
    x_back = x_in + BAR_DEPTH
    box(x_in, x_back, y0, y1, FZ, FZ + 0.08, "WoodDark", "BarPlinth")
    y = y0
    k = 0
    while y < y1:
        # 3 mm seams between the boards (they were 8 mm: the dark body behind showed as wide stripes)
        box(x_in, x_in + 0.06, y + 0.0015, min(y + 0.16, y1) - 0.0015, FZ + 0.08, FZ + h - 0.06, "Wood" if k % 2 else "Barrel", "BarPanel")
        y += 0.16
        k += 1
    box(x_in + 0.06, x_back, y0, y1, FZ + 0.08, FZ + h - 0.06, "WoodDark", "BarBody")
    box(x_in - 0.08, x_back + 0.04, y0 - 0.08, y1 + 0.08, FZ + h - 0.06, FZ + h, "Wood", "BarTop")
    # the brass foot rail on brackets fixed to the counter front (it used to hang in the air)
    box(x_in - 0.12, x_in - 0.08, y0 - 0.04, y1 + 0.04, FZ + 0.16, FZ + 0.2, "Brass", "BarFootrail")
    n = max(2, int((y1 - y0) / 0.9) + 1)
    for i in range(n):
        by = y0 + (y1 - y0) * i / (n - 1)
        box(x_in - 0.1, x_in + 0.001, by - 0.015, by + 0.015, FZ + 0.165, FZ + 0.195, "Brass", "BarFootrailBracket")
    # bottles on the counter — each its own object: they can be taken and drunk (they come back in the game)
    cols = ["Bottle", "Bottle2", "Bottle3", "Bottle4", "Bottle5"]
    labels = ["Label", "Label", "LabelB", "LabelC"]
    for k, (yy, kind) in enumerate(zip([y0 + 0.15, y0 + 1.0, y0 + 2.0], ["wine", "beer", "liquor"])):  # between the stools
        n0 = len(PARTS)
        bottle(x_in + 0.3, yy, FZ + h, cols[k % len(cols)], kind, 1.0, math.pi + random.uniform(-0.3, 0.3), labels[k % len(labels)])
        SEPARATE.append((f"BarBottle_{k}", PARTS[n0:]))
        del PARTS[n0:]
    # bottle shelves on the wall: a jumble of shapes and sizes, uneven gaps, slightly turned — each bottle can be taken
    rnd = random.Random(7)
    shelf_k = 0
    for shelf_z in (FZ + 1.5, FZ + 1.95):
        box(FX - 0.32, FX - 0.08, y0 + 0.2, y1 - 0.2, shelf_z - 0.03, shelf_z, "WoodDark", "Shelf")
        yy = y0 + 0.3 + rnd.uniform(0.0, 0.08)
        while yy < y1 - 0.3:
            kind = rnd.choice(BOTTLE_KINDS)
            size = rnd.uniform(0.82, 1.12)
            n0 = len(PARTS)
            bottle(FX - 0.2 + rnd.uniform(-0.05, 0.05), yy, shelf_z, rnd.choice(cols), kind, size,
                   math.pi + rnd.uniform(-0.6, 0.6), rnd.choice(labels))
            SEPARATE.append((f"ShelfBottle_{shelf_k}", PARTS[n0:]))
            del PARTS[n0:]
            shelf_k += 1
            yy += (0.09 if kind in ("beer", "tall") else 0.11) * size + rnd.uniform(0.05, 0.2)  # sometimes a wide gap
    for k, yy in enumerate(range(3)):
        sy = y0 + 0.5 + k * ((y1 - y0 - 1.0) / 2)
        stool(x_in - 0.45, sy)
        # a beer mug on the counter in front of the stool — a separate object (people drink from it)
        n0 = len(PARTS)
        mug(x_in + 0.06, sy, FZ + h)
        separate_mug(f"BarMug_{k}", PARTS[n0:])
        del PARTS[n0:]


def wall_lamp(x, y, z, facing_y=1):
    # the plate is 4 mm off the wall: if its back face coincides with the wall, the textures flicker
    box(x - 0.06, x + 0.06, y + 0.004 * facing_y, y + 0.044 * facing_y, z - 0.1, z + 0.1, "Metal", "LampPlate")
    rod((x, y + 0.02 * facing_y, z), (x, y + 0.16 * facing_y, z), 0.012, "Metal", "LampArm", 5)
    cx, cy = x, y + 0.2 * facing_y
    lathe([(0.0, z - 0.16), (0.07, z - 0.16), (0.07, z - 0.14), (0.0, z - 0.14)], 8, cx, cy, "Metal", "LanternBase")
    lathe([(0.0, z - 0.14), (0.045, z - 0.14), (0.05, z - 0.04), (0.04, z + 0.02), (0.0, z + 0.03)], 8, cx, cy, "LampGlow", "LanternGlass", smooth=True)
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        rod((cx + 0.06 * math.cos(a), cy + 0.06 * math.sin(a), z - 0.15), (cx + 0.055 * math.cos(a), cy + 0.055 * math.sin(a), z + 0.03), 0.006, "Metal", "Cage", 4)
    lathe([(0.0, z + 0.03), (0.08, z + 0.03), (0.0, z + 0.11)], 8, cx, cy, "Metal", "LanternRoof")


# ----------------------------------------------------------------------------- ceiling and lamps

CEILING_PARTS = []
POOL_LAMP_PARTS = []


def ceiling():
    """A plank ceiling at wall height, cross beams and a thick deck on top (so the sun doesn't shine through)."""
    x, k = -FX, 0
    while x < FX:
        x1 = min(x + 0.26, FX)
        box(x + 0.004, x1 - 0.004, -FY, FY, TOP - 0.05, TOP, "Ceiling" if k % 2 else "CeilingB", "CeilingBoard", CEILING_PARTS)
        x = x1
        k += 1
    box(-FX - 0.16, FX + 0.16, -FY - 0.16, FY + 0.16, TOP, TOP + 0.14, "WoodDark", "Roof", CEILING_PARTS)
    for bx in (-4.5, -3.0, -1.5, 0.0, 1.5, 3.0, 4.5):
        box(bx - 0.09, bx + 0.09, -FY, FY, TOP - 0.24, TOP - 0.05, "WoodDark", "CeilingBeam", CEILING_PARTS)
    # no beams along the walls: the walls' own top beam is there (two beams in one place flicker)


def shade(cx, cy, zb, r, material, parts):
    """A dome shade with thickness (visible from outside and inside) and a glowing bulb inside."""
    lathe([(0.0, zb + 0.2 * r / 0.24), (0.07, zb + 0.2 * r / 0.24), (r * 0.9, zb + 0.035), (r, zb),
           (r - 0.012, zb + 0.004), (r * 0.86, zb + 0.035), (0.06, zb + 0.18 * r / 0.24), (0.0, zb + 0.18 * r / 0.24)],
          16, cx, cy, material, "Shade", parts=parts, smooth=True)
    ellipsoid(cx, cy, zb + 0.07, 0.055, 0.055, 0.05, "LampGlow", "Bulb", parts=parts, smooth=True)


def pool_lamp(cx, cy, zb):
    """A classic pool lamp: a round wooden bar on two rods from the ceiling; three green shades hang from it on short stems
    (each shade's tip — a brass socket — is below the bar, nothing goes through it)."""
    r_bar = 0.035
    top = zb + 0.2                      # the top of a shade (r = 0.24, see shade())
    z_bar = top + 0.1 + r_bar           # bar axis: a 10 cm stem between the shade's tip and the bar
    rod((cx - 0.95, cy, z_bar), (cx + 0.95, cy, z_bar), r_bar, "Wood", "LampBar", 12, POOL_LAMP_PARTS)
    for sx in (-1, 1):
        # brass end caps and the rods up to the ceiling beam
        rod((cx + sx * 0.95, cy, z_bar), (cx + sx * 0.99, cy, z_bar), r_bar + 0.006, "Brass", "LampCap", 12, POOL_LAMP_PARTS)
        rod((cx + sx * 0.6, cy, z_bar + r_bar - 0.005), (cx + sx * 0.6, cy, TOP - 0.24), 0.01, "Metal", "LampRod", 6, POOL_LAMP_PARTS)
        lathe([(0.0, z_bar + r_bar - 0.01), (0.022, z_bar + r_bar - 0.01), (0.018, z_bar + r_bar + 0.02), (0.0, z_bar + r_bar + 0.02)],
              8, cx + sx * 0.6, cy, "Brass", "LampRodClamp", POOL_LAMP_PARTS)
    for dx in (-0.62, 0.0, 0.62):
        shade(cx + dx, cy, zb, 0.24, "Shade", POOL_LAMP_PARTS)
        # the shade's tip: a brass socket on the shade, a stem up to a collar that wraps the bar from below
        lathe([(0.0, top - 0.005), (0.04, top - 0.005), (0.03, top + 0.035), (0.0, top + 0.035)], 10, cx + dx, cy, "Brass", "ShadeSocket",
              POOL_LAMP_PARTS, smooth=True)
        rod((cx + dx, cy, top + 0.03), (cx + dx, cy, z_bar - r_bar + 0.004), 0.011, "Brass", "ShadeStem", 6, POOL_LAMP_PARTS)
        rod((cx + dx - 0.025, cy, z_bar), (cx + dx + 0.025, cy, z_bar), r_bar + 0.007, "Brass", "ShadeCollar", 12, POOL_LAMP_PARTS)


def pendant(cx, cy, zb):
    """A pendant lamp on a cord (dining table, bar, roulette)."""
    r = 0.19
    top = zb + 0.2 * r / 0.24 - 0.005  # the shade's top (see shade()), the socket sinks into it a little
    rod((cx, cy, top + 0.04), (cx, cy, TOP - 0.05), 0.008, "Metal", "Cord", 5)
    lathe([(0.0, top + 0.04), (0.035, top + 0.04), (0.04, top), (0.0, top)], 8, cx, cy, "Brass", "Socket", smooth=True)
    shade(cx, cy, zb, r, "Brass", PARTS)


# Where the lamps hang (Blender): the Unity lights go to the same points (RoomLights in Unity, x → −x, y → −z).
POOL_LAMP_Z = 1.15                     # bottom of the shades above the cloth (cloth ≈ z 0)
# the room's layout (Blender x, y) — also in Unity (HubLayout, RoomLighting): change both together
DINING = (-3.55, 1.94)
ROULETTE = (2.8, 3.35)  # the back edge 0.29 m off the front wall
BAR_Y = (-3.14, -0.14)
BAR_LAMP_IN = 0.8                      # the two lamps over the bar: this far in from the counter's ends
PENDANTS = [(DINING[0], DINING[1], 1.2), (FX - 1.25, BAR_Y[0] + BAR_LAMP_IN, 1.35), (FX - 1.25, BAR_Y[1] - BAR_LAMP_IN, 1.35),
            (ROULETTE[0], ROULETTE[1], 1.35)]


def wall_lamp_x(x, y, z, facing_x=-1):
    """A lantern on a side wall (x = ±FX), facing into the room along X."""
    box(x + 0.004 * facing_x, x + 0.044 * facing_x, y - 0.06, y + 0.06, z - 0.1, z + 0.1, "Metal", "LampPlate")
    rod((x + 0.02 * facing_x, y, z), (x + 0.16 * facing_x, y, z), 0.012, "Metal", "LampArm", 5)
    cx, cy = x + 0.2 * facing_x, y
    lathe([(0.0, z - 0.16), (0.07, z - 0.16), (0.07, z - 0.14), (0.0, z - 0.14)], 8, cx, cy, "Metal", "LanternBase")
    lathe([(0.0, z - 0.14), (0.045, z - 0.14), (0.05, z - 0.04), (0.04, z + 0.02), (0.0, z + 0.03)], 8, cx, cy, "LampGlow", "LanternGlass", smooth=True)
    for k in range(4):
        a = k * math.pi / 2 + math.pi / 4
        rod((cx + 0.06 * math.cos(a), cy + 0.06 * math.sin(a), z - 0.15), (cx + 0.055 * math.cos(a), cy + 0.055 * math.sin(a), z + 0.03), 0.006, "Metal", "Cage", 4)
    lathe([(0.0, z + 0.03), (0.08, z + 0.03), (0.0, z + 0.11)], 8, cx, cy, "Metal", "LanternRoof")


def corner_posts():
    """Corner posts: outside, the walls don't meet at the corners (a 12×12 cm gap the sun shone through)."""
    for sx in (-1, 1):
        for sy in (-1, 1):
            xa, xb = sorted((sx * (FX + 0.17), sx * (FX - 0.035)))
            ya, yb = sorted((sy * (FY + 0.17), sy * (FY - 0.035)))
            box(xa, xb, ya, yb, FZ - 0.1, TOP, "WallTrim", "CornerPost")


# lanterns: two on the window wall (by the ship's wheel; between the life buoy and a window) and one on the side wall left of the bar
LIFE_RING_X = -0.2                     # the life buoy, a little left of the middle: the lantern hangs between it and the right window
BACK_LANTERNS = (-3.25, 0.67)          # by the ship's wheel; midway between the buoy (edge 0.11) and the window's frame (1.22)
SIDE_LANTERN_Y = 0.35


def life_ring(cx, z, y):
    """A life buoy: 4 red and 4 white sections; hangs on a wooden peg through its hole."""
    seg, rs, R0, r0 = 16, 10, 0.24, 0.07
    bm = bmesh.new()
    verts = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        verts.append([bm.verts.new((cx + (R0 + r0 * math.cos(b)) * math.cos(a), y + r0 * math.sin(b), z + (R0 + r0 * math.cos(b)) * math.sin(a)))
                      for b in [2 * math.pi * j / rs for j in range(rs)]])
    sections = []
    for i in range(seg):
        for j in range(rs):
            bm.faces.new((verts[i][j], verts[(i + 1) % seg][j], verts[(i + 1) % seg][(j + 1) % rs], verts[i][(j + 1) % rs]))
            sections.append((i // 2) % 2)  # a section 2 segments wide: red / white
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)  # without this the torus renders "inside out"
    ob = add(bm, "RingRed", "LifeRing", smooth=True)
    ob.data.materials.append(M["RingWhite"])
    for p, sec in zip(ob.data.polygons, sections):
        p.material_index = sec
    # the peg from the wall passes through the buoy's hole near the top edge
    zp = z + (R0 - r0) - 0.017
    rod((cx, y - 0.09, zp), (cx, y + 0.1, zp), 0.015, "WoodDark", "Peg", 8)
    ellipsoid(cx, y + 0.105, zp, 0.024, 0.012, 0.024, "WoodDark", "PegKnob", 8, 5)


def coat_rack(cx, cy):
    from mathutils import Vector
    """A floor coat stand: a pole on three legs, hooks; a jacket, a scarf, a cap and a hat hang on them."""
    top = FZ + 1.85
    rod((cx, cy, FZ + 0.03), (cx, cy, top), 0.022, "WoodDark", "RackPole", 8)
    ellipsoid(cx, cy, top + 0.025, 0.035, 0.035, 0.035, "Wood", "RackKnob", 8, 6)
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.3
        rod((cx, cy, FZ + 0.18), (cx + 0.3 * math.cos(a), cy + 0.3 * math.sin(a), FZ + 0.02), 0.016, "WoodDark", "RackFoot", 6)
    hooks = []
    for k in range(4):
        a = 2 * math.pi * k / 4 + math.pi / 4
        hx, hy = cx + 0.16 * math.cos(a), cy + 0.16 * math.sin(a)
        rod((cx, cy, top - 0.12), (hx, hy, top - 0.06), 0.011, "Brass", "RackHook", 6)
        ellipsoid(hx, hy, top - 0.055, 0.016, 0.016, 0.016, "Brass", "RackHookEnd", 6, 4)
        hooks.append((hx, hy, a))
    # jacket: shoulders on a hook, a long panel down, sleeves
    hx, hy, a = hooks[0]
    ox, oy = math.cos(a) * 0.06, math.sin(a) * 0.06
    coat = lathe([(0.0, top - 0.86), (0.17, top - 0.86), (0.15, top - 0.5), (0.17, top - 0.22), (0.12, top - 0.12), (0.0, top - 0.1)],
                 12, hx + ox, hy + oy, "Coat", "Coat", smooth=True)
    for v in coat.data.vertices:  # the jacket is flat: squash it across (along the direction to the pole)
        d = Vector((v.co.x - hx - ox, v.co.y - hy - oy))
        along = d.x * math.cos(a) + d.y * math.sin(a)
        v.co.x -= math.cos(a) * along * 0.55
        v.co.y -= math.sin(a) * along * 0.55
    ellipsoid(hx + ox, hy + oy, top - 0.1, 0.07, 0.06, 0.06, "CoatDark", "CoatCollar", 8, 6, smooth=True)
    for s in (-1, 1):
        px, py = -math.sin(a) * 0.17 * s, math.cos(a) * 0.17 * s
        rod((hx + ox + px, hy + oy + py, top - 0.2), (hx + ox + px * 1.1, hy + oy + py * 1.1, top - 0.68), 0.05, "CoatDark", "CoatSleeve", 8)
    # scarf
    hx, hy, a = hooks[2]
    rod((hx, hy, top - 0.07), (hx + 0.03 * math.cos(a), hy + 0.03 * math.sin(a), top - 0.55), 0.035, "Scarf", "Scarf", 6)
    rod((hx, hy, top - 0.07), (hx + 0.08 * math.cos(a), hy + 0.08 * math.sin(a), top - 0.42), 0.035, "Scarf", "Scarf", 6)
    # a cap on the top hook and a hat on another hook
    hx, hy, a = hooks[1]
    ellipsoid(hx, hy, top - 0.02, 0.09, 0.085, 0.055, "RingRed", "RackCap", 10, 6, smooth=True)
    ellipsoid(hx + 0.08 * math.cos(a), hy + 0.08 * math.sin(a), top - 0.045, 0.065, 0.055, 0.009, "RingRed", "RackCapVisor", 10, 4, smooth=True)
    hx, hy, a = hooks[3]
    lathe([(0.0, top - 0.07), (0.13, top - 0.075), (0.135, top - 0.065), (0.0, top - 0.06)], 14, hx, hy, "Barrel2", "RackHatBrim", smooth=True)
    lathe([(0.08, top - 0.07), (0.078, top + 0.02), (0.06, top + 0.04), (0.0, top + 0.035)], 12, hx, hy, "Barrel2", "RackHat", smooth=True)


def dresser(x_wall, cy, w=1.0, d=0.45, h=0.82):
    """A dresser at the left wall (front faces +X): body, top, three drawers with brass handles, legs."""
    x0, x1 = x_wall, x_wall + d
    for sy in (-1, 1):
        for xx in (x0 + 0.05, x1 - 0.05):
            box(xx - 0.025, xx + 0.025, cy + sy * (w / 2 - 0.05) - 0.025, cy + sy * (w / 2 - 0.05) + 0.025, FZ, FZ + 0.08, "WoodDark", "DresserLeg")
    box(x0, x1, cy - w / 2, cy + w / 2, FZ + 0.08, FZ + h - 0.03, "Wood", "DresserBody")
    box(x0, x1 + 0.03, cy - w / 2 - 0.03, cy + w / 2 + 0.03, FZ + h - 0.03, FZ + h, "WoodDark", "DresserTop")
    dz = (h - 0.16) / 3
    for k in range(3):
        z0 = FZ + 0.1 + k * dz
        box(x1, x1 + 0.015, cy - w / 2 + 0.04, cy + w / 2 - 0.04, z0 + 0.012, z0 + dz - 0.012, "Barrel" if k % 2 else "Barrel2", "Drawer")
        for sy in (-1, 1):
            ellipsoid(x1 + 0.03, cy + sy * 0.22, z0 + dz / 2, 0.018, 0.018, 0.018, "Brass", "Knob", 8, 5)
    # on the dresser: a candle in a holder and a small brush
    lathe([(0.0, FZ + h), (0.05, FZ + h), (0.05, FZ + h + 0.012), (0.015, FZ + h + 0.02), (0.015, FZ + h + 0.05), (0.0, FZ + h + 0.05)],
          10, x0 + 0.22, cy + 0.33, "Brass", "Candlestick", smooth=True)
    lathe([(0.0, FZ + h + 0.05), (0.018, FZ + h + 0.05), (0.018, FZ + h + 0.15), (0.0, FZ + h + 0.15)], 10, x0 + 0.22, cy + 0.33, "RingWhite", "Candle")
    box(x0 + 0.15, x0 + 0.3, cy - 0.35, cy - 0.28, FZ + h, FZ + h + 0.025, "WoodDark", "Brush")


def wall_mirror(x_wall, cy, cz, r=0.32):
    """A round mirror on the left wall (faces +X): a brass frame and mirror glass."""
    from mathutils import Matrix, Vector
    parts = []
    lathe([(r + 0.01, 0.0), (r + 0.06, 0.0), (r + 0.065, 0.035), (r + 0.01, 0.04)], 32, 0, 0, "Brass", "MirrorFrame", parts, smooth=True, loop=True)
    lathe([(0.0, 0.0), (r + 0.015, 0.0), (r + 0.015, 0.022), (0.0, 0.022)], 32, 0, 0, "Mirror", "MirrorGlass", parts, smooth=False)
    rot = Matrix.Rotation(math.pi / 2, 4, 'Y')  # Z axis → +X
    for ob in parts:
        for v in ob.data.vertices:
            v.co = (rot @ Vector((v.co.x, v.co.y, v.co.z))) + Vector((x_wall, cy, cz))
        PARTS.append(ob)


def ship_wheel(x, y, z, facing_y=1):
    R = 0.32
    seg = 16
    bm = bmesh.new()
    rs, r0 = 6, 0.025
    verts = []
    for i in range(seg):
        a = 2 * math.pi * i / seg
        verts.append([bm.verts.new((x + (R + r0 * math.cos(b)) * math.cos(a), y + facing_y * (0.06 + r0 * math.sin(b)), z + (R + r0 * math.cos(b)) * math.sin(a)))
                      for b in [2 * math.pi * j / rs for j in range(rs)]])
    for i in range(seg):
        for j in range(rs):
            bm.faces.new((verts[i][j], verts[(i + 1) % seg][j], verts[(i + 1) % seg][(j + 1) % rs], verts[i][(j + 1) % rs]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    add(bm, "Wood", "WheelRim")
    for k in range(8):
        a = k * math.pi / 4
        rod((x, y + facing_y * 0.06, z), (x + (R + 0.12) * math.cos(a), y + facing_y * 0.06, z + (R + 0.12) * math.sin(a)), 0.018, "Wood", "Spoke", 6)
        ellipsoid(x + (R + 0.13) * math.cos(a), y + facing_y * 0.06, z + (R + 0.13) * math.sin(a), 0.025, 0.025, 0.025, "WoodDark", "Knob", 6, 4)
    ellipsoid(x, y + facing_y * 0.06, z, 0.07, 0.05, 0.07, "Brass", "Hub", 8, 5)


def fishing_net(x0, x1, z0, z1, y):
    for k in range(9):
        t = k / 8
        rod((x0 + (x1 - x0) * t, y, z1), (x0 + (x1 - x0) * t + 0.15 * math.sin(t * 6), y, z0 + 0.1 * math.sin(t * 9)), 0.006, "Rope", "Net", 4)
    for k in range(6):
        t = k / 5
        z = z0 + (z1 - z0) * t
        rod((x0, y, z), (x1, y, z - 0.05 * math.sin(t * 3)), 0.006, "Rope", "Net", 4)
    for k, xx in enumerate([x0 + 0.2, x0 + 0.55, x1 - 0.3]):
        ellipsoid(xx, y + 0.03, z0 + 0.25 + 0.1 * k, 0.05, 0.05, 0.05, "RingRed" if k % 2 == 0 else "RingWhite", "Float", 8, 6)


BALL_HEX = ["F2C230", "2F5FBF", "D8402F", "6E3FA0", "F07A2A", "2F8A55", "8A2E35", "26232B", "F5F1E6"]


def ball_shelves(x0, x1, y_wall):
    """Shelves on the wall (front wall, y_wall = +FY) with pool balls and a couple of cups."""
    for k in range(len(BALL_HEX)):
        M.setdefault("Deco%d" % k, mat("Deco%d" % k, BALL_HEX[k], 0.25))
    for row, z in enumerate((FZ + 1.05, FZ + 1.5, FZ + 1.95)):
        box(x0, x1, y_wall - 0.24, y_wall - 0.02, z - 0.035, z, "Wood", "BallShelf")
        box(x0, x1, y_wall - 0.25, y_wall - 0.23, z, z + 0.03, "WoodDark", "ShelfLip")
        for bx in (x0 + 0.12, x1 - 0.12):
            bm = bmesh.new()
            pts = [(bx, y_wall - 0.02, z - 0.035), (bx, y_wall - 0.2, z - 0.035), (bx, y_wall - 0.02, z - 0.2)]
            vs = [bm.verts.new(p) for p in pts] + [bm.verts.new((p[0] + 0.03, p[1], p[2])) for p in pts]
            for f in ((0, 1, 2), (5, 4, 3), (0, 3, 4, 1), (1, 4, 5, 2), (2, 5, 3, 0)):
                bm.faces.new([vs[i] for i in f])
            bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
            add(bm, "WoodDark", "Bracket")
        n = 8
        for i in range(n):
            t = (i + 0.5) / n
            bx = x0 + 0.15 + (x1 - x0 - 0.3) * t
            if row == 1 and i in (3, 4):
                continue
            ci = (i * 3 + row * 2) % len(BALL_HEX)
            ellipsoid(bx, y_wall - 0.13, z + 0.06, 0.06, 0.06, 0.06, "Deco%d" % ci, "ShelfBall", 16, 10, smooth=True)
    # a trophy cup on the middle shelf
    cx = (x0 + x1) / 2
    z = FZ + 1.5
    lathe([(0.0, z), (0.07, z), (0.06, z + 0.02), (0.025, z + 0.04), (0.02, z + 0.12), (0.075, z + 0.2), (0.08, z + 0.26), (0.0, z + 0.24)],
          12, cx, y_wall - 0.13, "Brass", "Trophy", smooth=True)


def painting(x_wall, yc, zc, w, h):
    """A painting on the left wall (x = −FX), facing into the room (+X). Canvas UVs 0..1 for the Painting texture."""
    t, d = 0.08, 0.05
    xa, xb = x_wall, x_wall + d
    box(xa, xb, yc - w / 2 - t, yc + w / 2 + t, zc - h / 2 - t, zc - h / 2, "WallTrim", "PaintFrame")
    box(xa, xb, yc - w / 2 - t, yc + w / 2 + t, zc + h / 2, zc + h / 2 + t, "WallTrim", "PaintFrame")
    box(xa, xb, yc - w / 2 - t, yc - w / 2, zc - h / 2, zc + h / 2, "WallTrim", "PaintFrame")
    box(xa, xb, yc + w / 2, yc + w / 2 + t, zc - h / 2, zc + h / 2, "WallTrim", "PaintFrame")
    box(xa + d, xa + d + 0.012, yc - w / 2 - t * 0.35, yc + w / 2 + t * 0.35, zc - h / 2 - t * 0.35, zc - h / 2 - t * 0.2, "Brass", "PaintInlay")
    box(xa + d, xa + d + 0.012, yc - w / 2 - t * 0.35, yc + w / 2 + t * 0.35, zc + h / 2 + t * 0.2, zc + h / 2 + t * 0.35, "Brass", "PaintInlay")
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    xc = xa + 0.03
    # looking from +X: right — +Y, up — +Z
    corners = [((xc, yc - w / 2, zc - h / 2), (0, 0)), ((xc, yc + w / 2, zc - h / 2), (1, 0)),
               ((xc, yc + w / 2, zc + h / 2), (1, 1)), ((xc, yc - w / 2, zc + h / 2), (0, 1))]
    vs = [bm.verts.new(p) for p, _ in corners]
    f = bm.faces.new(vs)
    for loop, (_, u) in zip(f.loops, corners):
        loop[uv].uv = u
    f.normal_update()
    if f.normal.x < 0:
        f.normal_flip()
    M.setdefault("Painting", mat("Painting", "FFFFFF", 0.9))
    add(bm, "Painting", "Canvas")
    # a small lamp lighting the painting from above
    rod((x_wall + 0.02, yc, zc + h / 2 + 0.2), (x_wall + 0.2, yc, zc + h / 2 + 0.2), 0.012, "Metal", "PicLampArm", 5)
    lathe([(0.0, zc + h / 2 + 0.16), (0.12, zc + h / 2 + 0.16), (0.08, zc + h / 2 + 0.22), (0.0, zc + h / 2 + 0.22)], 10, x_wall + 0.22, yc, "Brass", "PicLamp")
    lathe([(0.0, zc + h / 2 + 0.155), (0.1, zc + h / 2 + 0.155), (0.1, zc + h / 2 + 0.16), (0.0, zc + h / 2 + 0.16)], 10, x_wall + 0.22, yc, "LampGlow", "PicLampGlow")


def paddles_x(x, y, z, s=1.2):
    """Two crossed oars on the right wall (x = +FX), facing into the room (−X); each blade lies along its shaft. s scales them."""
    from mathutils import Matrix, Vector
    for k, a in enumerate((-0.5, 0.5)):
        dy, dz = math.sin(a), math.cos(a)
        xx = x - 0.03 * s * k  # one oar over the other, not through it
        rod((xx, y - dy * 0.55 * s, z - dz * 0.55 * s), (xx, y + dy * 0.6 * s, z + dz * 0.6 * s), 0.018 * s, "Wood", "Paddle", 6)
        rod((xx, y + dy * 0.6 * s, z + dz * 0.6 * s), (xx, y + dy * 0.68 * s, z + dz * 0.68 * s), 0.026 * s, "WoodDark", "PaddleGrip", 6)
        cy, cz = y - dy * 0.75 * s, z - dz * 0.75 * s
        blade = ellipsoid(0.0, 0.0, 0.0, 0.014 * s, 0.085 * s, 0.24 * s, "Barrel", "Blade", 10, 5)
        rot = Matrix.Rotation(-a, 3, 'X')  # the blade's long axis (Z) turned to the shaft direction (0, sin a, cos a)
        for v in blade.data.vertices:
            v.co = rot @ v.co + Vector((xx, cy, cz))


def wall_dice(cx, y_wall, z_nail, size=0.21):
    """A pair of big dice (each about a head) on cords from one nail, on the front wall (y = +FY), facing −Y.
    Rounded edges, pips on every side (opposite sides add up to 7)."""
    from mathutils import Matrix, Vector
    nail = Vector((cx, y_wall - 0.012, z_nail))
    h, g = size / 2, size * 0.26
    layouts = {1: [(0, 0)], 2: [(-g, -g), (g, g)], 3: [(-g, -g), (0, 0), (g, g)],
               4: [(-g, -g), (-g, g), (g, -g), (g, g)], 5: [(-g, -g), (-g, g), (0, 0), (g, -g), (g, g)],
               6: [(-g, -g), (-g, 0), (-g, g), (g, -g), (g, 0), (g, g)]}
    dice = [(Vector((cx - 0.19, y_wall - 0.17, z_nail - 0.5)), Matrix.Rotation(math.radians(18), 3, 'Y') @ Matrix.Rotation(math.radians(-14), 3, 'Z'), 5, (1, 3)),
            (Vector((cx + 0.19, y_wall - 0.17, z_nail - 0.39)), Matrix.Rotation(math.radians(-24), 3, 'Y') @ Matrix.Rotation(math.radians(12), 3, 'Z'), 6, (2, 3))]
    for k, (c, rot, top, side) in enumerate(dice):
        n0 = len(PARTS)  # each die with its cord is a separate object: the game swings it from the nail (E shakes them)
        xf = Matrix.Translation(c) @ rot.to_4x4()
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=size)
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=size * 0.14, segments=3, affect='EDGES', profile=0.5)
        bm.normal_update()
        big = (size * 0.7) ** 2 * 0.8
        flat = [f.calc_area() > big for f in bm.faces]
        for v in bm.verts:
            v.co = xf @ v.co
        ob = add(bm, "DiceBody", "Die", smooth=True)
        for p, fl in zip(ob.data.polygons, flat):
            p.use_smooth = not fl  # the six sides flat, the rounded edges smooth
        for n, value in [((0, 0, 1), top), ((0, 0, -1), 7 - top), ((0, -1, 0), side[0]), ((0, 1, 0), 7 - side[0]),
                         ((1, 0, 0), side[1]), ((-1, 0, 0), 7 - side[1])]:
            n = Vector(n)
            u = Vector((1, 0, 0)) if abs(n.x) < 0.5 else Vector((0, 1, 0))
            v = n.cross(u)
            for a, b in layouts[value]:
                p = n * (h + 0.0012) + u * a + v * b
                bm = bmesh.new()
                bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=12, radius1=size * 0.085, radius2=size * 0.085, depth=0.002)
                pxf = xf @ Matrix.Translation(p) @ n.to_track_quat('Z', 'Y').to_matrix().to_4x4()
                for vv in bm.verts:
                    vv.co = pxf @ vv.co
                add(bm, "DicePip", "Pip")
        knot = c + rot @ Vector((0, 0, h - 0.004))
        rod(nail + Vector((0, -0.01, 0)), knot, 0.0045, "WoodDark", "DiceCord", 6)
        SEPARATE.append((f"WallDie_{k}", PARTS[n0:], nail + Vector((0, -0.01, 0))))  # origin at the nail
        del PARTS[n0:]
    rod(Vector((cx, y_wall + 0.01, z_nail)), Vector((cx, y_wall - 0.03, z_nail)), 0.006, "Brass", "DiceNail", 8)
    rod(Vector((cx, y_wall - 0.03, z_nail)), Vector((cx, y_wall - 0.036, z_nail)), 0.014, "Brass", "DiceNail", 10)


def cue_rack(cx, y):
    box(cx - 0.5, cx + 0.5, y, y + 0.08, FZ + 1.3, FZ + 1.4, "Wood", "CueRack")
    box(cx - 0.5, cx + 0.5, y, y + 0.1, FZ + 0.12, FZ + 0.2, "Wood", "CueRack")
    for k in range(5):
        x = cx - 0.36 + k * 0.18
        lathe([(0.016, FZ + 0.2), (0.012, FZ + 0.9), (0.008, FZ + 1.62), (0.0, FZ + 1.64)], 8, x, y + 0.05, "WoodDark", "RackCue")
        lathe([(0.0175, FZ + 0.5), (0.0175, FZ + 0.62)], 8, x, y + 0.05, ["RingRed", "Bottle3", "Beer", "Bottle", "RingRed"][k], "RackWrap")


# ----------------------------------------------------------------------------- roulette
def roulette(cx, cy):
    """Roulette table: a cabinet, cloth with betting fields (red / black / green), a bowl and a separate wheel."""
    top = FZ + 0.9
    box(cx - 0.75, cx + 0.75, cy - 0.45, cy + 0.45, FZ, FZ + 0.08, "WoodDark", "RouletteBase")
    box(cx - 0.7, cx + 0.7, cy - 0.4, cy + 0.4, FZ + 0.08, top - 0.06, "Wood", "RouletteCabinet")
    box(cx - 0.8, cx + 0.8, cy - 0.5, cy + 0.5, top - 0.06, top, "WoodDark", "RouletteTop")
    box(cx - 0.76, cx + 0.76, cy - 0.46, cy + 0.46, top, top + 0.008, "Felt", "RouletteFelt")
    # betting fields to the right of the wheel: RED, BLACK, GREEN (0)
    # centered between the bowl (edge cx + 0.07) and the red reset button (base edge cx + 0.5975; HubLayout.ResetButton)
    fx0, fx1 = cx + 0.094, cx + 0.574
    box(fx0, fx1, cy + 0.12, cy + 0.38, top + 0.008, top + 0.012, "RouletteRed", "BetRed")
    box(fx0, fx1, cy - 0.13, cy + 0.11, top + 0.008, top + 0.012, "RouletteBlack", "BetBlack")
    box(fx0, fx1, cy - 0.38, cy - 0.14, top + 0.008, top + 0.012, "RouletteGreen", "BetGreen")
    for yy in (cy + 0.115, cy - 0.135):
        box(fx0, fx1, yy - 0.004, yy + 0.004, top + 0.012, top + 0.014, "RingWhite", "BetLine")
    # stacks of chips
    for k, (dx, dy, col) in enumerate([(-0.7, 0.4, "RingRed"), (-0.64, 0.4, "RingWhite"), (-0.7, 0.34, "Bottle3")]):
        for h in range(3 + k):
            lathe([(0.0, top + 0.014 + h * 0.008), (0.022, top + 0.014 + h * 0.008), (0.022, top + 0.021 + h * 0.008), (0.0, top + 0.021 + h * 0.008)],
                  10, cx + dx, cy + dy, col, "Chip")
    # the wheel bowl (fixed)
    wx, wy = cx - 0.35, cy
    lathe([(0.0, top), (0.4, top), (0.42, top + 0.06), (0.4, top + 0.075), (0.36, top + 0.075), (0.34, top + 0.05), (0.3, top + 0.035), (0.0, top + 0.035)],
          32, wx, wy, "WoodDark", "RouletteBowl", smooth=True)
    lathe([(0.355, top + 0.074), (0.405, top + 0.074), (0.405, top + 0.078), (0.355, top + 0.078)], 32, wx, wy, "Brass", "BowlRim", loop=True)
    return wx, wy, top + 0.035


# European order of numbers on the wheel; the red numbers.
WHEEL_ORDER = [0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10, 5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26]
REDS = {1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36}


def roulette_wheel(wx, wy, z0):
    """The wheel is a separate object pivoted at the rotation axis (it can be spun in Unity)."""
    wheel_parts = []
    n = len(WHEEL_ORDER)
    # disc
    lathe([(0.0, 0.0), (0.3, 0.0), (0.3, 0.012), (0.27, 0.02), (0.0, 0.02)], 37, 0, 0, "WoodDark", "WheelDisc", wheel_parts, True)
    # sector pockets
    for i, num in enumerate(WHEEL_ORDER):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        col = "RouletteGreen" if num == 0 else ("RouletteRed" if num in REDS else "RouletteBlack")
        bm = bmesh.new()
        pts = []
        for r in (0.17, 0.26):
            for a in (a0, a1):
                pts.append((r * math.cos(a), r * math.sin(a)))
        vb = [bm.verts.new((x, y, 0.02)) for x, y in pts]
        vt = [bm.verts.new((x, y, 0.026)) for x, y in pts]
        order = [0, 1, 3, 2]
        bm.faces.new([vt[k] for k in order])
        bm.faces.new([vb[k] for k in reversed(order)])
        for a, b in zip(order, order[1:] + order[:1]):
            bm.faces.new((vb[a], vb[b], vt[b], vt[a]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        add(bm, col, f"Pocket_{num}", wheel_parts)
        # separators (brass)
        ca, sa = math.cos(a0), math.sin(a0)
        rod((0.17 * ca, 0.17 * sa, 0.026), (0.26 * ca, 0.26 * sa, 0.026), 0.003, "Brass", "Fret", 4, wheel_parts)
    # the central "turret" with handles
    lathe([(0.17, 0.02), (0.17, 0.03), (0.08, 0.05), (0.04, 0.09), (0.02, 0.13), (0.0, 0.14)], 16, 0, 0, "Brass", "Turret", wheel_parts, True)
    for k in range(4):
        a = k * math.pi / 2
        rod((0, 0, 0.1), (0.09 * math.cos(a), 0.09 * math.sin(a), 0.1), 0.006, "Brass", "TurretArm", 5, wheel_parts)
        ellipsoid(0.095 * math.cos(a), 0.095 * math.sin(a), 0.1, 0.012, 0.012, 0.012, "Brass", "TurretKnob", 6, 4, wheel_parts)
    for o in wheel_parts:
        o.select_set(True)
    for o in sc.objects:
        o.select_set(o in wheel_parts)
    bpy.context.view_layer.objects.active = wheel_parts[0]
    bpy.ops.object.join()
    wheel = bpy.context.view_layer.objects.active
    wheel.name = "RouletteWheel"
    wheel.data.name = "RouletteWheel"
    wheel.location = (wx, wy, z0)
    ball_parts = []
    ellipsoid(0, 0, 0, 0.011, 0.011, 0.011, "RingWhite", "RouletteBall", 12, 8, ball_parts, True)
    ball = ball_parts[0]
    ball.location = (wx + 0.215, wy, z0 + 0.037)
    return wheel, ball


# ----------------------------------------------------------------------------- assembly
floor()
WIN = [(-2.9, -1.3, 0.35, 1.5), (1.3, 2.9, 0.35, 1.5)]
wall_x(-FY, -1, WIN)
for w in WIN:
    window(*w)
DOOR = (-0.6, 0.6)
wall_x(FY, +1)
wall_y(-FX, -1)
wall_y(FX, +1)

# the door in the front wall
dz1 = FZ + 2.1
# the frame and the planks go 1 cm into the wall (they used to stand off it — the wall showed through the gaps);
# a board behind the planks, a little darker than them, fills the seams between them
box(DOOR[0] - 0.09, DOOR[1] + 0.09, FY - 0.045, FY + 0.01, dz1, dz1 + 0.09, "WallTrim", "DoorFrame")
for sx in (DOOR[0] - 0.09, DOOR[1]):
    box(sx, sx + 0.09, FY - 0.045, FY + 0.01, FZ, dz1, "WallTrim", "DoorFrame")
box(DOOR[0], DOOR[1], FY - 0.035, FY + 0.01, FZ, dz1 - 0.002, "WoodDark", "DoorBack")
xx, k = DOOR[0], 0
while xx < DOOR[1] - 0.01:
    xa = xx + (0.003 if k > 0 else 0.0)
    xb = min(xx + 0.2, DOOR[1]) - (0.003 if xx + 0.2 < DOOR[1] - 0.01 else 0.0)
    box(xa, xb, FY - 0.06, FY - 0.036, FZ + 0.01, dz1 - 0.004, "Wood" if k % 2 else "Barrel", "Door")
    xx += 0.2
    k += 1
for zz in (FZ + 0.4, FZ + 1.6):
    box(DOOR[0] + 0.02, DOOR[1] - 0.02, FY - 0.08, FY - 0.06, zz, zz + 0.12, "WoodDark", "DoorBrace")
rod((DOOR[1] - 0.12, FY - 0.1, FZ + 0.95), (DOOR[1] - 0.12, FY - 0.1, FZ + 1.1), 0.012, "Brass", "Handle", 6)

# the carpet under the pool table
box(-2.2, 2.2, -1.55, 1.55, FZ, FZ + 0.012, "RugTrim", "Rug")
box(-2.08, 2.08, -1.43, 1.43, FZ + 0.012, FZ + 0.016, "Rug", "Rug")
box(-1.9, 1.9, -1.25, 1.25, FZ + 0.016, FZ + 0.018, "Beer", "RugPattern")
box(-1.82, 1.82, -1.17, 1.17, FZ + 0.018, FZ + 0.02, "Rug", "Rug")

# back wall: windows, life buoy, ship's wheel, lamps, cue rack
life_ring(LIFE_RING_X, FZ + 1.75, -FY + 0.085)
ship_wheel(-4.05, -FY + 0.02, FZ + 1.6)
cue_rack(3.95, -FY + 0.0)
for lx in BACK_LANTERNS:
    wall_lamp(lx, -FY, FZ + 2.05, +1)
wall_lamp_x(FX, SIDE_LANTERN_Y, FZ + 2.05, -1)

# left side: dining corner, coat stand and mirror (customization happens at the mirror in the game)
dining_set(*DINING)
coat_rack(-4.65, -3.65)
wall_mirror(-FX + 0.01, -2.44, FZ + 1.55)
dresser(-FX + 0.02, -2.44)
painting(-FX, 0.0, FZ + 1.65, 2.0, 1.25)

# barrels and crates — by the life buoy on the back wall
barrel(0.75, -FY + 0.48)
barrel(1.35, -FY + 0.4, 0.75, 0.27)
barrel(0.95, -FY + 1.1, 0.7, 0.25)
crate(-0.85, -FY + 0.55)
crate(-0.85, -FY + 0.55, 0.42, 0.36, FZ + 0.5)

# right side: bar and roulette
bar(FX - 1.55, *BAR_Y)  # counter x FX − 1.55 … FX − 1.05, a 0.7 m walkway to the shelves on the wall
wx, wy, wz = roulette(*ROULETTE)
crate(FX - 0.6, 1.2)
barrel(FX - 0.65, 2.1, 0.8, 0.28)
# oars on the right wall above the crate and the barrel
paddles_x(FX - 0.06, 2.15, FZ + 1.75)

# front wall: shelves with balls; the dice right behind the roulette
ball_shelves(-3.45, -1.25, FY)
wall_dice(ROULETTE[0], FY, FZ + 2.1)

# corners and the ceiling with lamps
corner_posts()
ceiling()
pool_lamp(0.0, 0.0, POOL_LAMP_Z)
for px, py, pz in PENDANTS:
    pendant(px, py, pz)
SEPARATE.append(("RoomCeiling", CEILING_PARTS))
SEPARATE.append(("PoolLamp", POOL_LAMP_PARTS))

# light fixture housings (pendant lamps, lanterns, the painting lamp) — as a separate object:
# in Unity they cast no shadows, otherwise the light inside a lamp casts extra shadows from its own housing
LAMP_NAMES = {"Cord", "Socket", "Shade", "Bulb", "LampPlate", "LampArm", "LanternBase", "LanternGlass", "Cage", "LanternRoof",
              "PicLampArm", "PicLamp", "PicLampGlow"}
LAMP_PARTS = [o for o in PARTS if o.name.split(".")[0] in LAMP_NAMES]
for o in LAMP_PARTS:
    PARTS.remove(o)
SEPARATE.append(("RoomLamps", LAMP_PARTS))

# flat shading on all the furnishings (except details already smoothed)
room_parts = list(PARTS)
for o in sc.objects:
    o.select_set(o in room_parts)
bpy.context.view_layer.objects.active = room_parts[0]
bpy.ops.object.join()
room = bpy.context.view_layer.objects.active
room.name = "Room"
room.data.name = "Room"

wheel, rball = roulette_wheel(wx, wy, wz)

separate = []
for entry in SEPARATE:
    name, parts = entry[0], entry[1]
    for o in sc.objects:
        o.select_set(o in parts)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    ob.data.name = name
    if len(entry) > 2:  # a pivot of its own (the dice hang from the nail)
        sc.cursor.location = entry[2]
        bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
        sc.cursor.location = (0, 0, 0)
    else:
        bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS')
    separate.append(ob)

for o in [room, wheel, rball] + separate:
    if not any(m.type == 'TRIANGULATE' for m in o.modifiers):
        tri = o.modifiers.new("tri", 'TRIANGULATE')
        tri.quad_method = 'BEAUTY'
        tri.ngon_method = 'BEAUTY'
for o in sc.objects:
    o.select_set(o.name in ("Room", "RouletteWheel", "RouletteBall", "RoomCeiling", "PoolLamp", "RoomLamps") or o.name.startswith(("DiningCrab_", "DiningMug_", "BarMug_", "BarBottle_", "ShelfBottle_", "WallDie_")))
bpy.context.view_layer.objects.active = room
bpy.ops.export_scene.fbx(filepath=EXPORT, use_selection=True, apply_scale_options='FBX_SCALE_ALL',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, object_types={'MESH'},
                         mesh_smooth_type='FACE', add_leaf_bones=False, path_mode='STRIP', use_mesh_modifiers=True)
print("Room exported:", len(room.data.vertices), "verts")
