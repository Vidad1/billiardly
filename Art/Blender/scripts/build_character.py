"""
Pocket Hex — персонаж (low-poly, в стиле картины на стене) для комнаты-хаба.

Запуск в Blender (Scripting → Run Script) или через MCP:
    exec(open("/Users/vidadi/Pool/Art/Blender/scripts/build_character.py").read())

Создаёт сцену PH_Character и экспортирует Assets/Models/Character.fbx.
Пол — Z = 0, лицо смотрит в −Y (в Unity — вперёд, +Z). Рост ≈ 1.78 м.
Каждая часть — отдельный объект, его центр — в шарнире (Unity двигает части кодом, без скелета):
  • Body (туловище, шея), LegL / LegR (центр — тазобедренный сустав), ArmL / ArmR (центр — плечо);
  • Head (голова, лицо; центр — шея) и всё, что на голове: Hair, Brows_1..3, Mustache_1..5,
    Hat_Beanie, Hat_Cap, Hat_Fedora, Hat_TopHat, Hat_Crown, Hat_Pirate (центр — та же точка шеи).
Материалы CH_Skin, CH_Shirt, CH_Hair перекрашиваются в Unity (кастомизация); у рубашки есть UV для узоров.
"""
import bpy, bmesh, math
from mathutils import Vector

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
    "CH_Gold": mat("CH_Gold", "E8B830", 0.3, 1.0), "CH_Gem": mat("CH_Gem", "D8402F", 0.2), "CH_Pirate": mat("CH_Pirate", "1E1B22"),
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
    """Изогнутая «нитка» из коротких цилиндров с шариками на стыках (брови, усы)."""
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


def group(name, pivot):
    """Собрать все созданные с прошлого вызова части в один объект с центром в шарнире pivot."""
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
    # центр объекта — в шарнир
    off = Vector(pivot)
    for v in ob.data.vertices:
        v.co -= off
    ob.location = off
    return ob


def shirt_uv(ob, z0=0.78, z1=1.46):
    """UV для узоров рубашки: U — угол вокруг оси тела (перед — 0.25), V — высота."""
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


# ----------------------------------------------------------------------------- тело

# ноги: штанина + ботинок (центр — тазобедренный сустав)
for s, nm in ((1, "LegL"), (-1, "LegR")):
    hip = (s * 0.095, 0.0, 0.86)
    rod((hip[0], 0.0, 0.86), (hip[0], 0.0, 0.1), 0.082, "CH_Pants", 10, 0.074)
    ell((hip[0], -0.04, 0.06), (0.082, 0.13, 0.065), "CH_Boot", 12, 6)
    group(nm, hip)

# туловище: рубашка, ремень, шея
lathe([(0.0, 0.78), (0.175, 0.78), (0.198, 0.98), (0.19, 1.3), (0.145, 1.42), (0.0, 1.45)], 0, 0, "CH_Shirt", 16)
lathe([(0.178, 0.84), (0.19, 0.84), (0.192, 0.9), (0.18, 0.9)], 0, 0, "CH_Belt", 16)
rod((0, 0, 1.38), (0, 0, 1.52), 0.06, "CH_Skin", 10)
body = group("Body", (0.0, 0.0, 0.86))
shirt_uv(body)

# руки: рукав + кисть (центр — плечо)
for s, nm in ((1, "ArmL"), (-1, "ArmR")):
    sh = (s * 0.195, 0.0, 1.36)
    rod(sh, (s * 0.26, -0.02, 0.92), 0.055, "CH_Shirt", 10, 0.046)
    ell((s * 0.265, -0.025, 0.87), (0.05, 0.05, 0.053), "CH_Skin", 10, 6)
    arm = group(nm, sh)
    shirt_uv(arm)

# ----------------------------------------------------------------------------- голова

NECK = (0.0, 0.0, 1.47)
HZ = 1.65   # центр головы
FY = -0.135  # плоскость лица (перед головы)

ell((0, 0, HZ), (0.15, 0.14, 0.17), "CH_Skin", 16, 12)
ell((0, FY + 0.005, HZ - 0.035), (0.035, 0.035, 0.04), "CH_Skin", 10, 8)         # нос
for s in (-1, 1):
    ell((s * 0.148, 0.0, HZ), (0.022, 0.035, 0.045), "CH_Skin", 8, 6)             # уши
    ell((s * 0.053, FY + 0.018, HZ + 0.02), (0.032, 0.016, 0.038), "CH_EyeWhite", 10, 6)
    ell((s * 0.05, FY + 0.005, HZ + 0.015), (0.014, 0.007, 0.017), "CH_Pupil", 8, 4)
