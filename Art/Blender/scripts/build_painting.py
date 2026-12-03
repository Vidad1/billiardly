"""
Pocket Hex — a painting for the wall: four friends raise beer mugs by the pool table.

Run in Blender:  exec(open("/Users/vidadi/Pool/Art/Blender/scripts/build_painting.py").read())
Needs the PH_Table and PH_Room scenes (their objects are used as the background).
Result: Assets/Textures/Painting_Friends.png.
"""
import bpy, bmesh, math
from mathutils import Vector

OUT = "/Users/vidadi/Pool/Assets/Textures/Painting_Friends.png"
FZ = -0.78


def srgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(((x + 0.055) / 1.055) ** 2.4 if x > 0.04045 else x / 12.92 for x in c)


def mat(name, hexc, rough=0.8):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (*srgb(hexc), 1)
    b.inputs["Roughness"].default_value = rough
    m.diffuse_color = (*srgb(hexc), 1)
    return m


sc = bpy.data.scenes.get("PH_Painting") or bpy.data.scenes.new("PH_Painting")
bpy.context.window.scene = sc
for o in list(sc.objects):
    if o.name.startswith("PP_"):
        bpy.data.objects.remove(o, do_unlink=True)
for c in list(sc.collection.children):
    sc.collection.children.unlink(c)

# background: the room and the table (the same objects, without copying)
for src in ("PH_Room", "PH_Table"):
    coll = bpy.data.collections.get(src + "_Link") or bpy.data.collections.new(src + "_Link")
    for o in bpy.data.scenes[src].collection.objects:
        if not o.name.startswith("_") and o.name not in coll.objects:
            coll.objects.link(o)
    sc.collection.children.link(coll)


def add(bm, m, name, smooth=True):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("PP_" + name, me)
    sc.collection.objects.link(ob)
    me.materials.append(m)
    for p in me.polygons:
        p.use_smooth = smooth
    return ob


def ell(c, r, m, name, u=12, v=8, smooth=True):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    for vt in bm.verts:
        vt.co = Vector((c[0] + vt.co.x * r[0], c[1] + vt.co.y * r[1], c[2] + vt.co.z * r[2]))
    return add(bm, m, name, smooth)


def rod(p0, p1, r, m, name, seg=8, r1=None):
    a, b = Vector(p0), Vector(p1)
    d = b - a
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r, radius2=r if r1 is None else r1, depth=d.length)
    q = Vector((0, 0, 1)).rotation_difference(d.normalized())
    for vt in bm.verts:
        vt.co = q @ vt.co + (a + b) / 2
    return add(bm, m, name)


def lathe(profile, cx, cy, m, name, seg=12):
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
    return add(bm, m, name)


SKIN = [mat("PP_Skin1", "F2C29B"), mat("PP_Skin2", "C98B62"), mat("PP_Skin3", "E8B48A"), mat("PP_Skin4", "8D5A3C")]
WHITE, BLACK = mat("PP_White", "F7F4EE"), mat("PP_Black", "1E1B22")
PANTS = mat("PP_Pants", "3B4A6B")
BOOT = mat("PP_Boot", "3A2A22")
GLASS, BEER, FOAM = mat("PP_Glass", "F1E6C8", 0.25), mat("PP_Beer", "E39A2D", 0.3), mat("PP_Foam", "FFFDF5")


def mug(c):
    """A beer mug: amber glass, a head of foam and a handle."""
    x, y, z = c
    lathe([(0.0, z), (0.058, z), (0.062, z + 0.15), (0.0, z + 0.15)], x, y, BEER, "Mug")
    lathe([(0.061, z + 0.02), (0.064, z + 0.02), (0.064, z + 0.035), (0.061, z + 0.035)], x, y, GLASS, "MugRing")
    ell((x, y, z + 0.155), (0.068, 0.068, 0.035), FOAM, "Foam")
    rod((x + 0.06, y, z + 0.04), (x + 0.1, y, z + 0.075), 0.012, GLASS, "Handle", 6)
    rod((x + 0.1, y, z + 0.075), (x + 0.06, y, z + 0.115), 0.012, GLASS, "Handle", 6)


