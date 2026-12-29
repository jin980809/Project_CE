"""선착장 기념품점에서 파는 물건 모델과 가방 아이콘 생성: 맥가이버 칼, 양철 냄비(건 것·내려놓은 것), 물통, 초코바.
프로젝트 루트에서 Blender -b -P 로 실행. 출력 폴더를 바꾸려면 -- <폴더> 를 붙인다(모델과 그림을 모두 그 폴더에 쓴다).

지금 도구와 같게: 그림 없이 단색 재질, 삼각형 1~2.5천 개, 살짝 둥글린 모서리.
칼은 돌칼처럼 z가 길이 방향이고 원점이 손잡이다. 냄비는 cooking_pot.py와 크기·막대 높이(BAR)·국물 자리가 같아야 한다(CampPotView).
물통의 "Bottle water" 재질은 게임에서 담긴 물 색으로 바꾼다(ItemHeldModels.Dress).
"""
import bpy, bmesh, math, sys
import numpy as np
from pathlib import Path
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
root = Path(__file__).resolve().parents[2] / "Assets/_Project"
models = Path(args[0]) if args else root / "Core/Resources/WorldProps"
icons = Path(args[0]) if args else root / "Features/Inventory/Art/Resources/InventoryIcons"
station = Path(args[0]) if args else root / "Shared/Resources/Shared/UI/Ingame/Station"
BAR = .30
bpy.ops.wm.read_factory_settings(use_empty=True)


def mat(name, color, rough=.6, metal=0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.diffuse_color = (*color, 1)
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m


RED, STEEL = mat("Souvenir red", (.50, .025, .02), .4), mat("Souvenir steel", (.50, .53, .54), .35)
BRIGHT, DARK = mat("Souvenir edge", (.74, .77, .77), .3), mat("Souvenir dark", (.07, .075, .08), .6)
WHITE = mat("Souvenir white", (.85, .84, .80), .5)
TIN, TINRIM = mat("Tin", (.42, .45, .46), .4), mat("Tin rim", (.66, .69, .69), .35)
TINBOTTOM, TININSIDE = mat("Tin bottom", (.16, .16, .165), .7), mat("Tin inside", (.30, .32, .33), .5)
GRIP = mat("Tin grip", (.36, .16, .06), .8)
WATER, CLEAR = mat("Bottle water", (.55, .78, .90), .25), mat("Bottle clear", (.74, .84, .86), .25)
CAP, STRAP = mat("Bottle cap", (.93, .40, .10), .5), mat("Bottle strap", (.10, .16, .22), .8)
FOIL, WRAP = mat("Choco foil", (.80, .78, .70), .35), mat("Choco wrap", (.62, .07, .05), .5)
BAND, CHOCO = mat("Choco band", (.95, .72, .20), .5), mat("Chocolate", (.17, .065, .025), .45)


def add(name, points, faces, mats, ids=None, smooth=True):
    data = bpy.data.meshes.new(name)
    data.from_pydata([tuple(p) for p in points], [], faces)
    for m in mats: data.materials.append(m)
    for i, p in enumerate(data.polygons):
        p.use_smooth = smooth
        p.material_index = ids[i] if ids else 0
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    bm = bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.00005)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(data)
    bm.free()
    return obj


def bevel(obj, width, segments=2):
    m = obj.modifiers.new("b", "BEVEL")
    m.width, m.segments, m.limit_method, m.angle_limit = width, segments, "ANGLE", math.radians(40)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier="b")
    return obj


