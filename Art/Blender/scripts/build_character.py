"""
Pocket Hex — a character (low-poly, in the style of the wall painting) for the hub room.

Run in Blender (Scripting → Run Script) or via MCP:
    exec(open("/Users/vidadi/Pool/Art/Blender/scripts/build_character.py").read())

Creates the PH_Character scene and exports Assets/Models/Character.fbx.
Floor — Z = 0, the face looks toward −Y (forward, +Z in Unity). Height ≈ 1.78 m.
Each part is a separate object pivoted at its joint (Unity moves the parts in code, without a skeleton):
  • Body (torso, neck), LegL / LegR (pivot — hip joint), ArmL / ArmR (pivot — shoulder);
  • Head (head, face; pivot — neck) and everything on the head: Hair, Brows_1..3, Mustache_1..5,
    Hat_Beanie, Hat_Cap, Hat_Fedora, Hat_TopHat, Hat_Crown, Hat_Pirate, Hat_Cowboy, Hat_Viking, Hat_Wizard,
    Hat_Beret (pivot — the same neck point).
Materials CH_Skin, CH_Shirt, CH_Hair are recolored in Unity (customization); the shirt has UVs for patterns.
"""
import bpy, bmesh, math
from mathutils import Vector, Matrix

EXPORT = "/Users/vidadi/Pool/Assets/Models/Character.fbx"


def srgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(((x + 0.055) / 1.055) ** 2.4 if x > 0.04045 else x / 12.92 for x in c)


def mat(name, hexc, rough=0.8, metal=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*srgb(hexc), 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*srgb(hexc), 1)
    return m


M = {
    "CH_Skin": mat("CH_Skin", "F2C29B"), "CH_Shirt": mat("CH_Shirt", "E8743A"), "CH_Pants": mat("CH_Pants", "3B4A6B"),
    "CH_Boot": mat("CH_Boot", "3A2A22"), "CH_Belt": mat("CH_Belt", "2A2026"), "CH_Hair": mat("CH_Hair", "4A3326"),
    "CH_EyeWhite": mat("CH_EyeWhite", "F7F4EE"), "CH_Pupil": mat("CH_Pupil", "1E1B22"), "CH_Mouth": mat("CH_Mouth", "5A2A2A"),
    "CH_Beanie": mat("CH_Beanie", "2F5E6E"), "CH_Pom": mat("CH_Pom", "F4EFE4"), "CH_Cap": mat("CH_Cap", "D8402F"),
    "CH_Fedora": mat("CH_Fedora", "6B5440"), "CH_HatBand": mat("CH_HatBand", "2A2026"), "CH_TopHat": mat("CH_TopHat", "26232B"),
    "CH_Gold": mat("CH_Gold", "E8B830", 0.3, 1.0), "CH_Gem": mat("CH_Gem", "D8402F", 0.2), "CH_Pirate": mat("CH_Pirate", "2B2630"),
    "CH_Bone": mat("CH_Bone", "F2ECDD", 0.6), "CH_Feather": mat("CH_Feather", "C9352B"), "CH_Cowboy": mat("CH_Cowboy", "B07A45"),
    "CH_Leather": mat("CH_Leather", "5A3A26", 0.6), "CH_Steel": mat("CH_Steel", "B8BEC8", 0.3, 1.0), "CH_Horn": mat("CH_Horn", "EFE6CF", 0.6),
    "CH_Wizard": mat("CH_Wizard", "3B3A8C"), "CH_Beret": mat("CH_Beret", "B8322C"),
}

sc = bpy.data.scenes.get("PH_Character") or bpy.data.scenes.new("PH_Character")
bpy.context.window.scene = sc
for o in list(sc.objects):
    bpy.data.objects.remove(o, do_unlink=True)

PARTS = []


def add(bm, material, name="part", smooth=True):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    sc.collection.objects.link(ob)
    me.materials.append(M[material])
    for p in me.polygons:
        p.use_smooth = smooth
    PARTS.append(ob)
    return ob