def person(x, y, shirt_hex, skin, hat=None, mustache=False, beard=False, raise_left=False):
    shirt = mat("PP_Shirt_" + shirt_hex, shirt_hex)
    # legs and boots
    for s in (-1, 1):
        rod((x + s * 0.09, y, FZ + 0.06), (x + s * 0.09, y, FZ + 0.82), 0.075, PANTS, "Leg", 8, 0.085)
        ell((x + s * 0.09, y - 0.04, FZ + 0.05), (0.08, 0.13, 0.06), BOOT, "Boot", 10, 6)
    # body
    lathe([(0.18, FZ + 0.8), (0.21, FZ + 1.0), (0.2, FZ + 1.3), (0.15, FZ + 1.42), (0.0, FZ + 1.44)], x, y, shirt, "Torso", 12)
    # head
    hz = FZ + 1.62
    ell((x, y, hz), (0.14, 0.13, 0.16), skin, "Head")
    ell((x, y - 0.13, hz - 0.01), (0.03, 0.03, 0.035), skin, "Nose", 8, 6)
    for s in (-1, 1):
        ell((x + s * 0.05, y - 0.115, hz + 0.04), (0.03, 0.015, 0.035), WHITE, "Eye", 8, 6)
        ell((x + s * 0.048, y - 0.128, hz + 0.035), (0.013, 0.006, 0.016), BLACK, "Pupil", 6, 4)
    rod((x - 0.05, y - 0.12, hz - 0.075), (x + 0.05, y - 0.12, hz - 0.075), 0.008, BLACK, "Smile", 6)
    if mustache:
        ell((x, y - 0.13, hz - 0.045), (0.08, 0.02, 0.022), mat("PP_Hair", "4A3326"), "Mustache", 10, 6)
    if beard:
        ell((x, y - 0.06, hz - 0.11), (0.13, 0.1, 0.08), mat("PP_Beard", "6B4A30"), "Beard", 10, 6)
    if hat == "cap":
        m = mat("PP_Cap", "D8402F")
        ell((x, y, hz + 0.1), (0.15, 0.14, 0.08), m, "Cap", 12, 6)
        ell((x, y - 0.15, hz + 0.08), (0.11, 0.08, 0.012), m, "Visor", 10, 4)
    elif hat == "beanie":
        m = mat("PP_Beanie", "2F5E6E")
        ell((x, y, hz + 0.08), (0.15, 0.145, 0.12), m, "Beanie", 12, 6)
        ell((x, y, hz + 0.21), (0.04, 0.04, 0.04), mat("PP_Pom", "F4EFE4"), "Pom", 8, 6)
    elif hat == "bandana":
        ell((x, y, hz + 0.08), (0.15, 0.14, 0.09), mat("PP_Bandana", "F2C230"), "Bandana", 12, 6)
    else:
        ell((x, y + 0.01, hz + 0.08), (0.14, 0.13, 0.09), mat("PP_Hair2", "2E2420"), "Hair", 12, 6)
    # arms: one raised with a mug toward the center, the other lowered
    sh = FZ + 1.36
    for s in (-1, 1):
        raised = (s < 0) == raise_left
        shoulder = (x + s * 0.2, y, sh)
        if raised:
            # the two in the middle clink over the center, the outer ones raise mugs above the shoulder
            hand = (x * 0.3, y - 0.3, sh + 0.36) if abs(x) < 0.5 else (x * 0.72, y - 0.22, sh + 0.5)
            rod(shoulder, hand, 0.055, shirt, "Arm", 8, 0.045)
            ell(hand, (0.05, 0.05, 0.05), skin, "Hand", 8, 6)
            mug((hand[0], hand[1] - 0.03, hand[2] - 0.05))
        else:
            hand = (x + s * 0.27, y - 0.03, sh - 0.5)
            rod(shoulder, hand, 0.055, shirt, "Arm", 8, 0.045)
            ell(hand, (0.05, 0.05, 0.05), skin, "Hand", 8, 6)


# four friends in front of the table (table in the center, the camera looks toward +Y)
person(-0.9, -1.2, "E8743A", SKIN[0], hat="cap", mustache=True, raise_left=False)
person(-0.3, -1.35, "3E6FB8", SKIN[1], hat="beanie", raise_left=False)
person(0.3, -1.35, "3F8C5A", SKIN[2], beard=True, raise_left=True)
person(0.9, -1.2, "E3B23C", SKIN[3], hat="bandana", raise_left=True)

# camera and light
cam = bpy.data.objects.get("PP_Cam") or bpy.data.objects.new("PP_Cam", bpy.data.cameras.new("PP_Cam"))
if cam.name not in sc.collection.objects:
    sc.collection.objects.link(cam)
frm, to = Vector((0.0, -4.3, 1.05)), Vector((0.0, -0.4, 0.3))
cam.location = frm
cam.rotation_euler = (to - frm).normalized().to_track_quat('-Z', 'Y').to_euler()
cam.data.lens = 30
sc.camera = cam
sun = bpy.data.objects.get("PP_Sun") or bpy.data.objects.new("PP_Sun", bpy.data.lights.new("PP_Sun", 'SUN'))
if sun.name not in sc.collection.objects:
    sc.collection.objects.link(sun)
sun.rotation_euler = (math.radians(50), math.radians(15), math.radians(-25))
sun.data.energy = 2.6
fill = bpy.data.objects.get("PP_Fill") or bpy.data.objects.new("PP_Fill", bpy.data.lights.new("PP_Fill", 'AREA'))
if fill.name not in sc.collection.objects:
    sc.collection.objects.link(fill)
fill.location = (0.0, -3.0, 1.6)
fill.rotation_euler = (math.radians(70), 0, 0)
fill.data.energy = 110
fill.data.size = 3.0

sc.world = bpy.data.worlds.get("PH_World") or bpy.data.worlds.new("PH_World")
sc.render.engine = 'BLENDER_EEVEE'
sc.render.resolution_x, sc.render.resolution_y = 1600, 1000
sc.render.image_settings.file_format = 'PNG'
sc.view_settings.view_transform = 'Standard'
sc.render.filepath = OUT
bpy.ops.render.render(write_still=True, scene=sc.name)
print("Painting rendered:", OUT)