def plate(outline, y0, y1, m, width=0, segments=2):
    """xz 평면의 윤곽을 y0~y1 두께로 뽑는다."""
    n = len(outline)
    points = [(x, y0, z) for x, z in outline] + [(x, y1, z) for x, z in outline]
    faces = [tuple(range(n)), tuple(reversed(range(n, 2 * n)))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    o = add("plate", points, faces, [m])
    return bevel(o, width, segments) if width else o


def lathe(profile, sides, mats, wobble=None):
    """profile: (반지름, 높이, 재질 번호)"""
    points, faces, ids = [], [], []
    for r, z, _ in profile:
        for i in range(sides):
            a = 2 * math.pi * i / sides
            points.append((math.cos(a) * r, math.sin(a) * r, z))
    for k in range(len(profile) - 1):
        for i in range(sides):
            a, b = k * sides + i, k * sides + (i + 1) % sides
            faces.append((a, b, b + sides, a + sides))
            ids.append(profile[k + 1][2])
    return add("lathe", points, faces, mats, ids)


def tube(points, radius, m, sides=8, closed=False, flat=1):
    out, faces, n = [], [], len(points)
    for i, p in enumerate(points):
        a = points[i - 1] if closed or i else p
        b = points[(i + 1) % n] if closed or i < n - 1 else p
        d = (b - a).normalized()
        x = d.cross(Vector((.13, .97, .21))).normalized()
        y = d.cross(x)
        for s in range(sides):
            t = 2 * math.pi * s / sides
            out.append(p + (x * math.cos(t) + y * math.sin(t) * flat) * radius)
    for i in range(n if closed else n - 1):
        j = (i + 1) % n
        for s in range(sides): faces.append((i * sides + s, i * sides + (s + 1) % sides, j * sides + (s + 1) % sides, j * sides + s))
    if not closed: faces += [tuple(reversed(range(sides))), tuple((n - 1) * sides + s for s in range(sides))]
    return add("tube", out, faces, [m])


def join(name, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    obj = bpy.context.object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    obj.name = obj.data.name = name
    # 넓은 면은 평평하게, 둥근 면만 부드럽게.
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(38))
    return obj


def export(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(filepath=str(models / (obj.name + ".fbx")), use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS", mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False)
    print("EXPORT", obj.name, sum(len(p.vertices) - 2 for p in obj.data.polygons), "tris", [round(v, 3) for v in obj.dimensions])


# ---- 맥가이버 칼: 빨간 손잡이에 큰 날을 편 모양.
def stadium(half, low, high, steps=9):
    top = [(half * math.cos(i * math.pi / steps), high - half + half * math.sin(i * math.pi / steps)) for i in range(steps + 1)]
    return top + [(-x, low + high - z) for x, z in top]


parts = [plate(stadium(.0235, -.120, .040), side * .0085, side * .0165, RED, .0035, 3) for side in (-1, 1)]
for y in (-.0062, 0, .0062): parts.append(plate(stadium(.0215, -.118, .038), y - .0014, y + .0014, STEEL))
# 접힌 도구들의 등이 옆으로 조금 보인다.
for y, low, high in ((-.0031, -.095, .012), (.0031, -.105, -.02)): parts.append(plate([(-.0235, low), (.0240, low), (.0240, high), (-.0235, high)], y - .0011, y + .0011, DARK))
spine = [(-.016, .030), (-.0165, .125), (-.013, .150), (-.005, .168), (.004, .177)]
edge = [(.013, .160), (.0185, .135), (.020, .105), (.019, .046), (.012, .030)]
blade = spine + edge
n = len(blade)
grind = [(x * .35 - .003, z) if i >= len(spine) else (x, z) for i, (x, z) in enumerate(blade)]
points = [(x, 0, z) for x, z in blade] + [(x, .0028, z) for x, z in grind] + [(x, -.0028, z) for x, z in grind]
faces = [tuple(range(n, 2 * n)), tuple(reversed(range(2 * n, 3 * n)))]
ids = [0, 0]
for i in range(n):
    j = (i + 1) % n
    for off in (n, 2 * n):
        faces.append((i, j, off + j, off + i))
        ids.append(1 if i >= len(spine) - 1 and i < n - 2 else 0)
parts.append(add("blade", points, faces, [STEEL, BRIGHT], ids))
parts.append(plate([(-.0125, .121), (-.0125, .055), (-.0095, .055), (-.0095, .121)], -.0032, .0032, DARK))
# 손잡이 가운데 흰 별과 못.
for side in (-1, 1):
    y = side * .0166
    star = [((.0125 if i % 2 == 0 else .0055) * math.sin(i * math.pi / 5), -.030 + (.0125 if i % 2 == 0 else .0055) * math.cos(i * math.pi / 5)) for i in range(10)]
    parts.append(plate(star, y - .0009, y + .0009, WHITE))
    for z in (.022, -.102):
        parts.append(plate([(.0042 * math.cos(i * math.pi / 5), z + .0042 * math.sin(i * math.pi / 5)) for i in range(10)], y - .0008, y + .0008, STEEL))
parts.append(tube([Vector((.009 * math.cos(i * math.pi / 8), 0, -.126 + .009 * math.sin(i * math.pi / 8))) for i in range(16)], .0016, BRIGHT, 6, True))
knife = join("swiss_knife", parts)
# 유니티는 x를 뒤집어 읽는다. 손에 쥐면 날이 바깥을 보게(ItemHeldModels.UprightFix) 반 바퀴 돌려 둔다.
knife.rotation_euler.z = math.pi
bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)


# ---- 양철 냄비: 돌 냄비와 같은 자리·크기. 철사 손잡이를 막대에 건다.
def pot_body():
    profile = [(0, 0, 0), (.112, 0, 2), (.128, .008, 2), (.134, .022, 2), (.136, .075, 0), (.139, .079, 0), (.139, .087, 0), (.136, .091, 0), (.137, .168, 0),
               (.146, .172, 1), (.149, .178, 1), (.146, .184, 1), (.137, .185, 1), (.131, .178, 3), (.129, .05, 3), (.122, .018, 3), (0, .014, 3)]
    out = [lathe(profile, 30, [TIN, TINRIM, TINBOTTOM, TININSIDE])]
    for side in (-1, 1):
        # 손잡이를 거는 귀.
        out.append(bevel(plate([(side * .134, .128), (side * .1465, .132), (side * .1465, .164), (side * .134, .168)], -.017, .017, TINRIM), .003, 1))
        out.append(tube([Vector((side * .150, .0085 * math.cos(i * math.pi / 5), .148 + .0085 * math.sin(i * math.pi / 5))) for i in range(10)], .0028, STEEL, 6, True))
    return out


def bail(top, lean):
    line = []
    for i in range(29):
        a = math.pi * i / 28
        up = math.sin(a) ** .8 * (top - .148)
        line.append(Vector((-math.cos(a) * .152, -up * math.sin(lean), .148 + up * math.cos(lean))))
    wood = [p for p in line if abs(p.x) < .045]
    return [tube(line, .0036, STEEL, 8), tube([wood[0], *wood[1:-1], wood[-1]], .0095, GRIP, 10)]


pot = join("tin_pot", pot_body() + bail(BAR, 0))
down = join("tin_pot_down", pot_body() + bail(BAR, math.radians(82)))

# ---- 물통: 원점은 몸통 가운데, 입구가 위.
profile = [(0, -.105, 0), (.034, -.105, 0), (.041, -.099, 0), (.0425, -.090, 0), (.0425, -.052, 0), (.0395, -.047, 0), (.0395, -.041, 0), (.0425, -.036, 0),
           (.0425, .010, 0), (.0395, .015, 0), (.0395, .021, 0), (.0425, .026, 0), (.0425, .046, 0), (.0425, .058, 1), (.039, .070, 1), (.030, .080, 1), (.022, .085, 1), (.022, .092, 1)]
parts = [lathe(profile, 28, [WATER, CLEAR]),
         lathe([(.0225, .088, 0), (.0265, .088, 0), (.0275, .092, 0), (.0275, .112, 0), (.0250, .117, 0), (0, .117, 0)], 28, [CAP])]
for i in range(14):
    a = i * math.pi / 7
    c, s = math.cos(a), math.sin(a)
    parts.append(tube([Vector((c * .0275, s * .0275, .094)), Vector((c * .0275, s * .0275, .110))], .0016, CAP, 6))
parts.append(lathe([(.022, .080, 0), (.0305, .081, 0), (.0305, .087, 0), (.022, .088, 0)], 28, [STRAP]))
parts.append(tube([Vector((.029 + .020 * math.sin(t * math.pi), 0, .084 + (.045 * math.sin(t * math.pi * 2)) * .35 - .012 * math.sin(t * math.pi))) for t in (i / 14 for i in range(15))], .0032, STRAP, 8))
bottle = join("water_bottle", parts)

# ---- 초코바: 포장을 반쯤 벗긴 모양. x 방향으로 눕는다.
parts = []
for i in range(3):
    x = .012 + i * .0265
    for y in (-.0125, .0125):
        o = add("piece", [(x + a * .0128, y + b * .0122, c) for c, k in ((-.0085, 1), (.004, 1), (.0095, .74)) for a, b in ((-k, -k), (k, -k), (k, k), (-k, k))],
                [(0, 1, 2, 3), (8, 9, 10, 11)] + [(r + i, r + (i + 1) % 4, r + 4 + (i + 1) % 4, r + 4 + i) for r in (0, 4) for i in range(4)], [CHOCO])
        parts.append(bevel(o, .0014, 2))
sections = [(-.092, .029, .0012), (-.086, .029, .0014), (-.080, .0285, .0055), (-.072, .028, .0105), (-.050, .0275, .0115), (-.020, .0275, .0115), (.001, .0278, .0116)]
ring = 20


def sleeve(sections, m, grow=0):
    points, faces = [], []
    for x, w, h in sections:
        for i in range(ring):
            a = 2 * math.pi * i / ring
            c, s = math.cos(a), math.sin(a)
            points.append((x, math.copysign(abs(c) ** .45, c) * (w + grow), math.copysign(abs(s) ** .55, s) * (h + grow)))
    for k in range(len(sections) - 1):
        for i in range(ring): faces.append((k * ring + i, k * ring + (i + 1) % ring, (k + 1) * ring + (i + 1) % ring, (k + 1) * ring + i))
    faces.append(tuple(reversed(range(ring))))
    return add("sleeve", points, faces, [m])


parts.append(sleeve(sections, WRAP))
parts.append(sleeve([(-.058, .0275, .0114), (-.030, .0275, .0115)], BAND, .0005))
# 벗겨진 은박: 끝이 들쭉날쭉하게 벌어진다.
points, faces = [], []
for k, (x, grow) in enumerate(((-.004, .0004), (.007, .0014), (.013, .0045))):
    for i in range(ring):
        a = 2 * math.pi * i / ring
        c, s = math.cos(a), math.sin(a)
        tip = (.006 if i % 2 else -.003) if k == 2 else 0
        points.append((x + tip, math.copysign(abs(c) ** .45, c) * (.0275 + grow), math.copysign(abs(s) ** .55, s) * (.0115 + grow)))
for k in range(2):
    for i in range(ring): faces.append((k * ring + i, k * ring + (i + 1) % ring, (k + 1) * ring + (i + 1) % ring, (k + 1) * ring + i))
foil = add("foil", points, faces, [FOIL])
m = foil.modifiers.new("s", "SOLIDIFY")
m.thickness = .0007
bpy.context.view_layer.objects.active = foil
bpy.ops.object.modifier_apply(modifier="s")
parts.append(foil)
choco = join("choco_bar", parts)

everything = [knife, pot, down, bottle, choco]
for o in everything: export(o)

# ---- 아이콘: 다른 제작 아이콘과 같은 비스듬한 정투영, 투명 배경.
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = 24
scene.view_settings.view_transform = "Standard"
scene.world = bpy.data.worlds.new("Sky")
scene.world.color = (.42, .42, .42)
scene.render.film_transparent = True
bpy.ops.object.camera_add()
cam = scene.camera = bpy.context.object
cam.data.type = "ORTHO"
lamps = []
for delta, power, size in (((-2, -3, 4), 260, 3), ((3, 1, 2.5), 130, 2)):
    bpy.ops.object.light_add(type="AREA", location=delta)
    lamp = bpy.context.object
    lamp.rotation_euler = (-lamp.location).to_track_quat("-Z", "Y").to_euler()
    lamp.data.energy, lamp.data.shape, lamp.data.size = power, "DISK", size


def shoot(obj, path, direction, size=512, scale=None, center=None, roll=0):
    for o in everything: o.hide_render = o is not obj
    corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    center = center or sum(corners, Vector()) / 8
    d = Vector(direction).normalized()
    cam.location = center + d * 5
    cam.rotation_euler = ((-d).to_track_quat("-Z", "Y").to_matrix() @ __import__("mathutils").Matrix.Rotation(roll, 3, "Z")).to_euler()
    bpy.context.view_layer.update()
    seen = [cam.matrix_world.inverted() @ (obj.matrix_world @ v.co) for v in obj.data.vertices]
    wide = max(max(abs(p.x) for p in seen), max(abs(p.y) for p in seen))
    cam.data.ortho_scale = scale or wide * 2.12
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


shoot(knife, icons / "SwissKnife.png", (-.25, 1, .12), roll=math.radians(40))
shoot(pot, icons / "TinPot.png", (.55, -1, .62), scale=.40, center=Vector((0, 0, .155)))
shoot(choco, icons / "ChocoBar.png", (.35, -.8, 1), roll=math.radians(-20))
water = next(n for n in WATER.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"]
for name, color in (("Bottle", (.70, .80, .82)), ("BottleSeaWater", (.03, .20, .30)), ("BottlePondWater", (.13, .30, .12)), ("BottleBoiledWater", (.20, .55, .80)),
                    ("BottlePureWater", (.45, .80, .98)), ("BottleMedicalSaline", (.40, .62, .55))):
    water.default_value = (*color, 1)
    shoot(bottle, icons / (name + ".png"), (.45, -1, .45), roll=math.radians(12))


# 모닥불 창에 거는 그림: 돌 냄비 그림(cooking_pot.py)과 같은 자리·크기에 어두운 테두리.
def outline(path, width):
    img = bpy.data.images.load(str(path))
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    alpha = np.pad(px[..., 3], width)  # 그림 끝에 닿은 곳이 반대쪽 끝에 비치지 않게
    grown = np.zeros_like(alpha)
    for dy in range(-width, width + 1):
        for dx in range(-width, width + 1):
            if dx * dx + dy * dy <= width * width: grown = np.maximum(grown, np.roll(alpha, (dy, dx), (0, 1)))
    grown = grown[width:-width, width:-width]
    a = px[..., 3:4]
    out = np.maximum(a, grown[..., None])
    line = np.array((.09, .05, .03), np.float32)
    px[..., :3] = np.where(out > 0, (px[..., :3] * a + line * (out - a)) / np.maximum(out, 1e-4), 0)
    px[..., 3:4] = out
    img.pixels = px.ravel().tolist()
    img.filepath_raw = str(path)
    img.file_format = "PNG"
    img.save()


soup = add("soup", [(0, 0, .152)] + [(math.cos(i * math.pi / 8) * .128, math.sin(i * math.pi / 8) * .128, .152) for i in range(16)],
           [(0, 1 + i, 1 + (i + 1) % 16) for i in range(16)], [mat("Broth", (.50, .20, .045), .3)])
for name, full in (("TinPot", False), ("TinPotFull", True)):
    soup.hide_render = not full
    path = station / (name + ".png")
    shoot(pot, path, (0, -1, .48), scale=.38, center=Vector((0, 0, .155)))
    outline(path, 5)