def ell(c, r, material, u=12, v=8, smooth=True, rot=None):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    for vt in bm.verts:
        p = Vector((vt.co.x * r[0], vt.co.y * r[1], vt.co.z * r[2]))
        if rot is not None:
            p = rot @ p
        vt.co = Vector(c) + p
    return add(bm, material, "ell", smooth)


def rod(p0, p1, r, material, seg=8, r1=None, smooth=True):
    a, b = Vector(p0), Vector(p1)
    d = b - a
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r, radius2=r if r1 is None else r1, depth=d.length)
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    for vt in bm.verts:
        vt.co = q @ vt.co + (a + b) / 2
    return add(bm, material, "rod", smooth)


def chain(points, r, material, seg=6):
    """A curved "thread" of short cylinders with balls at the joints (brows, mustaches)."""
    for a, b in zip(points, points[1:]):
        rod(a, b, r, material, seg)
    for p in points:
        ell(p, (r, r, r), material, 6, 4)


def lathe(profile, cx, cy, material, seg=14, smooth=True):
    bm = bmesh.new()
    rings = [[bm.verts.new((cx + r * math.cos(2 * math.pi * i / seg), cy + r * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)] if r > 0
             else [bm.verts.new((cx, cy, z))] for r, z in profile]
    for a, b in zip(rings, rings[1:]):
        if len(a) == 1:
            for i in range(seg):
                bm.faces.new((a[0], b[(i + 1) % seg], b[i]))
        elif len(b) == 1:
            for i in range(seg):
                bm.faces.new((a[i], a[(i + 1) % seg], b[0]))
        else:
            for i in range(seg):
                bm.faces.new((a[i], a[(i + 1) % seg], b[(i + 1) % seg], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return add(bm, material, "lathe", smooth)


def tube(path, radii, material, seg=12, smooth=True):
    """A curved tube along path points with a radius at each point (0 — a sharp tip): horns, the hat cone, a feather."""
    pts = [Vector(p) for p in path]
    n = len(pts)
    tans = []
    for i in range(n):
        a, b = pts[max(0, i - 1)], pts[min(n - 1, i + 1)]
        tans.append((b - a).normalized())
    normal = tans[0].orthogonal().normalized()
    bm = bmesh.new()
    rings = []
    for i in range(n):
        if i > 0:
            normal = tans[i - 1].rotation_difference(tans[i]) @ normal
        bin_ = tans[i].cross(normal).normalized()
        if radii[i] <= 1e-5:
            rings.append([bm.verts.new(pts[i])])
        else:
            rings.append([bm.verts.new(pts[i] + radii[i] * (math.cos(2 * math.pi * k / seg) * normal + math.sin(2 * math.pi * k / seg) * bin_))
                          for k in range(seg)])
    for a, b in zip(rings, rings[1:]):
        if len(a) == 1:
            for k in range(seg):
                bm.faces.new((a[0], b[(k + 1) % seg], b[k]))
        elif len(b) == 1:
            for k in range(seg):
                bm.faces.new((a[k], a[(k + 1) % seg], b[0]))
        else:
            for k in range(seg):
                bm.faces.new((a[k], a[(k + 1) % seg], b[(k + 1) % seg], b[k]))
    if len(rings[0]) > 1:
        bm.faces.new(list(reversed(rings[0])))
    if len(rings[-1]) > 1:
        bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return add(bm, material, "tube", smooth)


def brim(z0, r_in, r_out, lift, thick, material, cy=0.005, nt=64, nr=6):
    """Hat brim: a ring from r_in to r_out(θ), height z0 + lift(θ, t) (t = 0 at the crown, 1 at the edge), thickness thick.
    θ — the angle around the head (front of the face — −90°)."""
    bm = bmesh.new()
    top, bot = [], []
    for i in range(nt):
        th = 2 * math.pi * i / nt
        rt, rb = [], []
        for j in range(nr + 1):
            t = j / nr
            r = r_in + (r_out(th) - r_in) * t
            x, y = r * math.cos(th), cy + r * math.sin(th)
            z = z0 + lift(th, t)
            rt.append(bm.verts.new((x, y, z)))
            rb.append(bm.verts.new((x, y, z - thick)))
        top.append(rt)
        bot.append(rb)
    for i in range(nt):
        i2 = (i + 1) % nt
        for j in range(nr):
            bm.faces.new((top[i][j], top[i2][j], top[i2][j + 1], top[i][j + 1]))
            bm.faces.new((bot[i][j + 1], bot[i2][j + 1], bot[i2][j], bot[i][j]))
        bm.faces.new((top[i][nr], top[i2][nr], bot[i2][nr], bot[i][nr]))
        bm.faces.new((bot[i][0], bot[i2][0], top[i2][0], top[i][0]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return add(bm, material, "brim", True)


def brim_edge(z0, r_out, lift, thick, cy=0.005, n=72):
    """Points along the brim edge (mid-thickness) — for the trim."""
    pts = []
    for i in range(n + 1):
        th = 2 * math.pi * i / n
        r = r_out(th)
        pts.append((r * math.cos(th), cy + r * math.sin(th), z0 + lift(th, 1.0) - thick / 2))
    return pts


def star(c, normal, r, thick, material):
    """A five-pointed star plate facing normal."""
    nrm = Vector(normal).normalized()
    u = nrm.cross(Vector((0, 0, 1)))
    if u.length < 1e-4:
        u = Vector((1, 0, 0))
    u.normalize()
    v = nrm.cross(u).normalized()
    bm = bmesh.new()
    front, back = [], []
    for k in range(10):
        a = math.pi / 2 + 2 * math.pi * k / 10
        rr = r if k % 2 == 0 else r * 0.45
        p = Vector(c) + rr * (math.cos(a) * u + math.sin(a) * v)
        front.append(bm.verts.new(p + nrm * thick))
        back.append(bm.verts.new(p))
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    for k in range(10):
        k2 = (k + 1) % 10
        bm.faces.new((front[k], back[k], back[k2], front[k2]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return add(bm, material, "star", False)


def group(name, pivot):
    """Join all parts created since the last call into one object pivoted at pivot."""
    parts = list(PARTS)
    PARTS.clear()
    for o in sc.objects:
        o.select_set(o in parts)
    bpy.context.view_layer.objects.active = parts[0]
    if len(parts) > 1:
        bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    ob.data.name = name
    # object pivot — at the joint
    off = Vector(pivot)
    for v in ob.data.vertices:
        v.co -= off
    ob.location = off
    return ob


def shirt_uv(ob, z0=0.78, z1=1.46):
    """UVs for shirt patterns: U — the angle around the body axis (front, −Y — 0.75), V — height."""
    me = ob.data
    if not me.uv_layers:
        me.uv_layers.new(name="UV")
    uv = me.uv_layers.active.data
    shirt_index = [i for i, m in enumerate(me.materials) if m.name == "CH_Shirt"]
    for poly in me.polygons:
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co + ob.location
            if poly.material_index in shirt_index:
                u = (math.atan2(co.y, co.x) / (2 * math.pi)) % 1.0
                v = (co.z - z0) / (z1 - z0)
            else:
                u, v = 0.5, 0.5
            uv[li].uv = (u, v)


# ----------------------------------------------------------------------------- body

# legs: trouser leg + boot (pivot — hip joint)
for s, nm in ((1, "LegL"), (-1, "LegR")):
    hip = (s * 0.095, 0.0, 0.86)
    rod((hip[0], 0.0, 0.86), (hip[0], 0.0, 0.1), 0.082, "CH_Pants", 10, 0.074)
    ell((hip[0], -0.04, 0.06), (0.082, 0.13, 0.065), "CH_Boot", 12, 6)
    group(nm, hip)

# torso: shirt, belt, neck
lathe([(0.0, 0.78), (0.175, 0.78), (0.198, 0.98), (0.19, 1.3), (0.145, 1.42), (0.0, 1.45)], 0, 0, "CH_Shirt", 16)
lathe([(0.178, 0.84), (0.19, 0.84), (0.192, 0.9), (0.18, 0.9)], 0, 0, "CH_Belt", 16)
rod((0, 0, 1.38), (0, 0, 1.52), 0.06, "CH_Skin", 10)
body = group("Body", (0.0, 0.0, 0.86))
shirt_uv(body)

# arms: sleeve + hand (pivot — shoulder)
for s, nm in ((1, "ArmL"), (-1, "ArmR")):
    sh = (s * 0.195, 0.0, 1.36)
    rod(sh, (s * 0.26, -0.02, 0.92), 0.055, "CH_Shirt", 10, 0.046)
    ell((s * 0.265, -0.025, 0.87), (0.05, 0.05, 0.053), "CH_Skin", 10, 6)
    arm = group(nm, sh)
    shirt_uv(arm)

# ----------------------------------------------------------------------------- head

NECK = (0.0, 0.0, 1.47)
HZ = 1.65   # head center
FY = -0.135  # face plane (front of the head)

ell((0, 0, HZ), (0.15, 0.14, 0.17), "CH_Skin", 16, 12)
ell((0, FY + 0.005, HZ - 0.035), (0.035, 0.035, 0.04), "CH_Skin", 10, 8)         # nose
for s in (-1, 1):
    ell((s * 0.148, 0.0, HZ), (0.022, 0.035, 0.045), "CH_Skin", 8, 6)             # ears
    ell((s * 0.053, FY + 0.018, HZ + 0.02), (0.032, 0.016, 0.038), "CH_EyeWhite", 10, 6)
    ell((s * 0.05, FY + 0.005, HZ + 0.015), (0.014, 0.007, 0.017), "CH_Pupil", 8, 4)
chain([(-0.05, FY + 0.035, HZ - 0.11), (0.0, FY + 0.024, HZ - 0.12), (0.05, FY + 0.035, HZ - 0.11)], 0.008, "CH_Mouth")
group("Head", NECK)

# default hair (when there is no hat)
ell((0, 0.012, HZ + 0.085), (0.153, 0.143, 0.1), "CH_Hair", 14, 8)
ell((0, 0.06, HZ + 0.0), (0.15, 0.09, 0.12), "CH_Hair", 12, 8)
group("Hair", NECK)

# brows: three shapes
BZ = HZ + 0.072
for s in (-1, 1):  # 1 — arched
    chain([(s * 0.025, FY + 0.03, BZ - 0.005), (s * 0.055, FY + 0.022, BZ + 0.012), (s * 0.085, FY + 0.035, BZ - 0.004)], 0.009, "CH_Hair")
group("Brows_1", NECK)
for s in (-1, 1):  # 2 — bushy
    ell((s * 0.055, FY + 0.025, BZ + 0.002), (0.042, 0.016, 0.018), "CH_Hair", 10, 6)
group("Brows_2", NECK)
for s in (-1, 1):  # 3 — angry (tilted toward the nose bridge)
    chain([(s * 0.022, FY + 0.028, BZ - 0.016), (s * 0.085, FY + 0.032, BZ + 0.014)], 0.011, "CH_Hair")
group("Brows_3", NECK)

# mustaches
MZ, MY = HZ - 0.072, FY + 0.002
ell((0, MY, MZ), (0.075, 0.022, 0.022), "CH_Hair", 12, 6)                          # 1 — classic
group("Mustache_1", NECK)
chain([(-0.055, MY + 0.004, MZ + 0.002), (0.0, MY - 0.002, MZ + 0.006), (0.055, MY + 0.004, MZ + 0.002)], 0.007, "CH_Hair")  # 2 — thin
group("Mustache_2", NECK)
ell((0, MY, MZ - 0.012), (0.1, 0.03, 0.038), "CH_Hair", 12, 8)                    # 3 — walrus
for s in (-1, 1):
    ell((s * 0.07, MY + 0.008, MZ - 0.04), (0.035, 0.022, 0.03), "CH_Hair", 8, 6)
group("Mustache_3", NECK)
ell((0, MY, MZ), (0.05, 0.02, 0.02), "CH_Hair", 10, 6)                           # 4 — "handlebar" with curls (paid)
for s in (-1, 1):
    pts = [(s * 0.04, MY, MZ), (s * 0.09, MY + 0.005, MZ - 0.005), (s * 0.125, MY + 0.012, MZ + 0.015),
           (s * 0.13, MY + 0.015, MZ + 0.045), (s * 0.11, MY + 0.015, MZ + 0.05), (s * 0.105, MY + 0.013, MZ + 0.033)]
    chain(pts, 0.011, "CH_Hair")
group("Mustache_4", NECK)
ell((0, MY, MZ), (0.06, 0.02, 0.018), "CH_Hair", 10, 6)                          # 5 — "Fu Manchu" down to the chin (paid)
for s in (-1, 1):
    chain([(s * 0.05, MY, MZ - 0.005), (s * 0.06, MY + 0.005, MZ - 0.06), (s * 0.058, MY + 0.01, MZ - 0.12), (s * 0.05, MY + 0.015, MZ - 0.17)],
          0.009, "CH_Hair")
group("Mustache_5", NECK)

# ----------------------------------------------------------------------------- hats

TOPZ = HZ + 0.15
# beanie with a pompom and a cuff
ell((0, 0.008, TOPZ - 0.005), (0.158, 0.15, 0.115), "CH_Beanie", 14, 8)
lathe([(0.156, TOPZ - 0.052), (0.166, TOPZ - 0.052), (0.166, TOPZ - 0.005), (0.156, TOPZ - 0.005)], 0, 0.008, "CH_Beanie", 16)
ell((0, 0.008, TOPZ + 0.115), (0.045, 0.045, 0.045), "CH_Pom", 10, 6)
group("Hat_Beanie", NECK)

# cap: dome and a visor pointing forward
ell((0, 0.01, TOPZ - 0.015), (0.158, 0.15, 0.095), "CH_Cap", 14, 8)
ell((0, -0.17, TOPZ - 0.04), (0.11, 0.09, 0.013), "CH_Cap", 12, 4)
ell((0, 0.01, TOPZ + 0.08), (0.018, 0.018, 0.012), "CH_Cap", 6, 4)
group("Hat_Cap", NECK)

# fedora: brim, crown, band
lathe([(0.0, TOPZ - 0.04), (0.24, TOPZ - 0.045), (0.25, TOPZ - 0.035), (0.0, TOPZ - 0.03)], 0, 0.005, "CH_Fedora", 18)
lathe([(0.15, TOPZ - 0.04), (0.145, TOPZ + 0.08), (0.12, TOPZ + 0.11), (0.0, TOPZ + 0.095)], 0, 0.005, "CH_Fedora", 16)
lathe([(0.152, TOPZ - 0.03), (0.155, TOPZ - 0.03), (0.152, TOPZ + 0.01), (0.149, TOPZ + 0.01)], 0, 0.005, "CH_HatBand", 16)
group("Hat_Fedora", NECK)

# top hat (paid)
lathe([(0.0, TOPZ - 0.04), (0.23, TOPZ - 0.045), (0.235, TOPZ - 0.032), (0.0, TOPZ - 0.028)], 0, 0.005, "CH_TopHat", 18)
lathe([(0.14, TOPZ - 0.035), (0.135, TOPZ + 0.2), (0.15, TOPZ + 0.23), (0.0, TOPZ + 0.232)], 0, 0.005, "CH_TopHat", 16)
lathe([(0.139, TOPZ - 0.025), (0.142, TOPZ - 0.025), (0.141, TOPZ + 0.02), (0.138, TOPZ + 0.02)], 0, 0.005, "CH_Gem", 16)
group("Hat_TopHat", NECK)

# crown (paid): a gold band with points and gems
lathe([(0.145, TOPZ - 0.04), (0.155, TOPZ - 0.04), (0.16, TOPZ + 0.03), (0.15, TOPZ + 0.03)], 0, 0.005, "CH_Gold", 16)
for k in range(6):
    a = 2 * math.pi * k / 6 + math.pi / 2
    cx, cy = 0.152 * math.cos(a), 0.005 + 0.152 * math.sin(a)
    rod((cx, cy, TOPZ + 0.02), (cx * 0.92, cy * 0.92 + 0.0004, TOPZ + 0.1), 0.026, "CH_Gold", 4, 0.004)
    ell((cx * 0.92, cy * 0.92, TOPZ + 0.105), (0.014, 0.014, 0.014), "CH_Gold", 6, 4)
    ell((cx * 1.04, cy * 1.04 - 0.0002, TOPZ - 0.005), (0.016, 0.01, 0.016), "CH_Gem", 6, 4)
group("Hat_Crown", NECK)

# pirate tricorne (paid): soft crown, brim turned up on three sides (corners — front and back-sideways),
# gold trim along the edge, a skull and bones in front, a red feather on the side
PZ = TOPZ - 0.03


def corner3(th, w=0.45):
    best = 0.0
    for k in range(3):
        c = -math.pi / 2 + 2 * math.pi * k / 3
        d = math.atan2(math.sin(th - c), math.cos(th - c))
        best = max(best, math.exp(-(d / w) ** 2))
    return best


def pirate_r(th):
    return 0.245 + 0.065 * corner3(th)


def pirate_lift(th, t):
    c = corner3(th)
    return 0.165 * (1 - c) ** 1.3 * t ** 1.5 + 0.02 * c * t


lathe([(0.163, PZ - 0.012), (0.161, PZ + 0.05), (0.15, PZ + 0.1), (0.115, PZ + 0.135), (0.06, PZ + 0.15), (0.0, PZ + 0.152)], 0, 0.005, "CH_Pirate", 20)
brim(PZ, 0.15, pirate_r, pirate_lift, 0.012, "CH_Pirate", nt=72, nr=7)
edge = brim_edge(PZ, pirate_r, pirate_lift, 0.012, n=72)
for p0, p1 in zip(edge, edge[1:]):
    rod(p0, p1, 0.0085, "CH_Gold", 6)
# skull and bones on the front of the crown
SY, SZ = -0.158, PZ + 0.075
for s in (-1, 1):
    rod((s * -0.048, SY + 0.004, SZ - 0.042), (s * 0.048, SY + 0.004, SZ + 0.036), 0.0065, "CH_Bone", 6)
    for e in (-1, 1):
        for q in (-1, 1):
            ell((e * s * -0.048 + q * 0.006 * e, SY + 0.004, SZ + (-0.042 if e == 1 else 0.036) + q * 0.004), (0.008, 0.007, 0.008), "CH_Bone", 6, 4)
ell((0, SY - 0.004, SZ + 0.006), (0.031, 0.014, 0.03), "CH_Bone", 12, 8)
ell((0, SY - 0.002, SZ - 0.022), (0.019, 0.011, 0.012), "CH_Bone", 10, 6)
for s in (-1, 1):
    ell((s * 0.012, SY - 0.017, SZ + 0.008), (0.009, 0.004, 0.01), "CH_Pupil", 8, 4)
ell((0, SY - 0.017, SZ - 0.008), (0.004, 0.003, 0.005), "CH_Pupil", 6, 4)
# feather
tube([(0.125, 0.07, PZ + 0.05), (0.145, 0.095, PZ + 0.1), (0.16, 0.13, PZ + 0.15), (0.165, 0.175, PZ + 0.195),
      (0.155, 0.22, PZ + 0.23), (0.135, 0.265, PZ + 0.25), (0.11, 0.3, PZ + 0.255)],
     [0.005, 0.014, 0.02, 0.021, 0.017, 0.01, 0.0], "CH_Feather", 12)
group("Hat_Pirate", NECK)

# cowboy hat (paid): crown with a dent, brim curled up at the sides, a leather band with a buckle
CZ = TOPZ - 0.035


def cowboy_r(th):
    return 0.275 + 0.03 * abs(math.sin(th))


def cowboy_lift(th, t):
    return 0.105 * abs(math.cos(th)) ** 2.5 * t ** 2.2 - 0.022 * abs(math.sin(th)) * t


lathe([(0.157, CZ - 0.012), (0.153, CZ + 0.07), (0.138, CZ + 0.13), (0.085, CZ + 0.152), (0.035, CZ + 0.128), (0.0, CZ + 0.122)], 0, 0.005, "CH_Cowboy", 20)
brim(CZ, 0.15, cowboy_r, cowboy_lift, 0.01, "CH_Cowboy", nt=72, nr=7)
lathe([(0.157, CZ - 0.002), (0.162, CZ - 0.002), (0.161, CZ + 0.03), (0.155, CZ + 0.03)], 0, 0.005, "CH_Leather", 20)
ell((0, -0.157, CZ + 0.014), (0.02, 0.007, 0.015), "CH_Gold", 8, 6)
edge = brim_edge(CZ, cowboy_r, cowboy_lift, 0.01, n=72)
for p0, p1 in zip(edge, edge[1:]):
    rod(p0, p1, 0.0055, "CH_Leather", 6)
group("Hat_Cowboy", NECK)

# viking helmet (paid): a steel dome, a leather band with rivets, a cross brace, a nose guard and horns
VZ = TOPZ - 0.07
lathe([(0.168, VZ), (0.168, VZ + 0.05), (0.156, VZ + 0.12), (0.122, VZ + 0.18), (0.066, VZ + 0.216), (0.0, VZ + 0.226)], 0, 0.005, "CH_Steel", 22)
lathe([(0.168, VZ - 0.006), (0.177, VZ - 0.006), (0.177, VZ + 0.036), (0.168, VZ + 0.036)], 0, 0.005, "CH_Leather", 22)
for k in range(16):
    a = 2 * math.pi * k / 16
    ell((0.178 * math.cos(a), 0.005 + 0.178 * math.sin(a), VZ + 0.015), (0.008, 0.008, 0.008), "CH_Gold", 6, 4)
for axis in (0, 1):
    arc = []
    for k in range(13):
        ph = math.radians(-78 + 156 * k / 12)
        r = 0.171 * math.sin(ph)
        z = VZ + 0.03 + 0.2 * math.cos(ph)
        arc.append((r, 0.005, z) if axis == 0 else (0.0, 0.005 + r, z))
    for p0, p1 in zip(arc, arc[1:]):
        rod(p0, p1, 0.011, "CH_Gold", 6)
tube([(0, -0.166, VZ + 0.03), (0, -0.171, VZ - 0.03), (0, -0.168, HZ + 0.005)], [0.014, 0.012, 0.009], "CH_Steel", 8)
for s in (-1, 1):
    tube([(s * 0.155, 0.0, VZ + 0.06), (s * 0.21, -0.005, VZ + 0.085), (s * 0.255, -0.02, VZ + 0.14), (s * 0.275, -0.04, VZ + 0.205),
          (s * 0.268, -0.06, VZ + 0.26)], [0.043, 0.036, 0.026, 0.014, 0.0], "CH_Horn", 14)
    tube([(s * 0.152, 0.0, VZ + 0.06), (s * 0.185, -0.002, VZ + 0.07)], [0.048, 0.046], "CH_Gold", 14)
group("Hat_Viking", NECK)

# wizard hat (paid): a wide wavy brim, a bent cone, a gold band and stars
WZ = TOPZ - 0.035
brim(WZ, 0.14, lambda th: 0.265, lambda th, t: -0.025 * t ** 1.5 + 0.014 * math.sin(5 * th) * t ** 2, 0.01, "CH_Wizard", nt=72, nr=6)
tube([(0, 0.005, WZ - 0.01), (0, 0.01, WZ + 0.12), (0, 0.03, WZ + 0.24), (0, 0.08, WZ + 0.33), (0, 0.15, WZ + 0.37), (0, 0.21, WZ + 0.355)],
     [0.158, 0.13, 0.095, 0.06, 0.03, 0.0], "CH_Wizard", 18)
lathe([(0.153, WZ - 0.004), (0.161, WZ - 0.004), (0.158, WZ + 0.035), (0.148, WZ + 0.035)], 0, 0.005, "CH_Gold", 20)
for h, rr, cy, ang, size in ((WZ + 0.075, 0.148, 0.007, -150, 0.026), (WZ + 0.13, 0.128, 0.011, -105, 0.03), (WZ + 0.22, 0.1, 0.027, -60, 0.022)):
    a = math.radians(ang)
    d = Vector((math.cos(a), math.sin(a), 0.18)).normalized()
    star((rr * math.cos(a) * 1.01, cy + rr * math.sin(a) * 1.01, h), d, size, 0.006, "CH_Gold")
group("Hat_Wizard", NECK)

# beret (paid): a soft flat piece in one part, tilted to the side, with a little stalk
beret = lathe([(0.152, TOPZ - 0.062), (0.158, TOPZ - 0.04), (0.185, TOPZ - 0.008), (0.198, TOPZ + 0.014), (0.175, TOPZ + 0.04),
               (0.105, TOPZ + 0.06), (0.0, TOPZ + 0.066)], 0, 0.005, "CH_Beret", 22)
tilt, pivot = Matrix.Rotation(math.radians(-12), 3, 'Y'), Vector((0, 0.005, TOPZ - 0.062))
for v in beret.data.vertices:
    v.co = tilt @ (v.co - pivot) + pivot
ell(tilt @ (Vector((0, 0.005, TOPZ + 0.08)) - pivot) + pivot, (0.011, 0.011, 0.02), "CH_Beret", 6, 4)
group("Hat_Beret", NECK)

# ----------------------------------------------------------------------------- export

names = ["Body", "LegL", "LegR", "ArmL", "ArmR", "Head", "Hair", "Brows_1", "Brows_2", "Brows_3",
         "Mustache_1", "Mustache_2", "Mustache_3", "Mustache_4", "Mustache_5",
         "Hat_Beanie", "Hat_Cap", "Hat_Fedora", "Hat_TopHat", "Hat_Crown", "Hat_Pirate",
         "Hat_Cowboy", "Hat_Viking", "Hat_Wizard", "Hat_Beret"]
for n in names:
    o = sc.objects[n]
    if not any(m.type == 'TRIANGULATE' for m in o.modifiers):
        o.modifiers.new("tri", 'TRIANGULATE')
for o in sc.objects:
    o.select_set(o.name in names)
bpy.context.view_layer.objects.active = sc.objects["Body"]
bpy.ops.export_scene.fbx(filepath=EXPORT, use_selection=True, apply_scale_options='FBX_SCALE_ALL',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, object_types={'MESH'},
                         mesh_smooth_type='FACE', add_leaf_bones=False, path_mode='STRIP', use_mesh_modifiers=True)
print("Character exported:", sum(len(sc.objects[n].data.polygons) for n in names), "faces")