chain([(-0.05, FY + 0.035, HZ - 0.11), (0.0, FY + 0.024, HZ - 0.12), (0.05, FY + 0.035, HZ - 0.11)], 0.008, "CH_Mouth")
group("Head", NECK)

# волосы по умолчанию (когда нет шапки)
ell((0, 0.012, HZ + 0.085), (0.153, 0.143, 0.1), "CH_Hair", 14, 8)
ell((0, 0.06, HZ + 0.0), (0.15, 0.09, 0.12), "CH_Hair", 12, 8)
group("Hair", NECK)

# брови: три формы
BZ = HZ + 0.072
for s in (-1, 1):  # 1 — дугой
    chain([(s * 0.025, FY + 0.03, BZ - 0.005), (s * 0.055, FY + 0.022, BZ + 0.012), (s * 0.085, FY + 0.035, BZ - 0.004)], 0.009, "CH_Hair")
group("Brows_1", NECK)
for s in (-1, 1):  # 2 — густые
    ell((s * 0.055, FY + 0.025, BZ + 0.002), (0.042, 0.016, 0.018), "CH_Hair", 10, 6)
group("Brows_2", NECK)
for s in (-1, 1):  # 3 — сердитые (наклон к переносице)
    chain([(s * 0.022, FY + 0.028, BZ - 0.016), (s * 0.085, FY + 0.032, BZ + 0.014)], 0.011, "CH_Hair")
group("Brows_3", NECK)

# усы
MZ, MY = HZ - 0.072, FY + 0.002
ell((0, MY, MZ), (0.075, 0.022, 0.022), "CH_Hair", 12, 6)                          # 1 — классические
group("Mustache_1", NECK)
chain([(-0.055, MY + 0.004, MZ + 0.002), (0.0, MY - 0.002, MZ + 0.006), (0.055, MY + 0.004, MZ + 0.002)], 0.007, "CH_Hair")  # 2 — тонкие
group("Mustache_2", NECK)
ell((0, MY, MZ - 0.012), (0.1, 0.03, 0.038), "CH_Hair", 12, 8)                    # 3 — моржовые
for s in (-1, 1):
    ell((s * 0.07, MY + 0.008, MZ - 0.04), (0.035, 0.022, 0.03), "CH_Hair", 8, 6)
group("Mustache_3", NECK)
ell((0, MY, MZ), (0.05, 0.02, 0.02), "CH_Hair", 10, 6)                           # 4 — «руль» с завитками (платные)
for s in (-1, 1):
    pts = [(s * 0.04, MY, MZ), (s * 0.09, MY + 0.005, MZ - 0.005), (s * 0.125, MY + 0.012, MZ + 0.015),
           (s * 0.13, MY + 0.015, MZ + 0.045), (s * 0.11, MY + 0.015, MZ + 0.05), (s * 0.105, MY + 0.013, MZ + 0.033)]
    chain(pts, 0.011, "CH_Hair")
group("Mustache_4", NECK)
ell((0, MY, MZ), (0.06, 0.02, 0.018), "CH_Hair", 10, 6)                          # 5 — «Фу Манчу» до подбородка (платные)
for s in (-1, 1):
    chain([(s * 0.05, MY, MZ - 0.005), (s * 0.06, MY + 0.005, MZ - 0.06), (s * 0.058, MY + 0.01, MZ - 0.12), (s * 0.05, MY + 0.015, MZ - 0.17)],
          0.009, "CH_Hair")
group("Mustache_5", NECK)

# ----------------------------------------------------------------------------- головные уборы

TOPZ = HZ + 0.15
# шапка-бини с помпоном и отворотом
ell((0, 0.008, TOPZ - 0.005), (0.158, 0.15, 0.115), "CH_Beanie", 14, 8)
lathe([(0.156, TOPZ - 0.052), (0.166, TOPZ - 0.052), (0.166, TOPZ - 0.005), (0.156, TOPZ - 0.005)], 0, 0.008, "CH_Beanie", 16)
ell((0, 0.008, TOPZ + 0.115), (0.045, 0.045, 0.045), "CH_Pom", 10, 6)
group("Hat_Beanie", NECK)

# кепка: купол и козырёк вперёд
ell((0, 0.01, TOPZ - 0.015), (0.158, 0.15, 0.095), "CH_Cap", 14, 8)
ell((0, -0.17, TOPZ - 0.04), (0.11, 0.09, 0.013), "CH_Cap", 12, 4)
ell((0, 0.01, TOPZ + 0.08), (0.018, 0.018, 0.012), "CH_Cap", 6, 4)
group("Hat_Cap", NECK)

