"""
Billiardly — a pair of big dice hanging on the front wall to the right of the roulette (each about the size of a head).
Run in Blender:
    exec(open("/Users/vidadi/Pool/Art/Blender/scripts/build_dice.py").read())

Builds the PH_Dice scene (the open file's other scenes are left alone) and exports Assets/Resources/Models/WallDice.fbx:
one object «WallDice» in room coordinates (the same as build_room.py: Blender X, Y, Z-up, front wall at y = FY),
so in Unity it stands at the origin like the room model. Materials: DiceBody, DicePip, DiceCord, DiceNail.
"""
import bpy
import bmesh
import math
from mathutils import Matrix, Vector

EXPORT = "/Users/vidadi/Pool/Assets/Resources/Models/WallDice.fbx"
FX, FY, FZ = 6.0, 4.6, -0.78          # room half-sizes and floor level (build_room.py)
SIZE = 0.21                           # a die's edge — about a head
NAIL = Vector((5.22, FY - 0.012, FZ + 1.86))

sc = bpy.data.scenes.get("PH_Dice") or bpy.data.scenes.new("PH_Dice")
bpy.context.window.scene = sc
for o in list(sc.objects):
    bpy.data.objects.remove(o, do_unlink=True)


def mat(name, hexcol, rough=0.5, metal=0.0):
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    c = tuple(int(hexcol[i:i + 2], 16) / 255 for i in (0, 2, 4))
    lin = tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)
    bsdf.inputs["Base Color"].default_value = (*lin, 1)
    bsdf.inputs["Roughness"].default_value = rough
    bsdf.inputs["Metallic"].default_value = metal
    m.diffuse_color = (*lin, 1)
    return m


M = {
    "DiceBody": mat("DiceBody", "B3201C", 0.35),
    "DicePip": mat("DicePip", "F4EFE4", 0.5),
    "DiceCord": mat("DiceCord", "3A2A1E", 0.9),
    "DiceNail": mat("DiceNail", "B8913F", 0.35, 0.6),
}
SLOT = {name: i for i, name in enumerate(M)}

bm = bmesh.new()


def put(geom_verts, material, xf, smooth):
    """Transform new verts by xf and give their faces the material."""
    faces = set()
    for v in geom_verts:
        v.co = xf @ v.co
        faces.update(v.link_faces)
    for f in faces:
        f.material_index = SLOT[material]
        f.smooth = smooth


def die(center, rot, top_face):
    """A die with rounded edges and pips (opposite faces add up to 7). rot — a 3×3 matrix."""
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=SIZE)
    bmesh.ops.bevel(tmp, geom=list(tmp.edges), offset=SIZE * 0.14, segments=3, affect='EDGES', profile=0.5)
    xf = Matrix.Translation(center) @ rot.to_4x4()
    big = (SIZE * 0.7) ** 2 * 0.8
    for f in tmp.faces:
        f.material_index = SLOT["DiceBody"]
        f.smooth = f.calc_area() <= big  # the six flat sides stay flat, only the rounded edges are smooth
    for v in tmp.verts:
        v.co = xf @ v.co
    me = bpy.data.meshes.new("tmp")
    tmp.to_mesh(me)
    tmp.free()
    bm.from_mesh(me)
    bpy.data.meshes.remove(me)

    # pips: flat round discs 1 mm proud of each face
    h = SIZE / 2
    g = SIZE * 0.26
    layouts = {
        1: [(0, 0)], 2: [(-g, -g), (g, g)], 3: [(-g, -g), (0, 0), (g, g)],
        4: [(-g, -g), (-g, g), (g, -g), (g, g)], 5: [(-g, -g), (-g, g), (0, 0), (g, -g), (g, g)],
        6: [(-g, -g), (-g, 0), (-g, g), (g, -g), (g, 0), (g, g)],
    }
    # face normal → value: +Z top_face, −Z 7 − top_face, the rest around
    side = {1: (2, 3), 2: (1, 3), 3: (1, 2), 4: (1, 2), 5: (1, 3), 6: (2, 3)}[top_face]
    faces = [((0, 0, 1), top_face), ((0, 0, -1), 7 - top_face),
             ((0, -1, 0), side[0]), ((0, 1, 0), 7 - side[0]),
             ((1, 0, 0), side[1]), ((-1, 0, 0), 7 - side[1])]
    for n, value in faces:
        n = Vector(n)
        # a frame on the face: u, v in the face plane
        u = Vector((1, 0, 0)) if abs(n.x) < 0.5 else Vector((0, 1, 0))
        v = n.cross(u)
        for a, b in layouts[value]:
            p = n * (h + 0.0012) + u * a + v * b
            pip = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=12,
                                        radius1=SIZE * 0.085, radius2=SIZE * 0.085, depth=0.002)["verts"]
            align = n.to_track_quat('Z', 'Y').to_matrix().to_4x4()
            put(pip, "DicePip", xf @ Matrix.Translation(p) @ align, False)


def rod(a, b, r, material, seg=6):
    d = b - a
    verts = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r, depth=d.length)["verts"]
    xf = Matrix.Translation((a + b) / 2) @ d.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    put(verts, material, xf, False)


# two dice on cords from one nail, one a little lower, each turned its own way (never into the wall)
dice = [
    (Vector((5.03, FY - 0.17, FZ + 1.36)), Matrix.Rotation(math.radians(18), 3, 'Y') @ Matrix.Rotation(math.radians(-14), 3, 'Z'), 5),
    (Vector((5.41, FY - 0.17, FZ + 1.47)), Matrix.Rotation(math.radians(-24), 3, 'Y') @ Matrix.Rotation(math.radians(12), 3, 'Z'), 6),
]
for c, rot, top in dice:
    die(c, rot, top)
    knot = c + rot @ Vector((0, 0, SIZE / 2 - 0.004))
    rod(NAIL + Vector((0, -0.01, 0)), knot, 0.0045, "DiceCord")

# the nail: a short shank from the wall and a flat head
rod(Vector((NAIL.x, FY + 0.01, NAIL.z)), Vector((NAIL.x, FY - 0.03, NAIL.z)), 0.006, "DiceNail", 8)
rod(Vector((NAIL.x, FY - 0.03, NAIL.z)), Vector((NAIL.x, FY - 0.036, NAIL.z)), 0.014, "DiceNail", 10)

me = bpy.data.meshes.new("WallDice")
bm.to_mesh(me)
bm.free()
for m in M.values():
    me.materials.append(m)
ob = bpy.data.objects.new("WallDice", me)
sc.collection.objects.link(ob)
for o in sc.objects:
    o.select_set(o == ob)
bpy.context.view_layer.objects.active = ob

import os
os.makedirs(os.path.dirname(EXPORT), exist_ok=True)
bpy.ops.export_scene.fbx(filepath=EXPORT, use_selection=True, apply_scale_options='FBX_SCALE_ALL',
                         axis_forward='-Z', axis_up='Y', bake_space_transform=True, object_types={'MESH'},
                         mesh_smooth_type='FACE', add_leaf_bones=False, path_mode='STRIP', use_mesh_modifiers=True)
print("Dice exported:", len(me.vertices), "verts")