# шляпа-федора: поля, тулья, лента
lathe([(0.0, TOPZ - 0.04), (0.24, TOPZ - 0.045), (0.25, TOPZ - 0.035), (0.0, TOPZ - 0.03)], 0, 0.005, "CH_Fedora", 18)
lathe([(0.15, TOPZ - 0.04), (0.145, TOPZ + 0.08), (0.12, TOPZ + 0.11), (0.0, TOPZ + 0.095)], 0, 0.005, "CH_Fedora", 16)
lathe([(0.152, TOPZ - 0.03), (0.155, TOPZ - 0.03), (0.152, TOPZ + 0.01), (0.149, TOPZ + 0.01)], 0, 0.005, "CH_HatBand", 16)
group("Hat_Fedora", NECK)

# цилиндр (платный)
lathe([(0.0, TOPZ - 0.04), (0.23, TOPZ - 0.045), (0.235, TOPZ - 0.032), (0.0, TOPZ - 0.028)], 0, 0.005, "CH_TopHat", 18)
lathe([(0.14, TOPZ - 0.035), (0.135, TOPZ + 0.2), (0.15, TOPZ + 0.23), (0.0, TOPZ + 0.232)], 0, 0.005, "CH_TopHat", 16)
lathe([(0.139, TOPZ - 0.025), (0.142, TOPZ - 0.025), (0.141, TOPZ + 0.02), (0.138, TOPZ + 0.02)], 0, 0.005, "CH_Gem", 16)
group("Hat_TopHat", NECK)

# корона (платная): золотой обод с зубцами и камнями
lathe([(0.145, TOPZ - 0.04), (0.155, TOPZ - 0.04), (0.16, TOPZ + 0.03), (0.15, TOPZ + 0.03)], 0, 0.005, "CH_Gold", 16)
for k in range(6):
    a = 2 * math.pi * k / 6 + math.pi / 2
    cx, cy = 0.152 * math.cos(a), 0.005 + 0.152 * math.sin(a)
    rod((cx, cy, TOPZ + 0.02), (cx * 0.92, cy * 0.92 + 0.0004, TOPZ + 0.1), 0.026, "CH_Gold", 4, 0.004)
    ell((cx * 0.92, cy * 0.92, TOPZ + 0.105), (0.014, 0.014, 0.014), "CH_Gold", 6, 4)
    ell((cx * 1.04, cy * 1.04 - 0.0002, TOPZ - 0.005), (0.016, 0.01, 0.016), "CH_Gem", 6, 4)
group("Hat_Crown", NECK)

# пиратская треуголка (платная): тулья + три загнутых поля + белый череп спереди
ell((0, 0.01, TOPZ + 0.005), (0.16, 0.152, 0.1), "CH_Pirate", 14, 8)
for k in range(3):
    a = -math.pi / 2 + 2 * math.pi * k / 3
    d = Vector((math.cos(a), math.sin(a), 0))
    side = Vector((-d.y, d.x, 0))
    c = Vector((0, 0.01, TOPZ - 0.01)) + d * 0.14
    bm = bmesh.new()
    p = [c - side * 0.17 + Vector((0, 0, -0.02)), c + side * 0.17 + Vector((0, 0, -0.02)), c + side * 0.12 + d * 0.07 + Vector((0, 0, 0.09)),
         c - side * 0.12 + d * 0.07 + Vector((0, 0, 0.09))]
    vs = [bm.verts.new(x) for x in p]
    vs2 = [bm.verts.new(x + d * 0.012) for x in p]
    bm.faces.new(vs)
    bm.faces.new(list(reversed(vs2)))
    for i in range(4):
        j = (i + 1) % 4
        bm.faces.new((vs[i], vs[j], vs2[j], vs2[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    add(bm, "CH_Pirate", "flap", smooth=False)
ell((0, -0.205, TOPZ + 0.03), (0.03, 0.01, 0.03), "CH_Pom", 8, 6)
group("Hat_Pirate", NECK)

# ----------------------------------------------------------------------------- экспорт

names = ["Body", "LegL", "LegR", "ArmL", "ArmR", "Head", "Hair", "Brows_1", "Brows_2", "Brows_3",
         "Mustache_1", "Mustache_2", "Mustache_3", "Mustache_4", "Mustache_5",
         "Hat_Beanie", "Hat_Cap", "Hat_Fedora", "Hat_TopHat", "Hat_Crown", "Hat_Pirate"]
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
